using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AppNest {
    // The icon is rendered at its final size in pixels. The source is retained
    // so that a move to a different monitor never enlarges a smaller copy.
    internal sealed class PixelIcon : FrameworkElement {
        readonly BitmapSource original;
        internal BitmapSource Displayed {get;private set;}
        internal static bool LiveResize;
        internal readonly bool Gloss,ClearGloss,LightTone;
        public PixelIcon(BitmapSource source,bool glass=false,bool clear=false,bool light=false) {
            Gloss=glass;ClearGloss=clear&&glass;LightTone=light;
            original=source;UseLayoutRounding=true;SnapsToDevicePixels=true;
            IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.LowQuality);
        }
        protected override void OnDpiChanged(DpiScale oldScale,DpiScale newScale) {
            base.OnDpiChanged(oldScale,newScale);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            var dpi=VisualTreeHelper.GetDpi(this);
            int boxWidth=Pixels(RenderSize.Width,dpi.DpiScaleX), boxHeight=Pixels(RenderSize.Height,dpi.DpiScaleY);
            if(boxWidth<1 || boxHeight<1)return;
            if(ClearGloss) {
                if(!LiveResize||Displayed==null)Displayed=IconFilter.Fit(original,boxWidth,boxHeight,true,true,LightTone);
                dc.DrawImage(Displayed,new Rect(0,0,boxWidth/dpi.DpiScaleX,boxHeight/dpi.DpiScaleY));
                return;
            }
            double ratio=Math.Min((double)boxWidth/original.PixelWidth,(double)boxHeight/original.PixelHeight);
            int w=Math.Max(1,Pixels(original.PixelWidth,ratio)), h=Math.Max(1,Pixels(original.PixelHeight,ratio));
            if(!LiveResize||Displayed==null)Displayed=IconFilter.Fit(original,w,h,Gloss,false,false);
            dc.DrawImage(Displayed,new Rect(((boxWidth-w)/2)/dpi.DpiScaleX,((boxHeight-h)/2)/dpi.DpiScaleY,
                w/dpi.DpiScaleX,h/dpi.DpiScaleY));
        }
        internal static int Pixels(double units,double scale) {
            return (int)Math.Round(units*scale,MidpointRounding.AwayFromZero);
        }
    }

    // Two separable Lanczos passes over premultiplied colour and alpha. This
    // keeps the colour of transparent pixels from bleeding into the silhouette.
    internal static class IconFilter {
        [ThreadStatic]static byte[] sourcePixels;
        [ThreadStatic]static float[] intermediate;
        static readonly Dictionary<int,Tap[]> filters=new Dictionary<int,Tap[]>();
        static readonly ConditionalWeakTable<BitmapSource,Dictionary<long,BitmapSource>> cache=
            new ConditionalWeakTable<BitmapSource,Dictionary<long,BitmapSource>>();
        sealed class Tap {
            public int First;
            public float[] Weights;
        }
        static double Sinc(double x) {
            if(Math.Abs(x)<1e-8)return 1;
            double angle=Math.PI*x;
            return Math.Sin(angle)/angle;
        }
        static Tap[] Weights(int from,int to) {
            int key=(from<<16)|to;
            Tap[] cached;
            if(filters.TryGetValue(key,out cached))return cached;
            double step=(double)from/to;
            double span=Math.Max(1,step);
            var result=new Tap[to];
            for(int d=0;d<to;d++) {
                double center=(d+.5)*step-.5;
                int first=Math.Max(0,(int)Math.Ceiling(center-3*span));
                int last=Math.Min(from-1,(int)Math.Floor(center+3*span));
                var values=new float[last-first+1];
                double total=0;
                for(int j=0;j<values.Length;j++) {
                    double delta=(first+j-center)/span;
                    double weight=Sinc(delta)*Sinc(delta/3);
                    values[j]=(float)weight;total+=weight;
                }
                for(int j=0;j<values.Length;j++)values[j]/=(float)total;
                result[d]=new Tap{First=first,Weights=values};
            }
            if(filters.Count>=24)filters.Clear();
            filters[key]=result;return result;
        }
        static byte Clip(float value, int upper) {
            return (byte)Math.Max(0,Math.Min(upper,(int)(value+.5f)));
        }
        internal static BitmapSource Fit(BitmapSource source,int w,int h,bool glass=false,bool clear=false,bool light=false) {
            var sizes=cache.GetOrCreateValue(source);
            long key=((long)w<<32)|(uint)h;
            if(glass)key|=long.MinValue;
            if(clear&&glass)key|=1L<<62;
            if(clear&&glass&&light)key|=1L<<61;
            BitmapSource existing;
            if(sizes.TryGetValue(key,out existing))return existing;
            int sw=source.PixelWidth, sh=source.PixelHeight;
            BitmapSource pixels=source;
            if(pixels.Format!=PixelFormats.Pbgra32)
                pixels=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
            int len=checked(sw*sh*4);
            if(sourcePixels==null||sourcePixels.Length<len)sourcePixels=new byte[len];
            var rgba=sourcePixels;pixels.CopyPixels(rgba,sw*4,0);
            int targetW=w, targetH=h;
            if(clear&&glass){
                int inner=Math.Max(4,(int)Math.Round(Math.Min(w,h)*.56));
                double ratio=Math.Min((double)inner/sw,(double)inner/sh);
                targetW=Math.Max(4,(int)Math.Round(sw*ratio));
                targetH=Math.Max(4,(int)Math.Round(sh*ratio));
            }
            var horizontal=Weights(sw,targetW);
            var vertical=Weights(sh,targetH);
            if(intermediate==null || intermediate.Length<targetW*sh*4)intermediate=new float[targetW*sh*4];
            var temp=intermediate;
            for(int x=0;x<targetW;x++) {
                var tap=horizontal[x];
                for(int y=0;y<sh;y++) {
                    int i=(y*sw+tap.First)*4;
                    float b=0,g=0,r=0,a=0;
                    foreach(float k in tap.Weights) {
                        b+=k*rgba[i];g+=k*rgba[i+1];r+=k*rgba[i+2];a+=k*rgba[i+3];i+=4;
                    }
                    int t=(y*targetW+x)*4;
                    temp[t]=b;temp[t+1]=g;temp[t+2]=r;temp[t+3]=a;
                }
            }
            var output=new byte[targetW*targetH*4];
            for(int y=0;y<targetH;y++) {
                var tap=vertical[y];
                for(int x=0;x<targetW;x++) {
                    int i=(tap.First*targetW+x)*4;
                    float b=0,g=0,r=0,a=0;
                    foreach(float k in tap.Weights) {
                        b+=k*temp[i];g+=k*temp[i+1];r+=k*temp[i+2];a+=k*temp[i+3];i+=4*targetW;
                    }
                    int t=(y*targetW+x)*4;
                    byte alpha=Clip(a,255);
                    output[t]=Clip(b,alpha);output[t+1]=Clip(g,alpha);output[t+2]=Clip(r,alpha);output[t+3]=alpha;
                }
            }
            if(clear&&glass)output=Liquid.GlassTile(output,targetW,targetH,w,h,light);
            else if(glass)Liquid.Coat(output,w,h);
            var result=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,output,w*4);
            result.Freeze();if(sizes.Count>=8)sizes.Clear();sizes.Add(key,result);
            return result;
        }
    }

    // Composite the glass first, then draw a single curved edge with a
    // device-pixel rim. Repeated rounded layers overdraw antialiasing.
    internal sealed class GlassPane : FrameworkElement {
        readonly Brush[] layers;
        readonly Brush outline;
        readonly double corner;
        readonly bool cacheBitmap;
        BitmapSource cached;
        int cachedW,cachedH;
        double cachedSx,cachedSy,cachedDipW,cachedDipH;
        Pen livePen;
        public GlassPane(double radius,Brush edge,bool cache,params Brush[] layers) {
            corner=radius;outline=edge;cacheBitmap=cache;this.layers=layers;SnapsToDevicePixels=false;
            outline.Freeze();
            RenderOptions.SetEdgeMode(this,EdgeMode.Unspecified);
            Unloaded+=delegate{cached=null;livePen=null;};
        }
        protected override void OnDpiChanged(DpiScale previous,DpiScale current) {
            base.OnDpiChanged(previous,current);cached=null;livePen=null;InvalidateVisual();
        }
        DrawingBrush Material(Rect bounds,double radius,double stroke) {
            var stack=new DrawingGroup();
            using(var draw=stack.Open()) {
                foreach(var layer in layers)draw.DrawRectangle(layer,null,bounds);
                // The rim straddles the outer path. The final silhouette clips its
                // outside half, so even the border has solid glass underneath.
                draw.DrawRoundedRectangle(null,new Pen(outline,stroke*2),bounds,radius,radius);
            }
            var material=new DrawingBrush(stack){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,
                ViewportUnits=BrushMappingMode.Absolute,Viewport=bounds,Stretch=Stretch.None};
            material.Freeze();return material;
        }
        protected override void OnRender(DrawingContext context) {
            var dpi=VisualTreeHelper.GetDpi(this);
            double sx=dpi.DpiScaleX, sy=dpi.DpiScaleY;
            int pxW=PixelIcon.Pixels(RenderSize.Width,sx), pxH=PixelIcon.Pixels(RenderSize.Height,sy);
            if(pxW<1||pxH<1)return;
            double width=pxW/sx, height=pxH/sy;
            double stroke=Math.Max(1,Math.Floor(sx+.5))/sx;
            if(width<=stroke||height<=stroke)return;
            double radius=Math.Round(corner*sx)/sx;
            var bounds=new Rect(0,0,width,height);
            if(PixelIcon.LiveResize && cached!=null && cachedDipW>0 && cachedDipH>0) {
                double ix=Math.Min(.24,(corner+2)/cachedDipW), iy=Math.Min(.24,(corner+2)/cachedDipH);
                var fill=new ImageBrush(cached){
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect(ix,iy,Math.Max(.1,1-2*ix),Math.Max(.1,1-2*iy)),
                    Stretch=Stretch.Fill
                };
                fill.Freeze();
                if(livePen==null||Math.Abs(livePen.Thickness-stroke)>1e-4){
                    livePen=new Pen(outline,stroke);livePen.Freeze();
                }
                double half=stroke*.5;
                var rimBounds=new Rect(half,half,Math.Max(0,width-stroke),Math.Max(0,height-stroke));
                double r=Math.Max(0,radius-half);
                context.DrawRoundedRectangle(fill,livePen,rimBounds,r,r);
                return;
            }
            if(cacheBitmap && !PixelIcon.LiveResize) {
                if(cached==null||cachedW!=pxW||cachedH!=pxH||cachedSx!=sx||cachedSy!=sy) {
                    var visual=new DrawingVisual();
                    using(var dc=visual.RenderOpen())
                        dc.DrawRoundedRectangle(Material(bounds,radius,stroke),null,bounds,radius,radius);
                    var bmp=new RenderTargetBitmap(pxW,pxH,96*sx,96*sy,PixelFormats.Pbgra32);
                    bmp.Render(visual);bmp.Freeze();
                    cached=bmp;cachedW=pxW;cachedH=pxH;cachedSx=sx;cachedSy=sy;
                    cachedDipW=width;cachedDipH=height;
                }
                context.DrawImage(cached,bounds);
                return;
            }
            cached=null;
            context.DrawRoundedRectangle(Material(bounds,radius,stroke),null,bounds,radius,radius);
        }
    }
}
