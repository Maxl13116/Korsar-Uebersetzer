using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Korsar {
internal static class Updater {
    const string Releases="https://github.com/Maxl13116/Korsar-Uebersetzer/releases/";
    public const string Site=Releases+"latest";
    const string BinaryName="Korsar-Regattaberichte.exe";
    public static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
    public static string VersionText { get { return "v"+Current.ToString(3); } }
    public sealed class Release {
        public string tag {get;set;}
        public string digest {get;set;}
        public Version Version { get { return new Version(tag.Substring(1)+".0"); } }
    }
    internal static Release Parse(string json) {
        var rel=new JavaScriptSerializer().Deserialize<Release>(json);
        if(rel==null || !Regex.IsMatch(rel.tag??"", @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
           !Regex.IsMatch(rel.digest??"", @"\Asha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException("Ungültige Versionsdaten von GitHub.");
        return rel;
    }
    internal static bool IsDownload(Uri address) {
        if(address.Scheme!="https" || !address.IsDefaultPort || address.UserInfo!="") return false;
        return address.AbsoluteUri.StartsWith(Releases+"download/",StringComparison.Ordinal) ||
               address.Host=="release-assets.githubusercontent.com" || address.Host=="objects.githubusercontent.com";
    }
    static byte[] Fetch(string url,int limit,CancellationToken cancel) {
        Uri address=new Uri(url);
        for(int hop=0;hop<4;hop++) {
            cancel.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.Timeout=25000; req.ReadWriteTimeout=25000; req.AllowAutoRedirect=false;
            req.UserAgent="Korsar-Regattaberichte/"+VersionText;
            req.Accept="application/octet-stream";
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            try {
                using(cancel.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse()) {
                    if((int)response.StatusCode>=300) {
                        Uri next;
                        if(!Uri.TryCreate(address,response.Headers["Location"],out next) || !IsDownload(next))
                            throw new IOException("Unerwartete Weiterleitung. Update abgebrochen.");
                        address=next;
                        continue;
                    }
                    using(var input=response.GetResponseStream())
                    using(var output=new MemoryStream()) {
                        var buf=new byte[32768]; int n;
                        while((n=input.Read(buf,0,buf.Length))>0) {
                            cancel.ThrowIfCancellationRequested();
                            if(output.Length+n>limit) throw new InvalidDataException("Unerwartete Downloadgröße.");
                            output.Write(buf,0,n);
                        }
                        return output.ToArray();
                    }
                }
            } catch(WebException ex) {
                cancel.ThrowIfCancellationRequested();
                using(var resp=ex.Response as HttpWebResponse) {
                    var code=resp==null?0:(int)resp.StatusCode;
                    if(code==404) throw new IOException("Die Veröffentlichung ist noch nicht verfügbar. Bitte später erneut prüfen.");
                    if(code==403 || code==429) throw new IOException("GitHub hat den Abruf begrenzt. Bitte später erneut prüfen.");
                    throw new IOException("GitHub ist nicht erreichbar. Bitte später erneut versuchen.");
                }
            }
        }
        throw new IOException("Zu viele Weiterleitungen.");
    }
    internal static Release Latest(CancellationToken cancel) {
        return Parse(Encoding.UTF8.GetString(Fetch(Site+"/download/Korsar-Update.json",16384,cancel)));
    }
    internal static void Verify(byte[] data,string expected) {
        using(var hash=SHA256.Create()) {
            string digest="sha256:"+BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
            if(!String.Equals(expected,digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Prüfsumme stimmt nicht mit GitHub überein. Update abgebrochen.");
        }
    }
    internal static byte[] Download(Release rel,CancellationToken cancel) {
        var bytes=Fetch(Releases+"download/"+rel.tag+"/"+BinaryName,16000000,cancel);
        Verify(bytes,rel.digest);
        return bytes;
    }
    internal static void Install(string path,byte[] bytes,Release rel,Action<string> start) {
        if(rel.Version<=Current) throw new InvalidOperationException("Keine neuere Version.");
        Verify(bytes,rel.digest);
        string temp=Path.Combine(Path.GetDirectoryName(path),"Korsar-"+Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) output.Write(bytes,0,bytes.Length);
            if(AssemblyName.GetAssemblyName(temp).Version!=rel.Version) throw new InvalidDataException("Versionsnummer stimmt nicht überein.");
            Swap(path,temp,start);
            UpdateInstalledVersion(path,rel.Version);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    // The portable EXE uses the same updater. Only refresh our own Setup entry.
    static void UpdateInstalledVersion(string path,Version version) {
        const string key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Maxl13116.Korsar-Regattaberichte_is1";
        try {
            using(var entry=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key,true)) {
                if(entry==null) return;
                string dir=entry.GetValue("InstallLocation") as string;
                if(!String.IsNullOrEmpty(dir) && String.Equals(Path.Combine(dir,BinaryName),path,StringComparison.OrdinalIgnoreCase))
                    entry.SetValue("DisplayVersion",version.ToString(3));
            }
        } catch(Exception ex) {
            // A Windows display metadata error must not undo a successful restart.
            Trace.TraceWarning(ex.Message);
        }
    }

    internal static void Swap(string path,string temp,Action<string> start) {
        string backup=path+"."+VersionText+"."+Guid.NewGuid().ToString("N").Substring(0,8)+".bak";
        File.Move(path,backup);
        try {
            File.Move(temp,path);
            try { start(path); }
            catch { File.Move(path,temp); throw; }
        } catch {
            if(!File.Exists(path)) File.Move(backup,path);
            throw;
        }
    }
    public static void Show(Form owner) {
        using(var cancel=new CancellationTokenSource())
        using(var dialog=new Form {Text="Korsar · Updates",Font=owner.Font,StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(490,184)}) {
            var installed=new Label{Text="Installiert   "+VersionText,Left=20,Top=16,Width=450,Height=33,Font=new Font("Segoe UI",13,FontStyle.Bold)};
            var note=new Label{Text="Suche nach Updates …",Left=20,Top=60,Width=450,Height=58};
            var browser=new Button{Text="GitHub öffnen",Left=20,Top=126,Width=150,Height=37};
            var action=new Button{Text="Bitte warten …",Left=258,Top=126,Width=212,Height=37,Enabled=false};
            dialog.Controls.AddRange(new Control[]{installed,note,browser,action});
            browser.Click+=(s,e)=>{
                try { Process.Start(new ProcessStartInfo(Site){UseShellExecute=true}); }
                catch(Exception) { note.Text="Download unter "+Site; }
            };
            bool busy=false,restart=false;
            Release update=null;
            dialog.FormClosing+=(s,e)=>{if(busy){e.Cancel=true;cancel.Cancel();}};
            EventHandler run=async (s,e)=>{
                if(busy) return;
                busy=true;
                action.Enabled=false;
                try {
                    if(update==null) {
                        note.Text="Suche nach Updates …";
                        var rel=await Task.Run(()=>Latest(cancel.Token));
                        cancel.Token.ThrowIfCancellationRequested();
                        if(rel.Version<=Current) {
                            note.Text="Deine Version "+VersionText+" ist aktuell.";
                            action.Text="Schließen";
                            action.DialogResult=DialogResult.OK;
                            return;
                        }
                        update=rel;
                        note.Text=rel.tag+" ist verfügbar. Bei der Installation wird die alte EXE gesichert und das Programm neu gestartet.";
                        action.Text="Update installieren";
                        return;
                    }
                    note.Text="Lade "+update.tag+" und prüfe die Datei …";
                    byte[] data=await Task.Run(()=>Download(update,cancel.Token));
                    cancel.Token.ThrowIfCancellationRequested();
                    Install(Application.ExecutablePath,data,update,path=>{
                        if(Process.Start(new ProcessStartInfo(path){UseShellExecute=false})==null) throw new IOException("Neustart fehlgeschlagen.");
                    });
                    restart=true;
                } catch(OperationCanceledException) { }
                catch(Exception ex) {
                    note.Text=ex.Message;
                    update=null; action.Text="Erneut prüfen";
                } finally {
                    busy=false; action.Enabled=true;
                    if(restart || cancel.IsCancellationRequested) dialog.Close();
                }
            };
            dialog.Shown+=run;
            action.Click+=(s,e)=>{ if(action.DialogResult!=DialogResult.OK) run(s,e); };
            dialog.ShowDialog(owner);
            if(restart) owner.Close();
        }
    }
}
}
