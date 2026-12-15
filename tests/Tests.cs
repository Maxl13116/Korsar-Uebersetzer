using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Text;
using System.Net;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
namespace Korsar {
internal static class Tests {
    const string Rough="Die Crew der „Szach“ traf am 19.06. /Freitag/ am Regattaort ein … aus verschiedenen Ecken Polens.";
    const string Edited="Am Freitag, dem 19. Juni, kam die Crew der „Szach“ aus verschiedenen Ecken Polens am Regattaort zusammen.";
    public sealed class Input { public Row[] parts {get;set;} }
    public sealed class Row {
        public int id {get;set;}
        public string kind {get;set;}
        public string original {get;set;}
        public string draft {get;set;}
    }
    static int checks;
    static void Check(bool success,string label) {
        if(!success) throw new Exception(label);
        Console.WriteLine("OK  "+label); checks++;
    }
    static void Inspect(string file,int images) {
        using(var z=ZipFile.OpenRead(file)) {
            Check(z.Entries[0].FullName=="mimetype" && z.Entries[0].Length==z.Entries[0].CompressedLength,"MIME");
            foreach(var entry in z.Entries.Where(x=>x.FullName.EndsWith(".xml")))
                using(var input=entry.Open()) XDocument.Load(input);
            using(var input=z.GetEntry("content.xml").Open()) {
                var xml=XDocument.Load(input);
                var paras=xml.Descendants().Single(e=>e.Name.LocalName=="text").Elements().ToArray();
                var styles=paras.Select(p=>p.Attributes().Single(a=>a.Name.LocalName=="style-name").Value).ToArray();
                Check(styles.Contains("Source") && styles.SkipWhile(t=>t!="Photo" && t!="PhotoCaption" && t!="caption")
                    .All(t=>t=="Photo" || t=="PhotoCaption" || t=="caption"),"Vollständiger Bericht vor allen Fotos");
                var refs=xml.Descendants().Where(x=>x.Name.LocalName=="image").Select(x=>x.Attributes().First(a=>a.Name.LocalName=="href").Value).ToArray();
                Check(refs.Length==images && refs.All(path=>path.StartsWith("Pictures/") && z.GetEntry(path)!=null),"Inline-Bilder");
                foreach(var path in refs) using(var stream=z.GetEntry(path).Open()) using(var photo=Image.FromStream(stream)) Check(photo.Width>0,"JPEG lesbar");
            }
        }
    }
    [STAThread] public static int Main(string[] args) {
        try {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            if(args.FirstOrDefault()=="login") { Console.Error.WriteLine("Logged in using ChatGPT"); return 0; }
            if(args.FirstOrDefault()=="exec") {
                if(!args.Contains("read-only") || !args.Contains("forced_login_method=chatgpt") || !args.Contains("features.shell_tool=false") || !File.Exists("schema.json")) return 5;
                string input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8).ReadToEnd();
                var json=new System.Web.Script.Serialization.JavaScriptSerializer();
                json.DeserializeObject(File.ReadAllText("schema.json"));
                var job=json.Deserialize<Input>(input.Substring(input.LastIndexOf('\n')+1));
                if(job.parts.Length!=2 || !job.parts[1].original.Contains("/piątek/") ||
                   job.parts[0].kind!="title" || job.parts[1].kind!="p") return 7;
                bool editing=job.parts[1].draft!=null;
                bool retry=input.Contains("Im letzten Entwurf");
                if(editing && (!input.Contains("Schlussredakteur") || !input.Contains("bolid"))) return 8;
                if(editing && (!input.Contains("Steuerleutebesprechung") || !input.Contains("Luvfass") ||
                    !input.Contains("Selbstironie") || !input.Contains("Erzählperspektive"))) return 11;
                if(editing && job.parts[1].draft!=(retry?"Korsar-Rennmaschinen":Rough)) return 10;
                if(!editing && !input.Contains("Übersetze den gesamten")) return 9;
                var result=new ChatGPT.Reply { parts=job.parts.Select(x=>new ChatGPT.Part {
                    id=x.id, text=x.id==1?"Regatta 2026":retry?Edited:editing?"Korsar-Rennmaschinen":Rough
                }).ToArray() };
                File.WriteAllText("result.json",json.Serialize(result));
                return 0;
            }
            if(args.Contains("--verify-release")) {
                var release=Updater.Latest(CancellationToken.None);
                Check(release.Version==Updater.Current,"Version auf GitHub");
                var downloaded=Updater.Download(release,CancellationToken.None);
                Check(downloaded.Length>10000,"Öffentlicher Download und SHA-256 ohne Anmeldung");
                var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".exe");
                try {
                    File.WriteAllBytes(path,downloaded);
                    Check(System.Reflection.AssemblyName.GetAssemblyName(path).Version==Updater.Current,"Versionsnummer der veröffentlichten EXE");
                } finally { File.Delete(path); }
                return 0;
            }
            if(args.Contains("--live")) {
                var online=new Online(CancellationToken.None,Console.WriteLine);
                var entries=online.Discover(2026,Console.WriteLine);
                Check(entries.Count>=10 && entries.Any(x=>x.Title.Contains("Niemiec")),"Saison 2026 mit IDM");
                var dates=entries.Select(x=>Chronology.Start(x,2026,Console.WriteLine).ToString("MM-dd")).ToList();
                Console.WriteLine("Regattastarts 2026: "+String.Join(", ",dates));
                Check(dates.SequenceEqual(dates.OrderBy(x=>x)) &&
                    new[]{"04-25","05-01","05-16","06-16","06-20","07-18","07-25","08-22","09-18","10-10"}.All(dates.Contains),
                    "Chronologie aller zehn Regatten 2026");
                var first=entries.First(x=>x.Url.Contains("puchar-jesieni-charzykowy"));
                Check(first.Blocks.Count(b=>b.Kind=="img")>=2,"Fotos aus Charzykowy");
                using(var f=File.Create("live.odt")) Odt.Export(f,first,first.Title,2026,online.Picture,Console.WriteLine);
                Inspect("live.odt",first.Blocks.Count(b=>b.Kind=="img"));
                return 0;
            }
            Check(Chronology.Find("Regaty 25-26.04.2026",2026)==new DateTime(2026,4,25),"Erster Tag im Zeitraum");
            Check(Chronology.Find("31.05-01.06 Mechelinki",2025)==new DateTime(2025,5,31),"Monatswechsel");
            Check(Chronology.Find("W dniach 16–19 czerwca 2026 roku",2026)==new DateTime(2026,6,16),"Polnischer Monatsname");
            Check(Chronology.Find("Puck, 12–14 września 2025r.",2025)==new DateTime(2025,9,12),"Polnische Kurzschreibweise");
            Check(Chronology.Find("Am 31. Mai bis 1. Juni 2025",2025)==new DateTime(2025,5,31),"Deutscher Monatswechsel");
            Check(Chronology.Find("Am 16. bis 19. Juni 2026",2026)==new DateTime(2026,6,16),"Deutscher Zeitraum");
            Check(Chronology.Find("12-13.07 Energa NordCup 2025",2025)==new DateTime(2025,7,12),"Getrenntes Jahr");
            Check(Chronology.Find("31.02.2026",2026)==DateTime.MaxValue,"Ungültiges Datum");
            Check(Chronology.Find("2026 · POL 75",2026)==DateTime.MaxValue,"Segelnummer ist kein Datum");
            Check(Chronology.Prefix(1)=="01_" && Chronology.Prefix(10)=="10_","Zweistellige Nummerierung");
            var entriesByUrl=new Dictionary<string,Entry>();
            var pages=new Queue<string>();
            Archive.ReadPage("<h5>Test 2026r.</h5><p>Text</p><a href='/test/'>Zobacz więcej</a>",Archive.Index,entriesByUrl,pages);
            Check(entriesByUrl.Count==1,"Übersicht");
            Archive.ReadPage("<h2><a href='/test/'>Test 2026r.</a></h2><h2><a href='/idm/'>IDM</a></h2><a href='/category/sprawozdanie/page/2/'>2</a>",Archive.Category,entriesByUrl,pages);
            Check(entriesByUrl.Count==2 && pages.Count==1,"Folgeseiten und Dubletten");
            Check(Archive.YearOf("12–14 września 2025r.")==2025 && Archive.YearOf("POL 12026")==0,"Jahresgrenzen");
            Check(Archive.Link("https://korsar.pl.example.org/img.jpg")=="","Domainprüfung");
            var item=entriesByUrl["https://korsar.pl/idm"];
            Archive.ReadArticle(item,@"<meta property='article:published_time' content='2027-01-02'><meta property='og:image' content='/a.jpg'>
                <article><div class='entry-content'><p>W dniach 16–19 czerwca 2026 roku &amp; test <b>POL 46</b>.</p>
                <figure><a href='/a.jpg'><img src='/a-150x150.jpg'></a><figcaption>Bild 1</figcaption></figure>
                <h3>Tag zwei</h3><ul><li>Rennen</li></ul><p>Ende<br>Gruß</p><img src='/b.jpg' srcset='/c.jpg 100w, /d.jpg 1200w'></div></article><h5>Kontakt</h5><img src='/logo.png'>");
            Check(item.Year==2026 && item.Blocks[0].Text.Contains("& test POL 46"),"Veranstaltungsdatum und Text");
            Check(item.Blocks.Count(b=>b.Kind=="img")==2 && item.Blocks.Last().Text.EndsWith("/d.jpg"),"Galerie und Titelbild");
            Check(item.Blocks.Any(b=>b.Kind=="li") && !item.Blocks.Any(b=>b.Text.Contains("Kontakt")),"Liste ohne Fußzeile");
            var fallback=new Entry {Title="Mechelinki",Url=Archive.Index};
            Archive.ReadArticle(fallback,"<img src='/wp-content/uploads/cover.jpg'><a href='/category/sprawozdanie/'>Sprawozdanie</a> 5 czerwca 2025 30 Views <p>Tekst bez daty i bez nagłówka.</p><h5>Kontakt</h5>");
            Check(fallback.Year==2025 && fallback.Blocks.Count==2,"Theme ohne entry-content");
            Check(String.Concat(Online.Split(new string('ą',3210),1150)).Length==3210,"Lange Absätze");
            Check(Program.FileName(".","A/B:?","https://korsar.pl/test/")!=Program.FileName(".","A/B:?","https://korsar.pl/test2/"),"Gleiche Titel");
            byte[] data;
            using(var bitmap=new Bitmap(250,120))
            using(var output=new MemoryStream()) {
                bitmap.Save(output,System.Drawing.Imaging.ImageFormat.Png);
                data=output.ToArray();
            }
            using(var stream=File.Create("probe.odt"))
                Odt.Export(stream,item,"Segeln & Wind <Test>",2026,url=>data,s=>{throw new Exception(s);});
            Inspect("probe.odt",2);
            string samples=Directory.CreateDirectory("Layout-"+Guid.NewGuid().ToString("N")).FullName;
            string old=Path.Combine(samples,"Alt.odt");
            using(var zip=ZipFile.OpenRead("probe.odt"))
            using(var output=File.Create(old)) {
                var oldPackage=new Package(output);
                foreach(var e in zip.Entries) using(var stream=e.Open()) {
                    if(e.FullName!="content.xml") {
                        using(var bytes=new MemoryStream()) { stream.CopyTo(bytes); oldPackage.Add(e.FullName,bytes.ToArray()); }
                        continue;
                    }
                    var doc=XDocument.Load(stream);
                    var ps=doc.Descendants().Single(n=>n.Name.LocalName=="text").Elements().ToList();
                    Check(ps[ps.Count-5].Value=="Gruß" && ps[ps.Count-2].Value=="Bild 1" &&
                        ps[ps.Count-3].Descendants().Any(n=>n.Name.LocalName=="image") &&
                        ps[ps.Count-1].Descendants().Any(n=>n.Name.LocalName=="image"),"Bildunterschrift folgt auf das erste Foto");
                    var first=ps[ps.Count-3];
                    var cap=ps[ps.Count-2];
                    first.Attributes().Single(a=>a.Name.LocalName=="style-name").Value="Photo";
                    doc.Descendants().Single(n=>n.Name.LocalName=="style" && n.Attributes().Any(a=>a.Value=="PhotoCaption")).Remove();
                    first.Remove(); cap.Remove();
                    ps[2].AddBeforeSelf(first,cap);
                    oldPackage.Add("content.xml",doc.ToString(SaveOptions.DisableFormatting));
                }
                oldPackage.Finish();
            }
            var before=File.ReadAllBytes(old);
            string copy=Odt.CopyWithPhotosLast(old,CancellationToken.None);
            Inspect(copy,2);
            Check(File.ReadAllBytes(old).SequenceEqual(before),"Vorhandene ODT bleibt unverändert");
            using(var a=ZipFile.OpenRead("probe.odt"))
            using(var b=ZipFile.OpenRead(copy)) {
                foreach(var file in a.Entries) using(var left=file.Open()) using(var right=b.GetEntry(file.FullName).Open())
                using(var l=new MemoryStream()) using(var r=new MemoryStream()) {
                    left.CopyTo(l); right.CopyTo(r);
                    Check(l.ToArray().SequenceEqual(r.ToArray()),"Identisch nach Neuanordnung · "+file.FullName);
                }
            }
            string dir=Directory.CreateDirectory("Demo-"+Guid.NewGuid().ToString("N")).FullName;
            var chat=new ChatGPT(System.Reflection.Assembly.GetExecutingAssembly().Location,CancellationToken.None);
            Check(chat.LoggedIn(),"Testanmeldung über CLI");
            Func<string,string,byte[]> fixture=(url,payload)=>{
                string result;
                if(url==Archive.Index) result="<h5>Test 2026</h5><a href='/test/'>Zobacz więcej</a>";
                else if(url==Archive.Category) result="<h2><a href='/skip/'>Regaty 2025</a></h2>";
                else if(url=="https://korsar.pl/test/") result="<link rel='alternate' href='/wp-json/wp/v2/posts/37'>";
                else if(url.Contains("posts/37?")) result=@"{""date"":""2026-05-01"",""content"":{""rendered"":""<p>Załoga „Szacha” na miejsce dotarła w dniu 19.06. /piątek/ …z różnych stron Polski.</p><img src='/test.jpg'>""}}";
                else if(url=="https://korsar.pl/test.jpg") return data;
                else throw new Exception("URL "+url);
                return Encoding.UTF8.GetBytes(result);
            };
            {
                var target=Path.Combine(dir,"ChatGPT");
                var steps=new List<string>();
                var summary=Program.Run(2026,target,chat,CancellationToken.None,Console.WriteLine,(n,s)=>steps.Add(s),fixture);
                Check(steps.Count>=2 && steps[0].Contains("Übersetze") && steps[1].Contains("Redigiere"),"Redaktion folgt auf Übersetzung");
                Check(steps.Any(t=>t.Contains("Prüfe Formulierungen")),"Unübliche Wortwahl löst Korrektur aus");
                Check(summary.StartsWith("1 gespeichert") && summary.EndsWith("0 Hinweise"),"Jahreslauf mit simuliertem Dienst");
                var resultFile=Directory.GetFiles(target,"*.odt").Single();
                Inspect(resultFile,1);
                Check(Path.GetFileName(resultFile)=="01_Regatta 2026.odt","Deutscher Titel als Dateiname");
                using(var z=ZipFile.OpenRead(resultFile))
                using(var input=z.GetEntry("content.xml").Open()) {
                    var prose=XDocument.Load(input).Root.Value;
                    Check(prose.Contains(Edited),"Redigierter Szach-Absatz im ODT (simulierte Redaktion)");
                    Check(!prose.Contains("/Freitag/") && !prose.Contains(Rough),"Keine Rohfassung im ODT");
                }
                Check(Program.Run(2026,target,chat,CancellationToken.None,Console.WriteLine,(n,s)=>{},fixture).Contains("1 vorhanden"),"Fortsetzen");
                var early=new Entry{Url="https://korsar.pl/early/",Title="Pierwsze 25–26.04.2026"};
                early.Blocks.Add(new Block("p","Im April fand unsere erste Regatta statt."));
                var earlierFile=Program.FileName(target,"Frühjahrsregatta",early.Url);
                using(var output=File.Create(earlierFile))
                    Odt.Export(output,early,"Frühjahrsregatta 25.–26. April 2026",2026,x=>data,Console.WriteLine);
                Func<string,string,byte[]> expanded=(url,payload)=>{
                    if(url==Archive.Category) return Encoding.UTF8.GetBytes("<h2><a href='/early/'>Pierwsze 25–26.04.2026</a></h2>");
                    if(url==early.Url) return Encoding.UTF8.GetBytes("<article><div class='entry-content'><p>Im April fand unsere erste Regatta statt.</p></div></article>");
                    return fixture(url,payload);
                };
                var savedBytes=File.ReadAllBytes(resultFile);
                var expandedResult=Program.Run(2026,target,null,CancellationToken.None,Console.WriteLine,(n,s)=>{},expanded);
                var later=Path.Combine(target,"02_Regatta 2026.odt");
                var earlier=Path.Combine(target,"01_Frühjahrsregatta.odt");
                Check(expandedResult.Contains("2 vorhanden") && File.Exists(earlier) && File.Exists(later) &&
                      !File.Exists(resultFile) && File.ReadAllBytes(later).SequenceEqual(savedBytes),"Ältere Regatta nachträglich einordnen, Inhalt erhalten");
                Check(Program.CopySelection(new[]{later,earlier},CancellationToken.None,Console.WriteLine,(n,s)=>{})==2 &&
                      File.Exists(Path.Combine(target,"Bilder am Ende","01_Frühjahrsregatta 25.–26. April 2026.odt")),"ODT-Auswahl chronologisch kopiert");
                var legacy=Directory.CreateDirectory(Path.Combine(dir,"Redigiert")).FullName;
                var oldName=Program.FileName(legacy,"Regaty 2026","https://korsar.pl/test/");
                File.Copy(later,oldName);
                var fresh=Path.Combine(dir,"Fertige Berichte");
                Program.Run(2026,fresh,null,CancellationToken.None,Console.WriteLine,(n,s)=>{},fixture);
                Check(File.Exists(oldName) && File.Exists(Path.Combine(fresh,Path.GetFileName(resultFile))),"Deutsche Kopie vorhandener Übersetzung ohne ChatGPT");
            }
            Check(ChatGPT.NeedsEdit(Rough) && ChatGPT.NeedsEdit("Korsar-Rennmaschinen") &&
                  ChatGPT.NeedsEdit("die Rennmaschine") && !ChatGPT.NeedsEdit(Edited) &&
                  !ChatGPT.NeedsEdit("Auf dem Bootsplatz lagen zehn Korsare."),"Wochentag und Wortwahl");
            var source=new List<ChatGPT.Part>{new ChatGPT.Part{id=1,text="Tekst"}};
            foreach(string bad in new[]{@"{""parts"":[]}",@"{""parts"":[{""id"":2,""text"":""Test""}]}",@"{""parts"":[{""id"":1,""text"":"" ""}]}"}) {
                bool rejected=false;
                try { ChatGPT.Validate(bad,source); } catch(FormatException) { rejected=true; }
                Check(rejected,"Fehlerhafte ChatGPT-Antwort abgewiesen");
            }
            int warnings=0;
            using(var stream=new MemoryStream()) Check(Odt.Export(stream,item,"Test",2026,url=>{throw new IOException();},s=>warnings++)==0 && warnings==2,"Fehlende Bilder");
            var digest="sha256:"+new string('a',64);
            var rel=Updater.Parse(@"{""tag"":""v1.0.100"",""digest"":"""+digest+@"""}");
            Check(rel.Version>new Version(1,0,99,0),"Numerischer Versionsvergleich");
            Check(Updater.IsDownload(new Uri("https://github.com/Maxl13116/Korsar-Uebersetzer/releases/download/v1.0.6/Korsar-Update.json")) &&
                Updater.IsDownload(new Uri("https://release-assets.githubusercontent.com/file")),"GitHub-Weiterleitungen");
            Check(!Updater.IsDownload(new Uri("http://release-assets.githubusercontent.com/file")) &&
                !Updater.IsDownload(new Uri("https://github.com/example/example/releases/download/file")) &&
                !Updater.IsDownload(new Uri("https://release-assets.githubusercontent.com.example.org/file")),"Fremde Update-Ziele ausgeschlossen");
            bool failed=false;
            try { Updater.Verify(data,digest); } catch(InvalidDataException) { failed=true; }
            Check(failed,"Falsche Prüfsumme abgelehnt");
            Check(Updater.VersionText=="v1.0."+(Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER")??"0"),"Build-Nummer");
            string app=Path.Combine(samples,"App.exe"), replacement=Path.Combine(samples,"Neu.tmp");
            File.WriteAllText(app,"vorher");
            File.WriteAllText(replacement,"nachher");
            try { Updater.Swap(app,replacement,file=>{ throw new IOException("Startfehler"); }); }
            catch(IOException) {}
            Check(File.ReadAllText(app)=="vorher" && File.Exists(replacement),"Alte Version bei Startfehler wiederhergestellt");
            bool started=false;
            Updater.Swap(app,replacement,file=>started=File.ReadAllText(file)=="nachher");
            Check(started && Directory.GetFiles(samples,"*.bak").Length==1,"Version ersetzt und Sicherung vorhanden");
            Application.EnableVisualStyles();
            using(var form=new MainForm()) {
                form.ShowInTaskbar=false;
                form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-16000,-16000);
                form.Show();
                form.Refresh();
                using(var view=new Bitmap(form.Width,form.Height)) {
                    form.DrawToBitmap(view,new Rectangle(0,0,form.Width,form.Height));
                    view.Save("fenster.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                Check(form.Controls.OfType<Button>().Count()==5,"Fenster");
                Check(form.MaximizeBox && form.FormBorderStyle==FormBorderStyle.Sizable && form.Icon!=null,"Fenster mit Symbol und Maximieren");
                var log=form.Controls.OfType<TextBox>().Single(t=>t.Multiline);
                var folder=form.Controls.OfType<TextBox>().Single(t=>!t.Multiline);
                var banner=form.Controls.OfType<Panel>().Single();
                var update=banner.Controls.OfType<Button>().Single();
                var choose=form.Controls.OfType<Button>().Single(b=>b.Text.StartsWith("Wählen"));
                var bounds=log.Bounds;
                int left=update.Left, width=folder.Width, gap=choose.Left-folder.Right;
                var original=form.ClientSize;
                form.ClientSize=new Size(original.Width+240,original.Height+112);
                Check(log.Width==bounds.Width+240 && log.Height==bounds.Height+112,"Protokoll wächst in beide Richtungen");
                Check(update.Left==left+240 && folder.Width==width+240 && choose.Left-folder.Right==gap && gap>0,"Update und Ordnerauswahl bleiben rechts");
                form.ClientSize=original;
                Check(log.Bounds==bounds && update.Left==left,"Fenstergröße wiederhergestellt");
                Check(form.Controls.OfType<Panel>().SelectMany(box=>box.Controls.OfType<Button>()).Any(b=>b.Text=="Updates prüfen"),"Update-Schaltfläche");
            }
            Console.WriteLine(checks+" Prüfungen erfolgreich.");
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
}
