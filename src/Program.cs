using System;
using System.Net;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Forms;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;

namespace Korsar {
internal static class Program {
    [STAThread] static void Main() {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
    public static string FileName(string dir, string title,string url,int number=0) {
        string clean=Regex.Replace(title,@"[\\/:*?""<>|\p{Cc}]+"," – ").Trim(' ','.');
        clean=Regex.Replace(clean,@"\s+"," ");
        if(clean=="") clean="Regattabericht";
        int room=Math.Min(125,225-dir.Length);
        if(room<15) throw new IOException("Bitte einen kürzeren Zielpfad wählen.");
        clean=clean.Substring(0,Math.Min(room,clean.Length)).TrimEnd(' ','.');
        if(char.IsHighSurrogate(clean.Last())) clean=clean.Substring(0,clean.Length-1);
        return Path.Combine(dir,number>0 ? Chronology.Prefix(number)+clean+".odt" : clean+Suffix(url));
    }
    static string Suffix(string url) {
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return " ["+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url.TrimEnd('/'))),0,4).Replace("-","")+"].odt";
    }
    static string Existing(string folder,string url) {
        string suffix=Suffix(url);
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder,"*.odt")
            .FirstOrDefault(f=>!Path.GetFileName(f).StartsWith("~") && f.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) : null;
    }
    // Numbered files have no visible hash. Identify them through the source link inside the ODT.
    static Dictionary<string,string> Reports(string dir,Action<string> warn) {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var path in Directory.EnumerateFiles(dir,"*.odt")) {
            string name=Path.GetFileName(path);
            if(!Regex.IsMatch(name,@"^\d{2,}_| \[[0-9A-F]{8}\]\.odt$") || name.StartsWith("~") ||
               name.EndsWith(".unvollständig.odt",StringComparison.OrdinalIgnoreCase)) continue;
            try {
                string key=Odt.ReadInfo(path).Url.TrimEnd('/');
                if(result.ContainsKey(key)) { warn("Doppelter Bericht · "+name); continue; }
                result.Add(key,path);
            } catch(Exception e) { warn("Datei nicht zugeordnet · "+name+" · "+e.Message); }
        }
        return result;
    }
    static string Renumber(string path,int number) {
        var name=Regex.Replace(Path.GetFileNameWithoutExtension(path),@" \[[0-9A-F]{8}\]$","");
        name=Regex.Replace(name,@"^\d{2,}_","");
        string target=Path.Combine(Path.GetDirectoryName(path),Chronology.Prefix(number)+name+".odt");
        if(!String.Equals(path,target,StringComparison.OrdinalIgnoreCase)) File.Move(path,target);
        return target;
    }
    public static int CopySelection(string[] paths,CancellationToken cancel,Action<string> log,Action<int,string> progress) {
        var files=new Dictionary<Entry,string>();
        foreach(var path in paths) {
            cancel.ThrowIfCancellationRequested();
            try { files.Add(Odt.ReadInfo(path),path); }
            catch(Exception e) { log(Path.GetFileName(path)+" · "+e.Message); }
        }
        var sorted=Chronology.Sort(files.Keys,log);
        int saved=0;
        for(int i=0;i<sorted.Count;i++) {
            cancel.ThrowIfCancellationRequested();
            string path=files[sorted[i]];
            try {
                var copy=Odt.CopyWithPhotosLast(path,cancel,null,sorted[i].Url,i+1);
                log("Kopie · "+copy); saved++;
            } catch(OperationCanceledException) { throw; }
            catch(Exception e) { log(Path.GetFileName(path)+" · "+e.Message); }
            progress((i+1)*100/sorted.Count,"Sortiere Berichte · "+(i+1)+" von "+sorted.Count);
        }
        return saved;
    }
    public static string Run(int year,string dir,ChatGPT chat,CancellationToken stop,Action<string> message,Action<int,string> progress,Func<string,string,byte[]> transport=null) {
        Directory.CreateDirectory(dir);
        int warnings=0,saved=0,skipped=0,photos=0;
        using(var file=new StreamWriter(Path.Combine(dir,"Protokoll.txt"),true,Encoding.UTF8)) {
            file.AutoFlush=true;
            Action<string> log=s=>{file.WriteLine(DateTime.Now.ToString("HH:mm:ss")+"  "+s); message(s);};
            Action<string> warn=s=>{warnings++; log("Hinweis · "+s);};
            log(DateTime.Now.ToString("dd.MM.yyyy")+"   /   Saison "+year+"   /   "+"ChatGPT über Codex");
            var online=new Online(stop,log,transport);
            try {
                var entries=online.Discover(year,warn);
                int i=0,total=entries.Count;
                var existing=Reports(dir,warn);
                log(total+" Berichte für "+year+" gefunden.");
                foreach(var entry in entries) {
                    stop.ThrowIfCancellationRequested();
                    string path;
                    existing.TryGetValue(entry.Url.TrimEnd('/'),out path);
                    string prefix=(i+1)+" von "+total+" · ";
                    var tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
                    try {
                        if(path!=null) {
                            string numbered=Renumber(path,i+1);
                            skipped++; log((path==numbered?"Vorhanden":"Nummeriert")+" · "+Path.GetFileName(numbered)); continue;
                        }
                        var old=Existing(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dir)),"Redigiert"),entry.Url);
                        if(old!=null) {
                            string copy=Odt.CopyWithPhotosLast(old,stop,dir,entry.Url,i+1);
                            log("Ohne Neuübersetzung übernommen · "+Path.GetFileName(copy)); saved++; continue;
                        }
                        log(prefix+entry.Title);
                        string translated=chat.Translate(entry,(n,max,stage)=>progress(
                            (int)((i+0.8*n/max)*100/total),prefix+stage+" …"));
                        path=FileName(dir,translated,entry.Url,i+1);
                        if(ChatGPT.NeedsEdit(translated) || entry.Blocks.Any(b=>b.Kind!="img" && ChatGPT.NeedsEdit(b.Text)))
                            warn("Wortwahl oder Wochentag bitte prüfen · "+entry.Title);
                        int expected=entry.Blocks.Count(b=>b.Kind=="img"),current=0,count;
                        using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)) {
                            count=Odt.Export(output,entry,translated,year,url=>{
                                progress((int)((i+0.8)*100/total),prefix+"Lade Foto "+Math.Min(++current,expected)+"/"+expected);
                                return online.Picture(url);
                            },warn);
                        }
                        stop.ThrowIfCancellationRequested();
                        if(count!=expected) {
                            path=Path.ChangeExtension(path,"unvollständig.odt");
                            if(File.Exists(path)) { log("Vorhandene Teilfassung bleibt erhalten."); continue; }
                        }
                        File.Move(tmp,path);
                        photos+=count; saved++;
                        log("Gespeichert · "+count+" Fotos · "+Path.GetFileName(path));
                    } catch(OperationCanceledException) { throw; }
                    catch(InvalidOperationException) { throw; }
                    catch(Exception e) { warn(entry.Url+" · "+e.Message); }
                    finally { if(File.Exists(tmp)) File.Delete(tmp); i++; }
                }
                string result=saved+" gespeichert · "+skipped+" vorhanden · "+photos+" Fotos · "+warnings+" Hinweise";
                log(result);
                progress(100,total==0?"Keine Treffer für "+year:result);
                return result;
            } catch(OperationCanceledException) { log("Abgebrochen. Gespeicherte Dokumente bleiben erhalten."); throw; }
            catch(Exception e) { log("Gestoppt · "+e.Message); throw; }
        }
    }
}

internal sealed class MainForm : Form {
    readonly NumericUpDown year=new NumericUpDown();
    readonly TextBox folder=new TextBox(), history=new TextBox();
    readonly Button update=new Button(),connect=new Button(), layout=new Button();
    readonly Label account=new Label();
    readonly Button browse=new Button(), run=new Button(), open=new Button();
    readonly ProgressBar bar=new ProgressBar();
    readonly Label state=new Label();
    readonly Color navy=Color.FromArgb(18,49,76), teal=Color.FromArgb(0,110,117);
    CancellationTokenSource source;
    string lastDir;
    void Place(Control c,int x,int y,int w,int h,string t="") {
        c.SetBounds(x,y,w,h);
        if(t!="") c.Text=t;
        Controls.Add(c);
    }
    void Caption(string t,int x,int y,int w) {
        Place(new Label { ForeColor=navy,Font=new Font("Segoe UI",10,FontStyle.Bold)},x,y,w,24,t);
    }
    void ButtonStyle(Button b,Color bg,Color fg) {
        b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderSize=0;
        b.BackColor=bg; b.ForeColor=fg; b.Cursor=Cursors.Hand; b.Font=new Font("Segoe UI",10,FontStyle.Bold);
    }
    public MainForm() {
        SuspendLayout();
        Text="Korsar · Regattaberichte";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font=new Font("Segoe UI",10);
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(734,604); BackColor=Color.FromArgb(242,246,249);
        ForeColor=navy; StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.Sizable;
        MaximizeBox=true;
        MinimumSize=SizeFromClientSize(new Size(734,544));
        var banner=new Panel {BackColor=navy};
        Place(banner,0,0,734,100);
        banner.Paint+=(sender,args)=>{
            var g=args.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var sea=new SolidBrush(Color.FromArgb(86,218,206))) {
                g.FillPolygon(Brushes.White,new[]{new Point(31,65),new Point(62,17),new Point(62,65)});
                g.FillPolygon(sea,new[]{new Point(67,30),new Point(85,65),new Point(67,65)});
                g.FillPolygon(sea,new[]{new Point(26,70),new Point(90,70),new Point(78,79),new Point(35,79)});
            }
        };
        banner.Controls.Add(new Label {Text="Korsar  /  Regattaberichte",Location=new Point(110,16),Size=new Size(408,43),ForeColor=Color.White,Font=new Font("Segoe UI",20,FontStyle.Bold)});
        banner.Controls.Add(new Label {Text="korsar.pl     •     Polnisch → Deutsch     •     Ein ODT pro Bericht",Location=new Point(113,60),Size=new Size(400,28),ForeColor=Color.FromArgb(185,221,233)});
        update.Text="Updates prüfen";
        update.SetBounds(536,18,169,38);
        ButtonStyle(update,teal,Color.White);
        banner.Controls.Add(update);
        banner.Controls.Add(new Label {Anchor=AnchorStyles.Top|AnchorStyles.Right,Text=Updater.VersionText,Location=new Point(536,61),Size=new Size(169,26),TextAlign=ContentAlignment.TopCenter,ForeColor=Color.FromArgb(185,221,233)});
        update.Click+=(s,e)=>Updater.Show(this);
        Caption("Jahr",28,120,110); Caption("Übersetzung über ChatGPT",162,120,278);
        year.Minimum=1900; year.Maximum=2100; year.Value=DateTime.Today.Year;
        Place(year,28,148,105,32);
        Place(account,162,150,300,30,"Dein ChatGPT-Konto · Codex CLI");
        Place(connect,470,131,235,43,"ChatGPT verbinden");
        ButtonStyle(connect,Color.FromArgb(221,232,240),navy);
        connect.Click+=RunClicked;
        Caption("Speicherort",28,192,190);
        Place(folder,28,220,554,32,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Korsar-Berichte ChatGPT"));
        Place(browse,593,218,112,30,"Wählen …");
        ButtonStyle(browse,Color.FromArgb(221,232,240),navy);
        Place(new Label{ForeColor=Color.FromArgb(64,91,112)},28,255,679,27,"Übersetzung und Redaktion nutzen dein Codex-Kontingent. Ausgabe unter „Fertige Berichte“.");
        Place(run,28,291,404,45,"Jahr übersetzen und speichern");
        ButtonStyle(run,teal,Color.White);
        Place(open,446,291,259,45,"Berichte öffnen");
        ButtonStyle(open,Color.FromArgb(221,232,240),navy);
        Place(layout,28,348,677,35,"Vorhandene ODTs chronologisch nummerieren und Bilder ans Ende verschieben");
        ButtonStyle(layout,Color.FromArgb(221,232,240),navy);
        layout.Click+=RunClicked;
        Place(state,28,399,677,27,"Bereit");
        Place(bar,28,426,677,9);
        history.Multiline=true; history.ReadOnly=true; history.ScrollBars=ScrollBars.Vertical;
        history.BackColor=Color.White; history.ForeColor=navy; history.BorderStyle=BorderStyle.FixedSingle;
        history.Font=new Font("Segoe UI",9.5f);
        Place(history,28,450,677,126);
        const AnchorStyles right=AnchorStyles.Top|AnchorStyles.Right;
        const AnchorStyles wide=right|AnchorStyles.Left;
        banner.Anchor=folder.Anchor=run.Anchor=layout.Anchor=state.Anchor=bar.Anchor=wide;
        update.Anchor=connect.Anchor=browse.Anchor=open.Anchor=right;
        history.Anchor=wide|AnchorStyles.Bottom;
        browse.Click+=(s,e)=>{
            using(var dialog=new FolderBrowserDialog{Description="Zielordner für die Regattaberichte auswählen",SelectedPath=folder.Text})
                if(dialog.ShowDialog(this)==DialogResult.OK) folder.Text=dialog.SelectedPath;
        };
        open.Click+=(s,e)=>{
            try {
                string dir=lastDir??Target();
                if(Directory.Exists(dir)) Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
                else state.Text="Der Ordner wird beim ersten Export angelegt.";
            } catch(Exception ex) { state.Text=ex.Message; }
        };
        year.ValueChanged+=(s,e)=>lastDir=null;
        folder.TextChanged+=(s,e)=>lastDir=null;
        run.Click+=RunClicked;
        FormClosing+=(s,e)=>{ if(source!=null) { source.Cancel(); e.Cancel=true; state.Text="Breche ab …"; } };
        AcceptButton=run;
        ResumeLayout(true);
    }
    string Target() {
        if(String.IsNullOrWhiteSpace(folder.Text) || !Path.IsPathRooted(folder.Text.Trim()))
            throw new IOException("Bitte einen vollständigen Zielpfad auswählen.");
        return Path.Combine(Path.GetFullPath(folder.Text.Trim()),year.Value.ToString(),"Fertige Berichte");
    }
    async void RunClicked(object sender,EventArgs args) {
        if(source!=null) { source.Cancel(); run.Enabled=false; state.Text="Breche ab …"; return; }
        try {
            bool setup=sender==connect;
            int season=(int)year.Value;
            string[] oldFiles=null;
            if(sender==layout) {
                using(var picker=new OpenFileDialog{Title="Korsar-Berichte auswählen – die Originale bleiben erhalten",Filter="Korsar-Berichte (*.odt)|*.odt",Multiselect=true}) {
                    if(picker.ShowDialog(this)!=DialogResult.OK) return;
                    oldFiles=picker.FileNames;
                }
            }
            string dest=oldFiles==null?Target():Path.Combine(Path.GetDirectoryName(oldFiles[0]),"Bilder am Ende");
            lastDir=dest;
            history.Clear(); bar.Value=0;
            state.Text="Lese das Archiv von korsar.pl …";
            source=new CancellationTokenSource();
            year.Enabled=update.Enabled=connect.Enabled=layout.Enabled=folder.Enabled=browse.Enabled=false;
            run.Text="Abbrechen";
            var token=source.Token;
            Action<string> log=s=>BeginInvoke(new Action(()=>history.AppendText(s+Environment.NewLine)));
            Action<int,string> progress=(n,s)=>BeginInvoke(new Action(()=>{bar.Value=n;state.Text=s;}));
            if(oldFiles!=null) {
                int saved=await Task.Run(()=>Program.CopySelection(oldFiles,token,log,progress));
                state.Text=saved+" von "+oldFiles.Length+" Kopien erstellt · Originale unverändert";
                return;
            }
            state.Text="Prüfe ChatGPT-Anmeldung …";
            var chat=ChatGPT.Find(token);
            if(chat==null) {
                if(MessageBox.Show(this,"Für die automatische Übersetzung wird die offizielle Codex CLI benötigt. Jetzt über npm im lokalen Programmordner installieren? Danach meldest du dich im Browser mit ChatGPT an.","ChatGPT verbinden",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) {
                    state.Text="Einrichtung abgebrochen."; return;
                }
                state.Text="Installiere Codex CLI …";
                chat=await Task.Run(()=>ChatGPT.Install(token));
            }
            if(!await Task.Run(()=>chat.LoggedIn())) {
                state.Text="Bitte im Browser mit ChatGPT anmelden …";
                log("Schließe die Anmeldung im Browser ab. Du brauchst keinen API-Schlüssel.");
                await Task.Run(()=>chat.Login());
            }
            account.Text="Mit ChatGPT angemeldet";
            connect.Text="Verbindung prüfen";
            if(setup) { state.Text="Bereit. Wähle das Jahr und starte die Übersetzung."; return; }
            state.Text="Lese das Archiv von korsar.pl …";
            await Task.Run(()=>Program.Run(season,dest,chat,token,log,progress));
        } catch(OperationCanceledException) { state.Text="Abgebrochen"; }
        catch(Exception ex) { state.Text="Gestoppt · "+ex.Message; history.AppendText(ex.Message+Environment.NewLine); }
        finally {
            if(source!=null) source.Dispose();
            source=null; run.Text="Jahr übersetzen und speichern";
            run.Enabled=year.Enabled=update.Enabled=connect.Enabled=layout.Enabled=folder.Enabled=browse.Enabled=true;
        }
    }
}
}
