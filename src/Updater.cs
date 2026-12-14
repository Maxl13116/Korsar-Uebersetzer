using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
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
    public const string Site="https://github.com/Maxl13116/Korsar-Uebersetzer/releases/latest";
    const string Api="https://api.github.com/repos/Maxl13116/Korsar-Uebersetzer/releases/";
    public static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
    public static string VersionText { get { return "v"+Current.ToString(3); } }
    static readonly string TokenFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Korsar-Regattaberichte","github.dat");
    public sealed class Asset {
        public string name {get;set;}
        public long id {get;set;}
        public string digest {get;set;}
    }
    public sealed class Release {
        public string tag_name {get;set;}
        public Asset[] assets {get;set;}
        public bool prerelease {get;set;}
        public bool draft {get;set;}
        public Version Version { get { return new Version(tag_name.Substring(1)+".0"); } }
        public Asset Binary { get { return assets.Single(x=>x.name=="Korsar-Regattaberichte.exe"); } }
    }
    internal static Release Parse(string json) {
        var rel=new JavaScriptSerializer().Deserialize<Release>(json);
        if(rel==null || rel.draft || rel.prerelease || !Regex.IsMatch(rel.tag_name??"", @"^v\d{1,5}\.\d{1,5}\.\d{1,5}$") ||
           rel.assets==null || rel.Binary.id<=0 || !Regex.IsMatch(rel.Binary.digest??"", @"^sha256:[a-fA-F0-9]{64}$"))
            throw new InvalidDataException("Keine vollständige stabile Version auf GitHub gefunden.");
        return rel;
    }
    static byte[] Fetch(string resource,string token,bool binary,CancellationToken cancel) {
        Uri address=new Uri(Api+resource);
        for(int hop=0;hop<4;hop++) {
            cancel.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.Timeout=25000; req.ReadWriteTimeout=25000; req.AllowAutoRedirect=false;
            req.UserAgent="Korsar-Regattaberichte/"+VersionText;
            if(hop==0) {
                req.Accept=binary?"application/octet-stream":"application/vnd.github+json";
                req.Headers["Authorization"]="Bearer "+token;
            }
            try {
                using(cancel.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse()) {
                    if((int)response.StatusCode>=300) {
                        Uri next;
                        if(!binary || !Uri.TryCreate(address,response.Headers["Location"],out next) ||
                           next.Scheme!="https" || !next.IsDefaultPort || next.UserInfo!="" ||
                           !next.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Unerwartete Weiterleitung. Update abgebrochen.");
                        address=next;
                        continue;
                    }
                    using(var input=response.GetResponseStream())
                    using(var output=new MemoryStream()) {
                        var buf=new byte[32768]; int n;
                        while((n=input.Read(buf,0,buf.Length))>0) {
                            cancel.ThrowIfCancellationRequested();
                            if(output.Length+n>16000000) throw new InvalidDataException("Unerwartete Downloadgröße.");
                            output.Write(buf,0,n);
                        }
                        return output.ToArray();
                    }
                }
            } catch(WebException ex) {
                cancel.ThrowIfCancellationRequested();
                using(var resp=ex.Response as HttpWebResponse) {
                    var code=resp==null?0:(int)resp.StatusCode;
                    if(code==401 || code==403 || code==404) throw new UnauthorizedAccessException("Kein Zugriff auf die Veröffentlichung. GitHub-Token und Leserechte prüfen.");
                    throw new IOException("GitHub ist nicht erreichbar. Bitte später erneut versuchen.");
                }
            }
        }
        throw new IOException("Zu viele Weiterleitungen.");
    }
    internal static Release Latest(string token,CancellationToken cancel) {
        return Parse(Encoding.UTF8.GetString(Fetch("latest",token,false,cancel)));
    }
    internal static void Verify(byte[] data,string expected) {
        using(var hash=SHA256.Create()) {
            string digest="sha256:"+BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
            if(!String.Equals(expected,digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Prüfsumme stimmt nicht mit GitHub überein. Update abgebrochen.");
        }
    }
    internal static byte[] Download(Release rel,string token,CancellationToken cancel) {
        var bytes=Fetch("assets/"+rel.Binary.id,token,true,cancel);
        Verify(bytes,rel.Binary.digest);
        return bytes;
    }
    internal static void Install(string path,byte[] bytes,Release rel,Action<string> start) {
        if(rel.Version<=Current) throw new InvalidOperationException("Keine neuere Version.");
        Verify(bytes,rel.Binary.digest);
        string temp=Path.Combine(Path.GetDirectoryName(path),"Korsar-"+Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) output.Write(bytes,0,bytes.Length);
            if(AssemblyName.GetAssemblyName(temp).Version!=rel.Version) throw new InvalidDataException("Versionsnummer stimmt nicht überein.");
            Swap(path,temp,start);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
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
    static string ReadToken() {
        if(!File.Exists(TokenFile)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenFile),null,DataProtectionScope.CurrentUser)); }
        catch(CryptographicException) { return ""; }
    }
    static void SaveToken(string value) {
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile));
        File.WriteAllBytes(TokenFile,ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
    }
    public static void Show(Form owner) {
        using(var dialog=new Form {Text="Korsar · Updates",Font=owner.Font,StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(508,325)}) {
            var installed=new Label{Text="Installiert   "+VersionText,Left=20,Top=17,Width=275,Height=30,Font=new Font("Segoe UI",13,FontStyle.Bold)};
            var browser=new Button{Text="Neueste Version auf GitHub",Left=281,Top=14,Width=207,Height=36};
            var info=new Label{Text="Für den direkten Vergleich mit dem privaten Repository brauchst du ein GitHub-Token mit Leserecht für „Contents“. Alternativ kannst du die neue EXE oben über deinen Browser laden.",Left=20,Top=64,Width=468,Height=70};
            var link=new LinkLabel{Text="GitHub-Token erstellen",Left=20,Top=139,Width=207,Height=23};
            var secret=new TextBox{UseSystemPasswordChar=true,Left=20,Top=165,Width=468};
            var remember=new CheckBox{Text="Token für mein Windows-Konto verschlüsselt speichern",Left=20,Top=198,Width=465,Height=25};
            var note=new Label{Left=20,Top=233,Width=468,Height=42};
            var check=new Button{Left=279,Top=277,Height=34,Width=209,Text="Auf Updates prüfen"};
            var forget=new Button{Left=20,Top=277,Height=34,Width=170,Text="Token entfernen",Enabled=File.Exists(TokenFile)};
            dialog.Controls.AddRange(new Control[]{installed,browser,info,link,secret,remember,note,check,forget});
            browser.Click+=(s,e)=>Process.Start(new ProcessStartInfo(Site){UseShellExecute=true});
            link.LinkClicked+=(s,e)=>Process.Start(new ProcessStartInfo("https://github.com/settings/personal-access-tokens/new?name=Korsar-Updates&contents=read"){UseShellExecute=true});
            string saved=ReadToken();
            if(saved!="") { remember.Checked=true; note.Text="Gespeichertes Token wird verwendet."; }
            forget.Click+=(s,e)=>{try { File.Delete(TokenFile); saved=""; secret.Clear(); remember.Checked=forget.Enabled=false; note.Text="Lokales Token entfernt."; } catch(Exception){note.Text="Token konnte nicht entfernt werden.";}};
            bool busy=false,restart=false;
            var cancel=new CancellationTokenSource();
            dialog.FormClosing+=(s,e)=>{if(busy){e.Cancel=true;cancel.Cancel();}};
            check.Click+=async (s,e)=>{
                string token=secret.Text.Trim();
                if(token=="") token=saved;
                if(token=="") { note.Text="Token eintragen oder oben die GitHub-Seite öffnen.";secret.Focus();return; }
                busy=true;
                check.Enabled=link.Enabled=browser.Enabled=secret.Enabled=remember.Enabled=forget.Enabled=false;
                try {
                    note.Text="Prüfe aktuelle Version …";
                    var rel=await Task.Run(()=>Latest(token,cancel.Token));
                    cancel.Token.ThrowIfCancellationRequested();
                    if(remember.Checked) { SaveToken(token); saved=token; }
                    else if(saved!="") { File.Delete(TokenFile); saved=""; }
                    secret.Clear();
                    if(rel.Version<=Current) { note.Text="Deine Version "+VersionText+" ist aktuell."; return; }
                    note.Text=rel.tag_name+" ist verfügbar.";
                    if(MessageBox.Show(dialog,"Version "+rel.tag_name+" installieren und das Programm neu starten? Die bisherige EXE wird als Sicherung aufbewahrt.",
                        "Update verfügbar",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
                    note.Text="Lade Update und prüfe die Datei …";
                    byte[] data=await Task.Run(()=>Download(rel,token,cancel.Token));
                    cancel.Token.ThrowIfCancellationRequested();
                    Install(Application.ExecutablePath,data,rel,path=>{
                        if(Process.Start(new ProcessStartInfo(path){UseShellExecute=false})==null) throw new IOException("Neustart fehlgeschlagen.");
                    });
                    restart=true;
                } catch(OperationCanceledException) { }
                catch(Exception ex) { note.Text=ex.Message; }
                finally {
                    busy=false;
                    check.Enabled=link.Enabled=browser.Enabled=secret.Enabled=remember.Enabled=true;
                    forget.Enabled=File.Exists(TokenFile);
                    if(restart || cancel.IsCancellationRequested) dialog.Close();
                }
            };
            dialog.AcceptButton=check;
            dialog.ShowDialog(owner);
            cancel.Dispose();
            if(restart) owner.Close();
        }
    }
}
}
