using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Korsar {
internal sealed class Entry {
    public string Title, Url, Published = "", Cover = "";
    public List<Block> Blocks = new List<Block>();
    public int Year {
        get {
            int y = Archive.YearOf(Title);
            if (y > 0) return y;
            var intro = String.Join(" ", Blocks.Where(b => b.Kind != "img").Select(b => b.Text));
            intro = intro.Substring(0, Math.Min(intro.Length, 1250));
            var raceDate = Regex.Match(intro, @"(?i)\b\d{1,2}(?:\.\s*\d{1,2}\.|[\s–-]+(?:stycznia|lutego|marca|kwietnia|maja|czerwca|lipca|sierpnia|września|października|listopada|grudnia)\s+)\s*((?:19|20)\d{2})");
            if (raceDate.Success) return int.Parse(raceDate.Groups[1].Value);
            y = Archive.YearOf(Published);
            if (y == 0) y = Archive.YearOf(intro);
            return y == 0 ? Archive.YearOf(Url) : y;
        }
    }
}

internal sealed class Block {
    public string Kind, Text, Fallback;
    public Block(string kind, string text, string fallback = "") { Kind=kind; Text=text; Fallback=fallback; }
}

internal static class Archive {
    public const string Index = "https://korsar.pl/sprawozdania-z-regat/";
    public const string Category = "https://korsar.pl/category/sprawozdanie/";
    static readonly Regex Token = new Regex(@"(?is)<!--.*?-->|<(?:script|style|noscript|svg|iframe)\b[^>]*>.*?</(?:script|style|noscript|svg|iframe)\s*>|</?[a-z][\w:-]*(?:[^>""']|""[^""]*""|'[^']*')*>|[^<]+|<", RegexOptions.Compiled,TimeSpan.FromSeconds(4));
    public static string Clean(string s) {
        return Regex.Replace(WebUtility.HtmlDecode(s ?? "").Replace("\u200b",""),@"\s+"," ").Trim();
    }
    static string Plain(string s) { return Clean(Regex.Replace(s, "<[^>]*>", "")); }
    public static string Attr(string tag, string key) {
        var match=Regex.Match(tag,@"(?is)\s"+Regex.Escape(key)+@"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))");
        return WebUtility.HtmlDecode(match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value);
    }
    public static string Link(string s, string origin = Index) {
        Uri u;
        if (String.IsNullOrWhiteSpace(s) || !Uri.TryCreate(new Uri(origin),s.Trim(),out u) ||
            !(u.Scheme=="http" || u.Scheme=="https") || !u.IsDefaultPort || u.UserInfo.Length!=0 ||
            !(u.Host=="korsar.pl" || u.Host=="www.korsar.pl")) return "";
        return "https://korsar.pl"+u.PathAndQuery;
    }
    public static int YearOf(string s) {
        Match m=Regex.Match(s,@"(?<!\d)(?:19|20)\d{2}(?!\d)");
        return m.Success ? int.Parse(m.Value) : 0;
    }
    public static void ReadPage(string html, string url, Dictionary<string,Entry> results, Queue<string> pages) {
        bool category = url.StartsWith(Category);
        string title="";
        foreach (Match m in Regex.Matches(html,@"(?is)<(h[1-6]|a)\b([^>]*)>(.*?)</\1\s*>")) {
            string tag=m.Groups[1].Value.ToLowerInvariant(), sub=m.Groups[3].Value;
            string label=Plain(sub);
            if(tag!="a") {
                title=label;
                if(!category || tag!="h2") continue;
            }
            string link=Link(Attr(tag=="a"?m.Groups[2].Value:sub,"href"),url);
            if(link=="") continue;
            if(Regex.IsMatch(link,@"^https://korsar\.pl/(?:category/sprawozdanie|sprawozdania-z-regat)/page/\d+/?$")) {
                pages.Enqueue(link); continue;
            }
            if(category ? tag!="h2" : !label.StartsWith("Zobacz więcej",StringComparison.OrdinalIgnoreCase)) continue;
            if(title=="" || link==Index || link==Category || link=="https://korsar.pl/") continue;
            string key=link.TrimEnd('/');
            results[key]=new Entry { Title=title, Url=link };
        }
    }
    public static string PhotoId(string link) {
        return Regex.Replace(link.Split('?')[0], @"(?i)(?:-\d+x\d+|-scaled)(?=\.\w+$)", "");
    }
    static bool IsPhoto(string s) {
        return Regex.IsMatch(s,@"(?i)\.(?:png|jpe?g|gif|webp|bmp|avif)(?:\?|$)") && !Regex.IsMatch(s,@"(?i)/(?:cropped-)?logo[-_.]");
    }
    // Parse only the article body. Keep paragraph breaks and gallery positions.
    public static void ParseBody(Entry article, string body) {
        var blocks = new List<Block>();
        var seen=new HashSet<string>();
        StringBuilder buffer=new StringBuilder();
        string kind="p", anchor="";
        Action flush = () => {
            var s=Clean(buffer.ToString()); buffer.Clear();
            if(s.Length>0 && s!=article.Title) blocks.Add(new Block(kind,s));
        };
        foreach(Match token in Token.Matches(body)) {
            string raw=token.Value;
            if(raw[0]!='<' || raw.Length==1) { buffer.Append(raw); continue; }
            bool closing=raw.StartsWith("</");
            string tag=Regex.Match(raw,@"^</?([\w:-]+)").Groups[1].Value.ToLowerInvariant();
            if(tag=="a") { anchor=closing?"":Link(Attr(raw,"href"),article.Url); continue; }
            if(tag=="img") {
                if(Attr(raw,"class").Contains("emoji")) { buffer.Append(Attr(raw,"alt")); continue; }
                string src = new[]{"data-lazy-src","data-src","src"}.Select(k=>Attr(raw,k)).FirstOrDefault(s=>s!="" && !s.StartsWith("data:")) ?? "";
                string small=Link(src,article.Url), best=small;
                int width=0;
                foreach(var pair in (Attr(raw,"srcset")+","+Attr(raw,"data-srcset")).Split(',')) {
                    var item=Regex.Match(pair.Trim(),@"^(\S+)\s+(\d{1,6})w$");
                    if(!item.Success) continue;
                    int w=int.Parse(item.Groups[2].Value);
                    string candidate=Link(item.Groups[1].Value,article.Url);
                    if(w>width && IsPhoto(candidate)) { width=w; best=candidate; }
                }
                if(IsPhoto(anchor)) best=anchor;
                if(best=="" && Regex.IsMatch(src,@"(?i)^https?://.+/wp-content/uploads/")) best=src;
                if(best!="" && seen.Add(PhotoId(best))) {
                    flush(); blocks.Add(new Block("img",best,small));
                }
                continue;
            }
            if(tag=="td" || tag=="th") { if(closing) buffer.Append("  |  "); continue; }
            if(Regex.IsMatch(tag,@"^(p|div|section|h[1-6]|br|li|tr|ol|ul|figcaption|blockquote|figure|hr|pre|article)$")) {
                flush();
                if(tag!="br") kind=closing?"p":tag.StartsWith("h")?"h":tag=="figcaption"?"caption":tag=="li"?"li":"p";
            }
        }
        flush();
        if(IsPhoto(article.Cover) && !seen.Contains(PhotoId(article.Cover))) blocks.Insert(0,new Block("img",article.Cover));
        if(!blocks.Any(b=>b.Kind!="img" && b.Text.Length>=25)) throw new FormatException("Kein vollständiger Bericht erkannt.");
        article.Blocks=blocks;
    }
    public static void ReadArticle(Entry article,string html) {
        foreach(Match m in Regex.Matches(html,@"(?is)<(?:meta|time)\b[^>]*>")) {
            string name=Attr(m.Value,"property")+Attr(m.Value,"itemprop");
            if(name=="article:published_time" || name=="datePublished") article.Published=Attr(m.Value,"content");
            if(name=="og:image") article.Cover=Link(Attr(m.Value,"content"));
            if(article.Published=="") article.Published=Attr(m.Value,"datetime");
        }
        var date=Regex.Match(html,@"(?i)\b\d{1,2}\s+(?:stycznia|lutego|marca|kwietnia|maja|czerwca|lipca|sierpnia|września|października|listopada|grudnia)\s+20\d\d");
        if(article.Published=="") article.Published=date.Value;
        var start=Regex.Match(html,@"(?is)<(?:div|section)\b[^>]*(?:class\s*=\s*['""][^'""]*(?<![\w-])(?:entry-content|post-content|post_content|post-text|single-post-content|single_post_content|post-content-inner|article-content)(?![\w-])[^'""]*['""]|itemprop=['""]articleBody['""])[^>]*>");
        var meta=Regex.Match(html,@"(?is)<a\b[^>]*category/sprawozdanie/[^>]*>\s*Sprawozdanie\s*</a>");
        int pos=start.Success ? start.Index+start.Length : meta.Success ? meta.Index+meta.Length : 0;
        if(pos==0) throw new FormatException("Artikelanfang nicht erkannt.");
        string body=Regex.Split(html.Substring(pos),@"(?is)</article\s*>|<footer\b|<h[1-6]\b[^>]*>\s*Kontakt\s*</h|<div\b[^>]*class=['""][^'""]*(?:comments-area|post-navigation|related-posts|post-footer)\b")[0];
        if(meta.Success && meta.Index>=pos) body=html.Substring(meta.Index+meta.Length,Math.Max(0,pos+body.Length-meta.Index-meta.Length));
        var intro=Regex.Match(body,@"(?is)<(?:p|figure|h[2-6]|ul|ol|blockquote)\b|<img\b[^>]*wp-content/uploads/");
        if(intro.Success && (!start.Success || meta.Index>=pos || Regex.IsMatch(body.Substring(0,intro.Index),@"(?i)\d+\s*(Views|Likes)"))) body=body.Substring(intro.Index);
        if(article.Cover=="") {
            string header=html.Substring(0,Math.Max(pos,meta.Index));
            foreach(Match m in Regex.Matches(header,@"(?is)<img\b[^>]*wp-content/uploads/[^>]*>")) {
                string photo=Link(Attr(m.Value,"src"));
                if(IsPhoto(photo)) article.Cover=photo;
            }
        }
        ParseBody(article,body);
    }
}
}
