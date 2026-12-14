using System;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Linq;
using System.Collections.Generic;

namespace Korsar {
internal sealed class Online {
    readonly CancellationToken stop;
    readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=8000000};
    readonly Action<string> log;
    readonly Func<string,string,byte[]> fixture;
    public Online(CancellationToken cancel,Action<string> message,Func<string,string,byte[]> transport=null) {
        fixture=transport;
        stop=cancel; log=message;
    }
    void Wait(int ms) { if(fixture==null && stop.WaitHandle.WaitOne(ms)) stop.ThrowIfCancellationRequested(); }
    byte[] Request(string url,int limit=8000000) {
        stop.ThrowIfCancellationRequested();
        if(fixture!=null) return fixture(url,null);
        for(int i=0;;i++) {
            stop.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.Timeout=25000; req.ReadWriteTimeout=25000;
            req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            req.UserAgent="Mozilla/5.0 (Windows NT 10.0; Win64; x64) Korsar-Regattaberichte/1.0";
            req.AllowAutoRedirect=false;
            try {
                using(stop.Register(req.Abort)) {
                    using(var response=(HttpWebResponse)req.GetResponse()) {
                        if((int)response.StatusCode>=300) {
                            string next=Archive.Link(response.Headers["Location"],url);
                            if(Archive.Link(url)=="" || next=="" || i>=2) throw new IOException("Unerwartete Weiterleitung");
                            url=next; continue;
                        }
                        using(var input=response.GetResponseStream())
                        using(var result=new MemoryStream()) {
                            var chunk=new byte[32768]; int n;
                            while((n=input.Read(chunk,0,chunk.Length))>0) {
                                stop.ThrowIfCancellationRequested();
                                if(result.Length+n>limit) throw new IOException("Download zu groß");
                                result.Write(chunk,0,n);
                            }
                            return result.ToArray();
                        }
                    }
                }
            } catch(WebException e) {
                stop.ThrowIfCancellationRequested();
                int code=0;
                using(var resp=e.Response as HttpWebResponse) { if(resp!=null) code=(int)resp.StatusCode; }
                if(i<2 && (code==0 || code==429 || code>=500)) { Wait((code==429?5000:1200)*(i+1)); continue; }
                if(code==429) throw new InvalidOperationException("Zu viele Anfragen. Bitte später fortsetzen.");
                throw new IOException(new Uri(url).Host+" – "+(code>0?"HTTP "+code:e.Status.ToString()));
            }
        }
    }
    public byte[] Picture(string url) {
        var safe=Archive.Link(url);
        if(safe=="") throw new IOException("Externe Bildquelle");
        Wait(150);
        return Request(safe,32000000);
    }
    string Page(string address) { Wait(180); return Encoding.UTF8.GetString(Request(address)); }

    public List<Entry> Discover(int year,Action<string> warn) {
        var map=new Dictionary<string,Entry>();
        var pages=new Queue<string>(new[]{Archive.Index,Archive.Category});
        var visited=new HashSet<string>();
        while(pages.Count!=0) {
            var url=pages.Dequeue();
            if(!visited.Add(url)) continue;
            if(visited.Count>80) { warn("Zu viele Archivseiten."); break; }
            try { Archive.ReadPage(Page(url),url,map,pages); }
            catch(OperationCanceledException) { throw; }
            catch(Exception e) { warn("Archivseite nicht gelesen · "+url+" · "+e.Message); }
        }
        if(map.Count==0) throw new IOException("Keine Berichtslinks erkannt. Internetverbindung und Archiv prüfen.");
        log(map.Count+" Einträge im Archiv. Prüfe das Regattajahr …");
        var selected=new List<Entry>();
        foreach(var entry in map.Values) {
            stop.ThrowIfCancellationRequested();
            var y=Archive.YearOf(entry.Title);
            if(y>0 && y!=year) continue;
            try {
                Load(entry);
                if(entry.Year==year) {
                    selected.Add(entry);
                    if(y==0) log("Jahr aus dem Artikel · "+entry.Title+" → "+entry.Year);
                } else if(entry.Year==0) warn("Jahr unklar · "+entry.Url);
            }
            catch(OperationCanceledException) { throw; }
            catch(Exception e) { warn("Bericht nicht gelesen · "+entry.Url+" · "+e.Message); }
        }
        return Chronology.Sort(selected,warn);
    }
    void Load(Entry entry) {
        string html=Page(entry.Url);
        try {
            // Prefer WordPress' rendered content without theme navigation or footer.
            var api=Regex.Matches(html,@"(?is)<link\b[^>]*>").Cast<Match>()
                .Select(m=>Archive.Link(Archive.Attr(m.Value,"href"),entry.Url))
                .FirstOrDefault(link=>Regex.IsMatch(link,@"^https://korsar\.pl/wp-json/wp/v2/posts/\d+/?$"));
            if(api!=null) {
                var post=json.DeserializeObject(Page(api+"?_embed=wp:featuredmedia")) as Dictionary<string,object>;
                entry.Published=(string)post["date"];
                if(post.ContainsKey("_embedded")) {
                    var embedded=(Dictionary<string,object>)post["_embedded"];
                    if(embedded.ContainsKey("wp:featuredmedia")) {
                        var media=((object[])embedded["wp:featuredmedia"]).OfType<Dictionary<string,object>>().FirstOrDefault();
                        if(media!=null && media.ContainsKey("source_url")) entry.Cover=Archive.Link((string)media["source_url"]);
                    }
                }
                if(entry.Cover=="" && post.ContainsKey("featured_media") && Convert.ToInt32(post["featured_media"])>0) throw new FormatException("Titelbild über HTML laden");
                string rendered=(string)((Dictionary<string,object>)post["content"])["rendered"];
                Archive.ParseBody(entry,rendered); return;
            }
        } catch(OperationCanceledException) { throw; }
        catch(Exception ex) { log("Nutze die Artikelseite · "+ex.Message); }
        Archive.ReadArticle(entry,html);
    }
    public static IEnumerable<string> Split(string text,int limit) {
        while(text.Length>limit) {
            int n=text.LastIndexOfAny(new[]{'.','!','?'},limit-1);
            if(n<limit/2) n=text.LastIndexOf(' ',limit-1);
            n=n<limit/3 ? limit : n+1;
            if(char.IsHighSurrogate(text[n-1])) n--;
            yield return text.Substring(0,n).Trim();
            text=text.Substring(n).TrimStart();
        }
        if(text.Length>0) yield return text;
    }
}
}
