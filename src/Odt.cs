using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.IO.Compression;
using System.Threading;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Security;
using System.Globalization;
using System.Collections.Generic;

namespace Korsar {
// ODF requires an uncompressed mimetype with no ZIP extra field.
// Store all entries directly; JPEGs are already compressed.
internal sealed class Package {
    readonly BinaryWriter writer;
    readonly List<byte[]> directory=new List<byte[]>();
    static readonly uint[] crcTable = Enumerable.Range(0,256).Select(n=>{
        uint c=(uint)n;
        for(int i=0;i<8;i++) c=(c&1)==0 ? c>>1 : 0xedb88320u^(c>>1);
        return c;
    }).ToArray();
    public Package(Stream stream) { writer=new BinaryWriter(stream); }
    public void Add(string name,string xml) { Add(name,Encoding.UTF8.GetBytes(xml)); }
    public void Add(string name,byte[] data) {
        uint crc=0xffffffff;
        foreach(byte b in data) crc=crcTable[(crc^b)&255]^(crc>>8);
        var path=Encoding.ASCII.GetBytes(name);
        uint offset=checked((uint)writer.BaseStream.Position);
        using(var buf=new MemoryStream()) {
            var central=new BinaryWriter(buf);
            writer.Write(0x04034b50); central.Write(0x02014b50); central.Write((ushort)20);
            foreach(var w in new[]{writer,central}) {
                w.Write((ushort)20); w.Write(0); w.Write((ushort)0); w.Write((ushort)33);
                w.Write(~crc); w.Write(data.Length); w.Write(data.Length);
                w.Write((ushort)path.Length); w.Write((ushort)0);
            }
            central.Write((ushort)0); central.Write(0); central.Write(0); central.Write(offset); central.Write(path);
            directory.Add(buf.ToArray());
        }
        writer.Write(path); writer.Write(data);
    }
    public void Finish() {
        var offset=checked((uint)writer.BaseStream.Position);
        foreach(var entry in directory) writer.Write(entry);
        var length=checked((uint)writer.BaseStream.Position)-offset;
        writer.Write(0x06054b50); writer.Write(0); writer.Write(checked((ushort)directory.Count));
        writer.Write((ushort)directory.Count); writer.Write(length); writer.Write(offset); writer.Write((ushort)0);
        writer.Flush();
    }
}

internal static class Odt {
    const string Mime="application/vnd.oasis.opendocument.text";
    const string Namespaces=@" xmlns:office='urn:oasis:names:tc:opendocument:xmlns:office:1.0'
 xmlns:text='urn:oasis:names:tc:opendocument:xmlns:text:1.0'
 xmlns:style='urn:oasis:names:tc:opendocument:xmlns:style:1.0'
 xmlns:fo='urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0'
 xmlns:draw='urn:oasis:names:tc:opendocument:xmlns:drawing:1.0'
 xmlns:svg='urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0'
 xmlns:xlink='http://www.w3.org/1999/xlink' office:version='1.2'>";
    static string Escape(string s) {
        return SecurityElement.Escape(XmlConvert.VerifyXmlChars(s));
    }
    static string Paragraph(string name,string text) { return "<text:p text:style-name='"+name+"'>"+Escape(text)+"</text:p>"; }
    static string Style(string name,string size,string color,string more,string props) {
        return "<style:style style:name='"+name+"' style:family='paragraph'><style:paragraph-properties fo:margin-bottom='0.25cm' "+props+
            "/><style:text-properties fo:font-family='Calibri' fo:language='de' fo:country='DE' fo:font-size='"+size+"pt' fo:color='#"+color+"' "+more+"/></style:style>";
    }
    static string ManifestItem(string name,string mime) {
        return "<manifest:file-entry manifest:full-path='"+name+"' manifest:media-type='"+mime+"'/>";
    }
    static string Cm(double n) { return n.ToString("0.###",CultureInfo.InvariantCulture)+"cm"; }

    static byte[] Photo(byte[] bytes,out double width,out double height) {
        using(var input=new MemoryStream(bytes))
        using(var image=Image.FromStream(input,false,true)) {
            if((long)image.Width*image.Height>80000000) throw new InvalidDataException("Bild zu groß");
            if(image.PropertyIdList.Contains(274)) {
                int orientation=image.GetPropertyItem(274).Value[0];
                if(orientation==6) image.RotateFlip(RotateFlipType.Rotate90FlipNone);
                if(orientation==3) image.RotateFlip(RotateFlipType.Rotate180FlipNone);
                if(orientation==8) image.RotateFlip(RotateFlipType.Rotate270FlipNone);
            }
            double scale=Math.Min(16.4/image.Width,19.0/image.Height);
            scale=Math.Min(scale,2.54/85);
            width=image.Width*scale; height=image.Height*scale;
            double ratio=Math.Min(1,2400.0/Math.Max(image.Width,image.Height));
            using(var dst=new Bitmap(Math.Max(1,(int)(image.Width*ratio)),Math.Max(1,(int)(image.Height*ratio))))
            using(var gfx=Graphics.FromImage(dst))
            using(var output=new MemoryStream()) {
                gfx.Clear(Color.White);
                gfx.InterpolationMode=InterpolationMode.HighQualityBicubic;
                gfx.DrawImage(image,0,0,dst.Width,dst.Height);
                var codec=ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg");
                using(var ep=new EncoderParameters(1)) {
                    ep.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,91L);
                    dst.Save(output,codec,ep);
                }
                return output.ToArray();
            }
        }
    }
    // Use the same paragraph layout for new reports and unedited exports from earlier builds.
    static string PhotosLast(string content,out string title,out string url) {
        XNamespace office="urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        XNamespace text="urn:oasis:names:tc:opendocument:xmlns:text:1.0";
        XNamespace style="urn:oasis:names:tc:opendocument:xmlns:style:1.0";
        XNamespace fo="urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
        XDocument doc;
        using(var reader=XmlReader.Create(new StringReader(content),new XmlReaderSettings {
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16000000
        })) doc=XDocument.Load(reader,LoadOptions.PreserveWhitespace);
        var body=doc.Descendants(office+"text").Single();
        var paragraphs=body.Elements(text+"p").ToList();
        Func<XElement,string> kind=p=>(string)p.Attribute(text+"style-name");
        var source=paragraphs.SingleOrDefault(p=>kind(p)=="Source");
        if(source==null || !paragraphs.Any(p=>kind(p)=="Top" && p.Value.StartsWith("KORSAR")))
            throw new InvalidDataException("Bitte eine unveränderte ODT aus dem Korsar-Übersetzer auswählen.");
        title=paragraphs.Single(p=>kind(p)=="Title").Value.Trim();
        url=source.Descendants(text+"a").Select(a=>(string)a.Attribute(XName.Get("href","http://www.w3.org/1999/xlink"))).FirstOrDefault();
        if(title=="" || String.IsNullOrEmpty(url) || Archive.Link(url)=="") throw new InvalidDataException("Titel oder Quelle fehlt.");
        var photos=paragraphs.Where(p=>kind(p)=="Photo" || kind(p)=="PhotoCaption" || kind(p)=="caption").ToList();
        foreach(var p in photos) p.Remove();
        for(int i=0;i<photos.Count;i++) {
            var photo=photos[i];
            if(kind(photo)=="Photo" && i+1<photos.Count && kind(photos[i+1])=="caption") {
                var styles=doc.Root.Element(office+"automatic-styles");
                if(!styles.Elements(style+"style").Any(x=>(string)x.Attribute(style+"name")=="PhotoCaption")) {
                    var copy=new XElement(styles.Elements(style+"style").Single(x=>(string)x.Attribute(style+"name")=="Photo"));
                    copy.SetAttributeValue(style+"name","PhotoCaption");
                    copy.Element(style+"paragraph-properties").SetAttributeValue(fo+"keep-with-next","always");
                    styles.Add(copy);
                }
                photo.SetAttributeValue(text+"style-name","PhotoCaption");
            }
            body.Add(photo);
        }
        return doc.ToString(SaveOptions.DisableFormatting);
    }
    public static Entry ReadInfo(string path) {
        using(var zip=ZipFile.OpenRead(path)) {
            var report=zip.GetEntry("content.xml");
            if(report==null || report.Length>16000000) throw new InvalidDataException("Kein unterstützter Bericht.");
            XNamespace office="urn:oasis:names:tc:opendocument:xmlns:office:1.0";
            XNamespace text="urn:oasis:names:tc:opendocument:xmlns:text:1.0";
            XNamespace link="http://www.w3.org/1999/xlink";
            using(var data=report.Open())
            using(var reader=XmlReader.Create(data,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16000000})) {
                var body=XDocument.Load(reader).Descendants(office+"text").Single();
                var result=new Entry();
                foreach(var para in body.Elements(text+"p")) {
                    string kind=(string)para.Attribute(text+"style-name");
                    if(kind=="Title") result.Title=para.Value;
                    if(kind=="Top" && para.Value.StartsWith("KORSAR")) result.Published=Archive.YearOf(para.Value).ToString();
                    if(kind=="Source") result.Url=para.Descendants(text+"a").Select(a=>Archive.Link((string)a.Attribute(link+"href"))).FirstOrDefault();
                    if(kind=="p" || kind=="h") result.Blocks.Add(new Block(kind,para.Value));
                }
                if(String.IsNullOrEmpty(result.Title) || String.IsNullOrEmpty(result.Url) || result.Published=="")
                    throw new InvalidDataException("Kein unveränderter Korsar-Bericht.");
                return result;
            }
        }
    }
    public static string CopyWithPhotosLast(string original,CancellationToken cancel,string destination=null,string expectedUrl=null,int number=0) {
        var dir=destination??Path.Combine(Path.GetDirectoryName(original),"Bilder am Ende");
        string target;
        var tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        using(var zip=ZipFile.OpenRead(original)) {
            var report=zip.GetEntry("content.xml");
            if(report==null || report.Length>16000000 || zip.Entries.Count>2000 ||
                zip.Entries.Any(e=>e.Length>64000000 || e.FullName.Any(c=>c>127)) ||
                zip.Entries.Sum(e=>e.Length)>1000000000)
                throw new InvalidDataException("Kein unterstützter ODT-Export.");
            string content,title,url;
            using(var input=new StreamReader(report.Open(),Encoding.UTF8)) content=PhotosLast(input.ReadToEnd(),out title,out url);
            if(expectedUrl!=null && url.TrimEnd('/')!=expectedUrl.TrimEnd('/')) throw new InvalidDataException("Abweichende Berichtsquelle.");
            target=Program.FileName(dir,title,url,number);
            if(original.EndsWith(".unvollständig.odt",StringComparison.OrdinalIgnoreCase)) target=Path.ChangeExtension(target,"unvollständig.odt");
            if(File.Exists(target)) throw new IOException("Kopie bereits vorhanden.");
            Directory.CreateDirectory(dir);
            try {
                using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)) {
                    var package=new Package(output);
                    package.Add("mimetype",Mime);
                    package.Add("content.xml",content);
                    foreach(var part in zip.Entries) {
                        cancel.ThrowIfCancellationRequested();
                        if(part.FullName=="mimetype" || part.FullName=="content.xml") continue;
                        using(var input=part.Open())
                        using(var buffer=new MemoryStream()) {
                            input.CopyTo(buffer);
                            package.Add(part.FullName,buffer.ToArray());
                        }
                    }
                    package.Finish();
                }
                cancel.ThrowIfCancellationRequested();
                File.Move(tmp,target);
            } finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
        return target;
    }
    public static int Export(Stream stream,Entry entry,string title,int year,Func<string,byte[]> download,Action<string> warning) {
        var package=new Package(stream);
        package.Add("mimetype",Mime);
        var manifest=new StringBuilder("<manifest:manifest xmlns:manifest='urn:oasis:names:tc:opendocument:xmlns:manifest:1.0' manifest:version='1.2'>");
        manifest.Append(ManifestItem("/",Mime)+ManifestItem("content.xml","text/xml")+ManifestItem("styles.xml","text/xml"));
        package.Add("styles.xml","<office:document-styles"+Namespaces+@"<office:styles>
            <style:default-style style:family='paragraph'><style:paragraph-properties fo:orphans='2' fo:widows='2'/></style:default-style>
            </office:styles><office:automatic-styles><style:page-layout style:name='A4'>
            <style:page-layout-properties fo:page-width='21cm' fo:page-height='29.7cm' style:print-orientation='portrait' fo:margin='2cm'/>
            </style:page-layout></office:automatic-styles><office:master-styles><style:master-page style:name='Standard' style:page-layout-name='A4'/>
            </office:master-styles></office:document-styles>");
        var xml=new StringBuilder("<office:document-content"+Namespaces+"<office:automatic-styles>");
        const string bold="fo:font-weight='bold'", keep="fo:keep-with-next='always'";
        xml.Append(Style("Top","10","007B81",bold,keep)+Style("Title","22","123452",bold,keep)+Style("h","15","123452",bold,keep+" fo:margin-top='0.28cm'")+
            Style("p","11.5","172B3B","","fo:line-height='125%'")+Style("li","11.5","172B3B","","fo:margin-left='0.45cm'")+
            Style("caption","10","435D70","fo:font-style='italic'","fo:text-align='center'")+Style("Photo","10","214355","","fo:text-align='center'")+
            Style("Source","9","526878","","fo:margin-top='0.35cm' fo:border-top='0.02cm solid #B7D5D5' fo:padding-top='0.2cm'"));
        xml.Append("</office:automatic-styles><office:body><office:text>");
        xml.Append(Paragraph("Top","KORSAR    /    REGATTABERICHT    "+year)+Paragraph("Title",title));
        int count=0;
        foreach(Block b in entry.Blocks) {
            if(b.Kind!="img") { xml.Append(Paragraph(b.Kind,(b.Kind=="li"?"•  ":"")+b.Text)); continue; }
            byte[] photo=null;
            double w=0,h=0;
            string reason="";
            foreach(string address in new[]{b.Text,b.Fallback}.Where(x=>x!="").Distinct()) {
                try { photo=Photo(download(address),out w,out h); break; }
                catch(OperationCanceledException) { throw; }
                catch(Exception e) { reason=e.Message; }
            }
            if(photo==null) {
                warning("Foto fehlt ("+reason+") "+b.Text);
                xml.Append(Paragraph("caption","Foto nicht verfügbar · "+b.Text)); continue;
            }
            string path="Pictures/Foto"+(++count)+".jpg";
            package.Add(path,photo); manifest.Append(ManifestItem(path,"image/jpeg"));
            xml.Append("<text:p text:style-name='Photo'><draw:frame draw:name='Foto"+count+"' text:anchor-type='as-char' svg:width='"+Cm(w)+"' svg:height='"+Cm(h)+"'>"+
                "<draw:image xlink:href='"+path+"' xlink:type='simple' xlink:show='embed' xlink:actuate='onLoad'/></draw:frame></text:p>");
        }
        xml.Append("<text:p text:style-name='Source'>Maschinell aus dem Polnischen übersetzt · <text:a xlink:type='simple' xlink:href='"+Escape(entry.Url)+"'>Original auf korsar.pl</text:a></text:p>");
        string storedTitle,storedUrl;
        package.Add("content.xml",PhotosLast(xml+"</office:text></office:body></office:document-content>",out storedTitle,out storedUrl));
        package.Add("META-INF/manifest.xml",manifest+"</manifest:manifest>");
        package.Finish();
        return count;
    }
}
}
