using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class Brand {
    static void Soft(Graphics g, Brush b, float x, float y, float s, float radius) {
        using(var p=new GraphicsPath()) {
            float d=2*radius;
            p.AddArc(x,y,d,d,180,90); p.AddArc(x+s-d,y,d,d,270,90);
            p.AddArc(x+s-d,y+s-d,d,d,0,90); p.AddArc(x,y+s-d,d,d,90,90);
            p.CloseFigure(); g.FillPath(b,p);
        }
    }
    static void DrawMark(Graphics g, float x, float y, float size) {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TranslateTransform(x,y);
        g.ScaleTransform(size/256f,size/256f);
        using(var b=new LinearGradientBrush(new Point(18,4),new Point(213,245),Color.FromArgb(154,237,255),Color.FromArgb(99,70,236))) Soft(g,b,5,5,246,67);
        using(var b=new LinearGradientBrush(new Point(30,15),new Point(190,210),Color.FromArgb(63,157,252),Color.FromArgb(75,57,201))) Soft(g,b,12,12,232,59);
        Soft(g,Brushes.White,52,52,66,20); Soft(g,Brushes.PaleTurquoise,138,52,66,20);
        Soft(g,Brushes.Lavender,52,138,66,20); Soft(g,Brushes.White,138,138,66,20);
        g.Restore(state);
    }
    static void BuildIco(string outPath) {
        int[] sizes={16,24,32,48,64,128,256};
        using(var file=new BinaryWriter(File.Create(outPath))) {
            file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length, n=0;
            foreach(int size in sizes) {
                using(var img=new Bitmap(size,size,PixelFormat.Format32bppArgb))
                using(var g=Graphics.FromImage(img))
                using(var stream=new MemoryStream()) {
                    DrawMark(g,0,0,size);
                    img.Save(stream,ImageFormat.Png); byte[] data=stream.ToArray();
                    file.BaseStream.Position=6+16*n++; file.Write((byte)size);file.Write((byte)size);
                    file.Write((short)0);file.Write((short)1);file.Write((short)32);
                    file.Write(data.Length);file.Write(offset);file.BaseStream.Position=offset;
                    file.Write(data); offset+=data.Length;
                }
            }
        }
    }
    static void WritePng(string path, int width, int height, float markScale) {
        using(var img=new Bitmap(width,height,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(img)) {
            g.Clear(Color.Transparent);
            float mark=Math.Min(width,height)*markScale;
            DrawMark(g,(width-mark)/2f,(height-mark)/2f,mark);
            img.Save(path,ImageFormat.Png);
        }
    }
    static void BuildStoreAssets(string dir) {
        Directory.CreateDirectory(dir);
        int[] scales={100,125,150,200,400};
        var scaledSpecs=new[]{
            new{Prefix="StoreLogo",W=50,H=50,Scale=0.92f},
            new{Prefix="Square44x44Logo",W=44,H=44,Scale=0.92f},
            new{Prefix="SmallTile",W=71,H=71,Scale=0.72f},
            new{Prefix="Square150x150Logo",W=150,H=150,Scale=0.68f},
            new{Prefix="LargeTile",W=310,H=310,Scale=0.56f},
            new{Prefix="Wide310x150Logo",W=310,H=150,Scale=0.62f},
            new{Prefix="SplashScreen",W=620,H=300,Scale=0.46f},
        };
        foreach(var spec in scaledSpecs) {
            foreach(int s in scales) {
                int w=(int)Math.Ceiling(spec.W*s/100.0);
                int h=(int)Math.Ceiling(spec.H*s/100.0);
                WritePng(Path.Combine(dir,string.Format("{0}.scale-{1}.png",spec.Prefix,s)),w,h,spec.Scale);
            }
        }
        int[] targets={16,20,24,30,32,36,40,48,60,64,72,80,96,256};
        foreach(int t in targets) {
            WritePng(Path.Combine(dir,string.Format("Square44x44Logo.targetsize-{0}.png",t)),t,t,0.92f);
            WritePng(Path.Combine(dir,string.Format("Square44x44Logo.targetsize-{0}_altform-unplated.png",t)),t,t,0.94f);
            WritePng(Path.Combine(dir,string.Format("Square44x44Logo.targetsize-{0}_altform-lightunplated.png",t)),t,t,0.94f);
        }
    }
    static void Main(string[] args) {
        if(args.Length>=1 && string.Equals(args[0],"store",StringComparison.OrdinalIgnoreCase)) {
            string dir=args.Length>=2 ? args[1] : @"build\msix\staging\Assets";
            BuildStoreAssets(dir);
            return;
        }
        BuildIco(@"build\AppNest.ico");
    }
}
