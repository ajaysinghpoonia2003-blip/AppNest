using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace AppNest {
    internal static class Glass {
        public static readonly FontFamily Face=new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static double Dpi=1;
        static BitmapSource paper;
        public static bool HasWallpaper {get {return paper!=null;}}
        public static bool Light;
        public static int Blur;
        public static Brush Ink {get{return Light?B("#101C33"):Brushes.White;}}
        public static Brush Soft {get{return Light?B("#C42B3651"):B("#DDEAEEFF");}}
        public static Brush Hover {get{return Light?B("#23192E53"):B("#22FFFFFF");}}
        public static Brush Fill {get{return Light?B("#50FFFFFF"):B("#18FFFFFF");}}
        public static Color C(string value) {return (Color)ColorConverter.ConvertFromString(value);}
        public static SolidColorBrush B(string value){var b=new SolidColorBrush(C(value));b.Freeze();return b;}
        public static LinearGradientBrush Gradient(string a,string b,double angle) {
            var brush=new LinearGradientBrush(C(a),C(b),angle);brush.Freeze();return brush;
        }
        public static Rect Work(double x,double y,double scale) {
            var screen=Forms.Screen.FromPoint(new System.Drawing.Point((int)(x*scale),(int)(y*scale)));
            var r=screen.WorkingArea; return new Rect(r.X/scale,r.Y/scale,r.Width/scale,r.Height/scale);
        }
        public static double Snap(double value,double scale){return Math.Round(value*scale)/scale;}
        public static double Clamp(double x,double a,double b) {return Math.Max(a,Math.Min(x,b));}
        public static void LoadWallpaper() {
            // Read only the wallpaper, never the contents of any other window.
            paper=null;
            string cached=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\TranscodedWallpaper");
            string source=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","Wallpaper","") as string;
            foreach(string path in new[]{cached,source}) {
                try {
                    if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!File.Exists(path))continue;
                    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                        var image=new BitmapImage(); image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad;
                        image.DecodePixelWidth=520; image.StreamSource=stream; image.EndInit(); image.Freeze();
                        if(image.PixelHeight>1800 || image.PixelHeight<1) continue;
                        int w=image.PixelWidth,h=image.PixelHeight;
                        var tile=new Border{Background=new ImageBrush(image){Stretch=Stretch.Fill},
                            Effect=new BlurEffect{Radius=Blur==1?29:Blur==2?4:13,KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Quality}};
                        tile.Measure(new Size(w,h));tile.Arrange(new Rect(0,0,w,h)); tile.UpdateLayout();
                        var tex=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                        tex.Render(tile);tex.Freeze();paper=tex; return;
                    }
                } catch(Exception) { /* Solid colour desktops get the gradient below. */ }
            }
        }
        public static Brush Behind(double x,double y,double w,double h,double scale) {
            if(paper==null) return Gradient("#486891","#332B62",38);
            var r=Forms.Screen.FromPoint(new System.Drawing.Point((int)((x+w/2)*scale),(int)((y+h/2)*scale))).Bounds;
            double ratio=Math.Max((double)r.Width/paper.PixelWidth,(double)r.Height/paper.PixelHeight);
            double sw=paper.PixelWidth*ratio, sh=paper.PixelHeight*ratio;
            var brush=new ImageBrush(paper){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                Viewbox=new Rect((x*scale-r.X+(sw-r.Width)/2)/sw,(y*scale-r.Y+(sh-r.Height)/2)/sh,w*scale/sw,h*scale/sh),
                Stretch=Stretch.Fill};
            brush.Freeze();return brush;
        }
        internal static RadialGradientBrush Glow(string color,double x,double y,double radius) {
            Color a=C(color); var brush=new RadialGradientBrush(a,Color.FromArgb(0,a.R,a.G,a.B));
            brush.Center=brush.GradientOrigin=new Point(x,y);brush.RadiusX=radius;brush.RadiusY=radius;
            brush.Freeze();return brush;
        }
        static readonly CubicEase easeOut=FreezeEase(EasingMode.EaseOut);
        static readonly CubicEase easeIn=FreezeEase(EasingMode.EaseIn);
        static CubicEase FreezeEase(EasingMode mode){var e=new CubicEase{EasingMode=mode};e.Freeze();return e;}
        sealed class ShadowPane : FrameworkElement {
            readonly BitmapSource bmp;
            readonly double px,pt,pb;
            public ShadowPane(BitmapSource bitmap,double padX,double padTop,double padBottom) {
                bmp=bitmap;px=padX;pt=padTop;pb=padBottom;IsHitTestVisible=false;
                RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.LowQuality);
            }
            protected override void OnRender(DrawingContext dc) {
                double w=RenderSize.Width, h=RenderSize.Height;
                if(w<1||h<1)return;
                dc.DrawImage(bmp,new Rect(-px,-pt,w+2*px,h+pt+pb));
            }
        }
        // Bake a half-resolution analytical Gaussian shadow once so animations run without live blur shaders.
        static void AddSoftShadow(Grid root,double w,double h,double radius,bool small) {
            double padX=small?16:24, padTop=small?8:18, padBottom=small?20:24;
            double sigma=small?3.8:6.8, depth=small?3:6, opacity=small?.42:.44;
            double boxW=w+2*padX, boxH=h+padTop+padBottom;
            int pxW=Math.Max(1,(int)Math.Ceiling(boxW*.5)), pxH=Math.Max(1,(int)Math.Ceiling(boxH*.5));
            double cx=padX+w*.5, cy=padTop+depth+h*.5, hx=w*.5, hy=h*.5;
            double sx=boxW/pxW, sy=boxH/pxH, k=1.6/sigma;
            var pixels=new byte[pxW*pxH*4];
            for(int y=0;y<pxH;y++){
                double py=(y+.5)*sy;
                double qy=Math.Abs(py-cy)-(hy-radius);
                double fadeY=Math.Min(py/4.0,(boxH-py)/4.0);
                for(int x=0;x<pxW;x++){
                    double px=(x+.5)*sx;
                    double qx=Math.Abs(px-cx)-(hx-radius);
                    double dist=Math.Sqrt(Math.Max(qx,0)*Math.Max(qx,0)+Math.Max(qy,0)*Math.Max(qy,0))
                        +Math.Min(Math.Max(qx,qy),0)-radius;
                    double fade=Math.Min(1.0,Math.Min(fadeY,Math.Min(px/4.0,(boxW-px)/4.0)));
                    if(fade<=0)continue;
                    double falloff=dist>0?Math.Exp(-k*dist)/(1+Math.Exp(-k*dist)):1.0/(1+Math.Exp(k*dist));
                    byte a=(byte)Math.Round(255.0*opacity*fade*falloff);
                    if(a==0)continue;
                    int i=(y*pxW+x)*4;
                    pixels[i]=(byte)((a*28+127)/255);
                    pixels[i+1]=(byte)((a*9+127)/255);
                    pixels[i+2]=(byte)((a*5+127)/255);
                    pixels[i+3]=a;
                }
            }
            var bmp=BitmapSource.Create(pxW,pxH,96.0*pxW/boxW,96.0*pxH/boxH,PixelFormats.Pbgra32,null,pixels,pxW*4);
            bmp.Freeze();
            root.Children.Add(new ShadowPane(bmp,padX,padTop,padBottom));
        }
        public static Grid Surface(double x,double y,double w,double h,double radius,bool small,double scale,string theme) {
            var root=new Grid{Width=w,Height=h};
            AddSoftShadow(root,w,h,radius,small);
            var palette=Palette.For(theme);
            var tint=palette.Tint(Blur);
            var edge=new LinearGradientBrush{StartPoint=new Point(.23,0),EndPoint=new Point(.66,1)};
            edge.GradientStops.Add(new GradientStop(C("#AAFFFFFF"),0));edge.GradientStops.Add(new GradientStop(C("#4AFFFFFF"),.42));
            edge.GradientStops.Add(new GradientStop(C("#2BFFFFFF"),.73));edge.GradientStops.Add(new GradientStop(C("#73FFFFFF"),1));
            root.Children.Add(new GlassPane(radius,edge,!small,
                B("#172135"),Behind(x,y,w,h,scale),tint,
                palette.Shine(true),palette.Shine(false),
                Glow(palette.Light?"#78FFFFFF":"#3AFFFFFF",.35,-.58,.92),
                Gradient(small?"#2BFFFFFF":theme=="Black"?"#06FFFFFF":"#16FFFFFF","#00FFFFFF",105)));
            return root;
        }
        public static TextBlock Text(string name,double size,bool bold=false) {
            return new TextBlock{Text=name,FontFamily=Face,FontSize=size,Foreground=Ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        public static TextBlock Glyph(string code,double size) {
            var glyph=Text(code,size);glyph.FontFamily=Symbols;glyph.HorizontalAlignment=HorizontalAlignment.Center;
            glyph.TextAlignment=TextAlignment.Center;return glyph;
        }
        static ControlTemplate slim;
        public static void StyleScroll(ScrollViewer viewer) {
            if(slim==null)slim=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
              <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                  xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
                  <Grid Background='Transparent'>
                    <Border Background='{TemplateBinding Foreground}' Opacity='0.095' CornerRadius='4' Margin='2,0'/>
                  <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
                    <Track.DecreaseRepeatButton>
                      <RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False' Opacity='0'/>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                      <Thumb MinHeight='12' Background='{TemplateBinding Foreground}' Cursor='Hand'>
                        <Thumb.Template>
                          <ControlTemplate TargetType='Thumb'>
                              <Border Background='{TemplateBinding Background}' CornerRadius='4' Margin='2,0' Opacity='0.65'/>
                          </ControlTemplate>
                        </Thumb.Template>
                      </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                      <RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False' Opacity='0'/>
                    </Track.IncreaseRepeatButton>
                  </Track>
                </Grid>
              </ControlTemplate>");
            var ink=Soft;
            viewer.Loaded+=delegate{
                var bar=viewer.Template.FindName("PART_VerticalScrollBar",viewer) as ScrollBar;
                if(bar!=null){bar.Width=11;bar.Foreground=ink;bar.Template=slim;}
            };
        }
        static readonly System.Collections.Generic.Dictionary<double,ControlTemplate> templates=new System.Collections.Generic.Dictionary<double,ControlTemplate>();
        static ControlTemplate ButtonSkin(double radius) {
            var key=Light?-radius:radius;ControlTemplate existing;
            if(templates.TryGetValue(key,out existing))return existing;
            var frame=new FrameworkElementFactory(typeof(Border));frame.Name="Body";
            frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
            frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            var show=new FrameworkElementFactory(typeof(ContentPresenter));
            show.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            show.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
            show.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));frame.AppendChild(show);
            var skin=new ControlTemplate(typeof(Button)){VisualTree=frame};
            var over=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            over.Setters.Add(new Setter(Border.BackgroundProperty,Hover,"Body"));skin.Triggers.Add(over);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,Light?B("#244AAA"):B("#ADD8FF"),"Body"));skin.Triggers.Add(focus);
            var press=new Trigger{Property=ButtonBase.IsPressedProperty,Value=true};
            press.Setters.Add(new Setter(UIElement.OpacityProperty,.68,"Body"));skin.Triggers.Add(press);
            templates[key]=skin;return skin;
        }
        public static Button Button(UIElement content,string hint,Action click,bool filled=false,double radius=12) {
            var b=new Button{Template=ButtonSkin(radius),Content=content,Cursor=Cursors.Hand,Padding=new Thickness(0),FocusVisualStyle=null,
                Background=filled?Fill:Brushes.Transparent,BorderBrush=filled?B("#27FFFFFF"):Brushes.Transparent,ToolTip=hint};
            AutomationProperties.SetName(b,hint);
            b.Click+=delegate{click();};return b;
        }
        public static Button Circle(string glyph,string tip,Action click) {
            var b=Button(Glyph(glyph,15),tip,click,true,19);b.Width=36;b.Height=36;return b;
        }
        public static Button Pill(string caption,string icon,Action click) {
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            if(!String.IsNullOrEmpty(icon)){
                var i=Glyph(icon,13);i.Margin=new Thickness(0,0,7,0);row.Children.Add(i);
            }
            row.Children.Add(Text(caption,13,true));
            var b=Button(row,caption,click,true,19);b.Height=36;b.Padding=new Thickness(14,0,14,0);return b;
        }
        public static Grid Icon(Catalog catalog,Pin pin,double size,bool gloss=false,bool preview=false,bool clear=false,bool light=false) {
            var box=new Grid{Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center};
            var letter=Text(String.IsNullOrEmpty(pin.Name)?"?":System.Globalization.StringInfo.GetNextTextElement(pin.Name),size*.47,true);
            letter.Foreground=Brushes.White; letter.HorizontalAlignment=HorizontalAlignment.Center;
            box.Children.Add(new Border{Margin=new Thickness(size*.08),Child=letter,CornerRadius=new CornerRadius(size*.2),Background=Gradient("#6BC2FA","#585ACB",57)});
            catalog.Icon(pin,delegate(BitmapSource src){
                if(src==null)return;
                box.Children.Clear();box.Children.Add(new PixelIcon(src,gloss,clear,light));
            },preview);
            return box;
        }
        public static DoubleAnimation Ease(double from,double to,double ms,bool hold=false,bool decelerate=true) {
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=decelerate?easeOut:easeIn,
                FillBehavior=hold?FillBehavior.HoldEnd:FillBehavior.Stop
            };
        }
    }
    internal abstract class FloatingWindow : Window {
        public double DeviceScale {
            get {
                var source=PresentationSource.FromVisual(this);
                return source==null?Glass.Dpi:VisualTreeHelper.GetDpi(this).DpiScaleX;
            }
        }
        protected FloatingWindow() {
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=true;
            Background=Brushes.Transparent;ShowInTaskbar=false; WindowStartupLocation=WindowStartupLocation.Manual;
            FontFamily=Glass.Face; UseLayoutRounding=true;SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
            TextOptions.SetTextHintingMode(this,TextHintingMode.Fixed);
            SourceInitialized+=delegate{
                var source=(HwndSource)PresentationSource.FromVisual(this);
                var handle=source.Handle;
                var old=GetWindowLong(handle,-20);
                SetWindowLong(handle,-20,old|0x80);
            };
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int GetWindowLong(IntPtr handle,int field);
        [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int SetWindowLong(IntPtr handle,int field,int value);
    }
}
