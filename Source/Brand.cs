using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class Brand {
    static void Soft(Graphics g, Brush b, int x,int y,int s,int radius) {
        using(var p=new GraphicsPath()) {
            int d=2*radius;
            p.AddArc(x,y,d,d,180,90); p.AddArc(x+s-d,y,d,d,270,90);
            p.AddArc(x+s-d,y+s-d,d,d,0,90); p.AddArc(x,y+s-d,d,d,90,90);
            p.CloseFigure(); g.FillPath(b,p);
        }
    }
    static void Main() {
        int[] sizes={16,24,32,48,64,128,256};
        using(var file=new BinaryWriter(File.Create(@"build\AppNest.ico"))) {
            file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length, n=0;
            foreach(int size in sizes) {
                using(var img=new Bitmap(size,size))
                using(var g=Graphics.FromImage(img))
                using(var stream=new MemoryStream()) {
                    g.ScaleTransform(size/256f,size/256f); g.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var b=new LinearGradientBrush(new Point(18,4),new Point(213,245),Color.FromArgb(154,237,255),Color.FromArgb(99,70,236))) Soft(g,b,5,5,246,67);
                    using(var b=new LinearGradientBrush(new Point(30,15),new Point(190,210),Color.FromArgb(63,157,252),Color.FromArgb(75,57,201))) Soft(g,b,12,12,232,59);
                    Soft(g,Brushes.White,52,52,66,20); Soft(g,Brushes.PaleTurquoise,138,52,66,20);
                    Soft(g,Brushes.Lavender,52,138,66,20); Soft(g,Brushes.White,138,138,66,20);
                    img.Save(stream,ImageFormat.Png); byte[] data=stream.ToArray();
                    file.BaseStream.Position=6+16*n++; file.Write((byte)size);file.Write((byte)size);
                    file.Write((short)0);file.Write((short)1);file.Write((short)32);
                    file.Write(data.Length);file.Write(offset);file.BaseStream.Position=offset;
                    file.Write(data); offset+=data.Length;
                }
            }
        }
    }
}
