using System;
using System.Windows.Media;

namespace AppNest {
    internal static class Sizes {
        internal static readonly int[] Icons={32,40,48,56,64,72,80,88,96};
        internal static readonly int[] Widths={320,340,388,436,484,532,596,660,724,788,852,916,980};
        internal static readonly int[] Tiles={60,72,84,96,108,120,132};
        internal static readonly int[] Rows={0,1,2,3,4,5,6};
        internal static int Step(int[] choices,int value,int delta){
            if(delta>0)for(int i=0;i<choices.Length;i++){if(choices[i]>value)return choices[i];}
            if(delta<0)for(int i=choices.Length-1;i>=0;i--){if(choices[i]<value)return choices[i];}
            return value;
        }
        internal static int Columns(int width,int icon){
            return Math.Max(1,(width-40-18)/Math.Max(80,icon+24));
        }
    }
    internal sealed class Palette {
        internal static readonly string[] Names={"Grey","Black","White","Midnight","Violet","Jade"};
        readonly string start,end,highlight,reflection;
        public readonly bool Light;
        Palette(string a,string b,string c,string d,bool light=false) {
            start=a;end=b;highlight=c;reflection=d;Light=light;
        }
        internal static Palette For(string name){
            switch(name) {
                case "Black": return new Palette("#08090D","#020307","#42434A","#30303C");
                case "White": return new Palette("#FFFFFF","#E3EAF4","#FFFFFF","#BECBF8",true);
                case "Midnight": return new Palette("#142239","#0A1023","#61C1FF","#7769E5");
                case "Violet": return new Palette("#412A68","#211534","#E1A1FF","#8185FF");
                case "Jade": return new Palette("#124841","#081F29","#76FECB","#48ADCF");
                default: return new Palette("#484D57","#222532","#CBD7E3","#939CB6");
            }
        }
        internal Brush Tint(int blur) {
            int a=(Light?211:177)+(blur==1?29:blur==2?-28:0);
            if(start=="#08090D")a+=23;
            var ca=Glass.C(start);var cb=Glass.C(end);
            ca.A=(byte)Math.Min(249,a);cb.A=(byte)Math.Min(250,a+(Light?-20:24));
            var brush=new LinearGradientBrush(ca,cb,67);brush.Freeze();return brush;
        }
        internal Brush Shine(bool top){
            return Glass.Glow((top?"#59":"#64")+(top?highlight:reflection).Substring(1),
                top?.01:1.03,top?-.22:1.16,top?.84:.82);
        }
        internal Brush Swatch(){
            var gradient=new LinearGradientBrush{StartPoint=new System.Windows.Point(.13,0),EndPoint=new System.Windows.Point(.87,1)};
            gradient.GradientStops.Add(new GradientStop(Glass.C(highlight),0));
            gradient.GradientStops.Add(new GradientStop(Glass.C(start),.38));
            gradient.GradientStops.Add(new GradientStop(Glass.C(end),.82));
            gradient.GradientStops.Add(new GradientStop(Glass.C(reflection),1));
            gradient.Freeze();return gradient;
        }
    }

    // Highlights and inner reflections follow the icon's own silhouette.
    // Work on the final raster and preserve clean premultiplied antialiased alpha.
    internal static class Liquid {
        static double Unit(double x){return x<0?0:x>1?1:x;}
        static double Ramp(double x){x=Unit(x);return x*x*(3-2*x);}
        static double Band(double x){return 1/(1+x*x);}
        static double Sample(double[] field,int x,int y,int w,int h){
            if(x<0||x>=w||y<0||y>=h)return 0;
            return field[y*w+x];
        }
        public static void Coat(byte[] bgra,int w,int h){
            int span=Math.Max(1,(int)Math.Round(Math.Min(w,h)*.044));
            double[] fan=new double[span*2+1];
            double sum=0;
            for(int i=-span;i<=span;i++){
                double weight=Math.Exp(-2.0*i*i/(span*span));fan[i+span]=weight;sum+=weight;
            }
            for(int i=0;i<fan.Length;i++)fan[i]/=sum;
            var row=new double[w*h];var height=new double[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                double val=0;
                for(int j=-span;j<=span;j++)if(x+j>=0&&x+j<w)val+=fan[j+span]*bgra[(y*w+x+j)*4+3]/255.0;
                row[y*w+x]=val;
            }
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                double val=0;
                for(int j=-span;j<=span;j++)val+=fan[j+span]*Sample(row,x,y+j,w,h);
                height[y*w+x]=val;
            }
            int delta=Math.Max(1,(int)Math.Round(span*.52));
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int k=y*w+x,i=k*4;
                double a=bgra[i+3];if(a==0)continue;
                double u=(x+.5)/w,v=(y+.5)/h;
                double dx=Sample(height,x+delta,y,w,h)-Sample(height,x-delta,y,w,h);
                double dy=Sample(height,x,y+delta,w,h)-Sample(height,x,y-delta,w,h);
                double norm=Math.Sqrt(dx*dx+dy*dy);
                double lit=Unit((.52*dx+.85*dy)/Math.Max(.02,norm));
                double edge=Unit(1.17*norm+.74*(1-height[k]));
                double arc=.405-.115*u+.205*Math.Sin((u+.14)*Math.PI);
                double glint=Band((u-.185)/.23)*Band((v-.12)/.125);
                double film=(1-Ramp((v-arc+.04)/.075))*(.072+.205*(1-v)+.16*glint);
                double sheen=film+.065*Band((v-arc+.034)/.027)+.135*Band((v-.94+.07*u)/.082);
                double spec=Unit(sheen+edge*(.165+.63*lit*lit)+.075*glint);
                double shade=1-.16*edge*(1-lit)-.085*Band((v-.68)/.24);
                double lum=(bgra[i]*.0722+bgra[i+1]*.7152+bgra[i+2]*.2126)/a;
                for(int c=0;c<3;c++){
                    double baseColor=Unit(lum+(bgra[i+c]/a-lum)*1.13);
                    double tint=c==0?1:c==1?.986:.957;
                    double value=baseColor*shade*(1-spec)+tint*spec;
                    bgra[i+c]=(byte)Math.Round(a*Unit(value));
                }
            }
        }
        // Composite a translucent frosted squircle tile with diagonal specular glass rim
        // and monochrome crystal glyph, matching clear liquid-glass desktop icons.
        public static byte[] GlassTile(byte[] glyph,int gw,int gh,int w,int h,bool light){
            var lum=new double[gw*gh];
            for(int y=0;y<gh;y++)for(int x=0;x<gw;x++){
                int k=y*gw+x,i=k*4;
                double a=glyph[i+3];
                if(a>0)lum[k]=(glyph[i]*.0722+glyph[i+1]*.7152+glyph[i+2]*.2126)/a;
            }
            var outBytes=new byte[w*h*4];
            double pad=Math.Max(2.0,Math.Min(w,h)*.055);
            double cx=w*.5, cy=h*.5, rx=Math.Max(2.0,w*.5-pad), ry=Math.Max(2.0,h*.5-pad);
            double rimW=Math.Max(.95,Math.Min(w,h)*.021);
            int ox=(w-gw)/2, oy=(h-gh)/2;
            double gradSpan=Math.Max(1.0,h-2*pad);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                double px=x+.5, py=y+.5;
                double dx=(px-cx)/rx, dy=(py-cy)/ry;
                double ax=Math.Abs(dx), ay=Math.Abs(dy);
                double g=(ax==0&&ay==0)?0:Math.Pow(Math.Pow(ax,4.2)+Math.Pow(ay,4.2),1.0/4.2);
                double dist;
                if(g>1e-6){
                    double gx=Math.Pow(ax,3.2)/(rx*Math.Pow(g,3.2));
                    double gy=Math.Pow(ay,3.2)/(ry*Math.Pow(g,3.2));
                    double grad=Math.Sqrt(gx*gx+gy*gy);
                    dist=grad>1e-6?(g-1.0)/grad:0;
                }else dist=-Math.Min(rx,ry);

                double pb=0,pg=0,pr=0,pa=0;
                if(dist>-.5){
                    double shadowFall=dist>0?Math.Exp(-dist*.75):1.0;
                    double sa=(light?.16:.28)*shadowFall*Unit((dist+.5)/1.2);
                    pb=sa*(10.0/255);pg=sa*(14.0/255);pr=sa*(24.0/255);pa=sa;
                }
                double fill=Unit(.5-dist);
                if(fill>0){
                    double v=Unit((py-pad)/gradSpan);
                    double baseA=light?(.38+.14*(1-v)):(.21+.06*(1-v));
                    double sheen=Math.Pow(1-v,1.8)*(light?.20:.12)+Math.Pow(1-Unit(Math.Abs(v-.92)/.15),2)*(light?.08:.05);
                    double fa,fb,fg,fr;
                    if(light){
                        fa=Unit(baseA+sheen*.5)*fill;
                        fb=1.0*fa;fg=.99*fa;fr=.97*fa;
                    }else{
                        fa=Unit(baseA+sheen*.85)*fill;
                        fb=Unit(.12*baseA+sheen)*fill;
                        fg=Unit(.14*baseA+sheen*.99)*fill;
                        fr=Unit(.18*baseA+sheen*.97)*fill;
                    }
                    double edgeDist=dist+.35;
                    double rimWeight=Math.Exp(-(edgeDist*edgeDist)/(rimW*rimW*.55));
                    double len=Math.Max(.25,Math.Sqrt(dx*dx+dy*dy));
                    double diag=(dx*-.72+dy*-.69)/len;
                    double rimA=Unit(rimWeight*(light?(.20+.56*diag*diag+(diag>0?.14*diag:0)):(.14+.62*diag*diag+(diag>0?.18*diag:0))))*fill;
                    fb=1.0*rimA+fb*(1-rimA);
                    fg=.992*rimA+fg*(1-rimA);
                    fr=.980*rimA+fr*(1-rimA);
                    fa=rimA+fa*(1-rimA);
                    pb=fb+pb*(1-fa);pg=fg+pg*(1-fa);pr=fr+pr*(1-fa);pa=fa+pa*(1-fa);
                }
                int gxIdx=x-ox, gyIdx=y-oy;
                if(gxIdx>=0&&gxIdx<gw&&gyIdx>=0&&gyIdx<gh){
                    int gk=gyIdx*gw+gxIdx, gi=gk*4;
                    double ga=glyph[gi+3]/255.0;
                    if(ga>0){
                        double l=lum[gk];
                        double lx=Sample(lum,gxIdx+1,gyIdx,gw,gh)-Sample(lum,gxIdx-1,gyIdx,gw,gh);
                        double ly=Sample(lum,gxIdx,gyIdx+1,gw,gh)-Sample(lum,gxIdx,gyIdx-1,gw,gh);
                        double inner=Unit(Math.Sqrt(lx*lx+ly*ly)*1.5);
                        double gA,gb,gg,gr;
                        if(light){
                            double tone=Unit(.36+.56*(1-.45*l)+.18*inner);
                            gA=ga*tone;
                            gb=(.26+.16*l)*gA;gg=(.18+.14*l)*gA;gr=(.12+.12*l)*gA;
                        }else{
                            double tone=Unit(.28+.70*Math.Pow(l,.90)+.18*inner);
                            gA=ga*tone;
                            double c=(.92+.08*tone)*gA;
                            gb=c;gg=c*.995;gr=c*.988;
                        }
                        pb=gb+pb*(1-gA);pg=gg+pg*(1-gA);pr=gr+pr*(1-gA);pa=gA+pa*(1-gA);
                    }
                }
                int o=(y*w+x)*4;
                byte oa=(byte)Math.Round(255.0*Unit(pa));
                outBytes[o]=(byte)Math.Min(oa,(int)Math.Round(255.0*Unit(pb)));
                outBytes[o+1]=(byte)Math.Min(oa,(int)Math.Round(255.0*Unit(pg)));
                outBytes[o+2]=(byte)Math.Min(oa,(int)Math.Round(255.0*Unit(pr)));
                outBytes[o+3]=oa;
            }
            return outBytes;
        }
    }
}
