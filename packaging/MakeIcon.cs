using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

// Generate the sailboat icon for Explorer, the taskbar, the app and Setup.
static class MakeIcon {
    static byte[] Render(int size) {
        using(var image=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(image))
        using(var tile=new GraphicsPath())
        using(var blue=new LinearGradientBrush(new Point(18,0),new Point(76,100),
            Color.FromArgb(21,77,112),Color.FromArgb(10,33,59)))
        using(var sea=new SolidBrush(Color.FromArgb(86,218,206)))
        using(var output=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.ScaleTransform(size/100f,size/100f);
            tile.AddArc(2,2,40,40,180,90);
            tile.AddArc(58,2,40,40,270,90);
            tile.AddArc(58,58,40,40,0,90);
            tile.AddArc(2,58,40,40,90,90);
            tile.CloseFigure();
            g.FillPath(blue,tile);
            g.FillPolygon(Brushes.White,new[]{new Point(19,63),new Point(54,13),new Point(54,63)});
            g.FillPolygon(sea,new[]{new Point(60,29),new Point(82,63),new Point(60,63)});
            g.FillPolygon(sea,new[]{new Point(12,69),new Point(88,69),new Point(73,82),new Point(25,82)});
            image.Save(output,ImageFormat.Png);
            return output.ToArray();
        }
    }
    static void Main() {
        var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
        var images=sizes.Select(Render).ToArray();
        using(var w=new BinaryWriter(File.Create(@"build\Korsar.ico"))) {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++) {
                byte side=(byte)(sizes[i]%256);
                w.Write(side); w.Write(side);
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(images[i].Length); w.Write(offset);
                offset+=images[i].Length;
            }
            foreach(var bytes in images) w.Write(bytes);
        }
    }
}
