using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Korsar {
internal static class Chronology {
    static readonly string[] Polish="stycznia lutego marca kwietnia maja czerwca lipca sierpnia września października listopada grudnia".Split(' ');
    static readonly string[] German="Januar Februar März April Mai Juni Juli August September Oktober November Dezember".Split(' ');
    const string Day=@"(?:0?[1-9]|[12]\d|3[01])";
    const string Month=@"(?:0?[1-9]|1[0-2])";
    const string Sep=@"\s*(?:[-‐‑‒–—−]|bis(?:\s+zum)?|do)\s*";
    // A range can repeat the month or leave its first occurrence implicit.
    static readonly string MonthPart=@"(?:\s*[./]\s*"+Month+@"(?!\d)|\.?\s+(?:"+String.Join("|",Polish.Concat(German))+@")(?!\p{L}))";
    static readonly Regex Dates=new Regex(
        @"(?<![\d.])(?<day>"+Day+@")(?!\d)(?:(?<first>"+MonthPart+@")?\.?"+Sep+@"(?<end>"+Day+@")(?!\d))?(?<last>"+MonthPart+@")(?:[./ ]\s*(?<year>(?:19|20)\d\d)(?!\d))?",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    static int Number(string part) {
        string value=part.Trim(' ','.','/');
        int n;
        if(int.TryParse(value,out n)) return n;
        for(int i=0;i<12;i++)
            if(string.Equals(value,Polish[i],StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value,German[i],StringComparison.OrdinalIgnoreCase)) return i+1;
        return 0;
    }
    static DateTime Make(int year,int month,int day) {
        if(year<1 || year>9999 || month<1 || month>12 || day<1 || day>DateTime.DaysInMonth(year,month)) return DateTime.MaxValue;
        return new DateTime(year,month,day);
    }
    internal static DateTime Find(string input,int year) {
        DateTime single=DateTime.MaxValue;
        foreach(Match m in Dates.Matches(input??"")) {
            if(m.Groups["year"].Success && int.Parse(m.Groups["year"].Value)!=year) continue;
            int last=Number(m.Groups["last"].Value);
            int first=m.Groups["first"].Success ? Number(m.Groups["first"].Value) : last;
            DateTime d=Make(year,first,int.Parse(m.Groups["day"].Value));
            if(d==DateTime.MaxValue) continue;
            if(m.Groups["end"].Success) {
                DateTime end=Make(year,last,int.Parse(m.Groups["end"].Value));
                if(end!=DateTime.MaxValue && end>=d && (end-d).TotalDays<=31) return d;
            } else if(single==DateTime.MaxValue) single=d;
        }
        return single;
    }
    internal static DateTime Start(Entry entry,int year,Action<string> warn) {
        var d=Find(entry.Title,year);
        if(d!=DateTime.MaxValue) return d;
        var intro=String.Join(" ",entry.Blocks.Where(b=>b.Kind=="p" || b.Kind=="h").Select(b=>b.Text));
        d=Find(intro.Substring(0,Math.Min(1600,intro.Length)),year);
        if(d!=DateTime.MaxValue) return d;
        var pub=entry.Published??"";
        if(pub.Length<10 || !DateTime.TryParseExact(pub.Substring(0,10),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))
            d=Find(pub,year);
        warn((d==DateTime.MaxValue?"Kein Regattadatum, ans Ende gestellt":"Regattadatum unklar, sortiert nach Veröffentlichung am "+d.ToString("dd.MM.yyyy"))+" · "+entry.Title);
        return d;
    }
    public static List<Entry> Sort(IEnumerable<Entry> entries,Action<string> warn) {
        return entries.OrderBy(e=>Start(e,e.Year,warn)).ThenBy(e=>e.Url,StringComparer.Ordinal).ToList();
    }
    public static string Prefix(int number) {
        return number.ToString("D2",CultureInfo.InvariantCulture)+"_";
    }
}
}
