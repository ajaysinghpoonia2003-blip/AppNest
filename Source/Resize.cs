using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Threading;

namespace AppNest {
    internal sealed partial class PanelWindow {
        internal enum Corner {TopLeft,TopRight,BottomLeft,BottomRight}
        sealed class Gesture {
            public Corner Corner;
            public Rect Original, Current, Area;
            public Point Start;
            public double Scale;
            public int InitialIcon,Icon;
            public bool Moved,HostSized,Pointer;
        }
        Gesture gesture;
        Point? homeOrigin;
        Point pendingResizePoint;
        bool hasPendingResize,resizeHooked;
        IntPtr shieldHwnd;
        int shieldSerial;
        Border feedback;
        TextBlock dimensions;
        UniformGrid appGrid;
        Button emptyArea;
        internal Rect DrawerBounds{get{return gesture!=null?gesture.Current:new Rect(Left+Outer,Top+Outer,CardWidth,card.Height);}}
        internal int LiveIconSize{get{return gesture==null?Folder.IconSize:gesture.Icon;}}
        internal bool Resizing{get{return gesture!=null;}}
        static bool IsLeft(Corner side){return side==Corner.TopLeft||side==Corner.BottomLeft;}
        static bool IsTop(Corner side){return side==Corner.TopLeft||side==Corner.TopRight;}

        void AddGrips(){
            var lines=Geometry.Parse("M 7,23 L 23,7 M 15,25 L 25,15");
            lines.Freeze();
            foreach(Corner c in Enum.GetValues(typeof(Corner))){
                Corner side=c;bool left=IsLeft(side),top=IsTop(side);
                var cue=new System.Windows.Shapes.Path{Data=lines,StrokeThickness=2.2,
                    Stroke=Glass.Light?Glass.B("#24558B"):Glass.B("#DCF1FF"),
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                    RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(left?-1:1,top?-1:1),
                    Opacity=0,IsHitTestVisible=false};
                var grip=new Border{Width=35,Height=35,Background=Glass.B("#01000000"),Child=cue,
                    HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right,
                    VerticalAlignment=top?VerticalAlignment.Top:VerticalAlignment.Bottom,
                    Cursor=left==top?Cursors.SizeNWSE:Cursors.SizeNESW};
                AutomationProperties.SetName(grip,"Resize drawer "+side);
                grip.MouseEnter+=delegate{cue.Opacity=1;};
                grip.MouseLeave+=delegate{cue.Opacity=0;};
                grip.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                    if(Resizing||mode!="home"||menuCard!=null||dismissing)return;
                    Point screen=PointToScreen(e.GetPosition(this));
                    BeginResize(side,screen);
                    if(!CaptureMouse())EndResize(true);
                    else if(gesture!=null)gesture.Pointer=true;
                    e.Handled=true;
                };
                card.Children.Add(grip);
            }
            dimensions=Glass.Text("",12.5,true);dimensions.Foreground=Brushes.White;
            feedback=new Border{Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,12),IsHitTestVisible=false,
                Background=Glass.B("#F0171D2C"),CornerRadius=new CornerRadius(15),Padding=new Thickness(14,6,14,7),
                BorderThickness=new Thickness(1),BorderBrush=Glass.B("#50FFFFFF"),Child=dimensions};
            card.Children.Add(feedback);
        }
        void HookResizeFrame(bool attach) {
            if(attach==resizeHooked)return;
            resizeHooked=attach;
            if(attach)CompositionTarget.Rendering+=OnResizeFrame;
            else CompositionTarget.Rendering-=OnResizeFrame;
        }
        void OnResizeFrame(object sender,EventArgs e) {
            if(!hasPendingResize||!Resizing)return;
            hasPendingResize=false;
            UpdateResize(pendingResizePoint);
        }
        void WireResize(){
            PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(!Resizing||!gesture.Pointer)return;
                if(e.LeftButton!=MouseButtonState.Pressed){EndResize(false);return;}
                pendingResizePoint=PointToScreen(e.GetPosition(this));
                hasPendingResize=true;
                e.Handled=true;
            };
            PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(!Resizing||!gesture.Pointer)return;
                hasPendingResize=false;
                UpdateResize(PointToScreen(e.GetPosition(this)));EndResize(false);e.Handled=true;
            };
            LostMouseCapture+=delegate{if(Resizing && gesture.Pointer && !IsMouseCaptured)EndResize(true);};
        }
        [StructLayout(LayoutKind.Sequential)] struct WinPoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct WinSize { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BlendFunc { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct BitmapInfoHeader {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowExW(int exStyle,string cls,string name,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr inst,IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr hdcDst,ref WinPoint pptDst,ref WinSize psize,IntPtr hdcSrc,ref WinPoint pptSrc,int crKey,ref BlendFunc pblend,int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc,ref BitmapInfoHeader bmi,int usage,out IntPtr bits,IntPtr section,int offset);

        static void PushLayeredBits(IntPtr hwnd,int x,int y,int w,int h,byte[] bgra) {
            if(hwnd==IntPtr.Zero||w<1||h<1)return;
            IntPtr sdc=GetDC(IntPtr.Zero), mdc=CreateCompatibleDC(sdc);
            var bmi=new BitmapInfoHeader{biSize=40,biWidth=w,biHeight=-h,biPlanes=1,biBitCount=32};
            IntPtr bits;
            IntPtr dib=CreateDIBSection(sdc,ref bmi,0,out bits,IntPtr.Zero,0);
            if(dib!=IntPtr.Zero){
                if(bgra!=null && bits!=IntPtr.Zero)Marshal.Copy(bgra,0,bits,bgra.Length);
                IntPtr old=SelectObject(mdc,dib);
                var ptDst=new WinPoint{X=x,Y=y};
                var sz=new WinSize{cx=w,cy=h};
                var ptSrc=new WinPoint{X=0,Y=0};
                var blend=new BlendFunc{BlendOp=0,SourceConstantAlpha=255,AlphaFormat=1};
                UpdateLayeredWindow(hwnd,sdc,ref ptDst,ref sz,mdc,ref ptSrc,0,ref blend,2);
                SelectObject(mdc,old);DeleteObject(dib);
            }
            DeleteDC(mdc);ReleaseDC(IntPtr.Zero,sdc);
        }
        internal void CloseShield() {
            shieldSerial++;
            if(shieldHwnd!=IntPtr.Zero){DestroyWindow(shieldHwnd);shieldHwnd=IntPtr.Zero;}
            if(root!=null)root.Opacity=1;
        }
        // Hold a synchronous Win32 layered snapshot over the drawer across window-bounds jumps
        // while keeping root invisible (Opacity=0) until layout completes at the new bounds.
        void ShieldCurrentCard() {
            if(closed||card==null||root==null)return;
            var src=PresentationSource.FromVisual(this) as HwndSource;
            if(src==null||src.Handle==IntPtr.Zero)return;
            CloseShield();
            double scale=DeviceScale;
            double boxW=card.Width+2*Outer, boxH=card.Height+2*Outer;
            int pxW=PixelIcon.Pixels(boxW,scale), pxH=PixelIcon.Pixels(boxH,scale);
            if(pxW<1||pxH<1)return;
            Point origin=PointToScreen(new Point(card.Margin.Left-Outer,card.Margin.Top-Outer));
            int winX=(int)Math.Round(origin.X), winY=(int)Math.Round(origin.Y);
            var vb=new VisualBrush(root){
                ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(card.Margin.Left-Outer,card.Margin.Top-Outer,boxW,boxH),
                Stretch=Stretch.None
            };
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen())dc.DrawRectangle(vb,null,new Rect(0,0,boxW,boxH));
            var rtb=new RenderTargetBitmap(pxW,pxH,96*scale,96*scale,PixelFormats.Pbgra32);
            rtb.Render(dv);
            var pixels=new byte[pxW*pxH*4];
            rtb.CopyPixels(pixels,pxW*4,0);
            shieldHwnd=CreateWindowExW(0x080800A8,"STATIC","",unchecked((int)0x80000000),
                winX,winY,pxW,pxH,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(shieldHwnd==IntPtr.Zero)return;
            ShowWindow(shieldHwnd,4);
            PushLayeredBits(shieldHwnd,winX,winY,pxW,pxH,pixels);
            root.Opacity=0;
            PushLayeredBits(src.Handle,winX,winY,1,1,new byte[4]);
        }
        void ReleaseShieldAfterRender() {
            int ticket=++shieldSerial;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                if(ticket!=shieldSerial||closed)return;
                if(root!=null)root.Opacity=1;
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    if(ticket==shieldSerial)CloseShield();
                }));
            }));
        }
        internal void BeginResize(Corner corner,Point point){
            if(mode!="home"||menuCard!=null||gesture!=null||closed)return;
            CloseShield();
            var bounds=DrawerBounds;var work=Tile.WorkArea;
            gesture=new Gesture{Corner=corner,Original=bounds,Current=bounds,Start=point,Area=work,Scale=DeviceScale,
                InitialIcon=Folder.IconSize,Icon=Folder.IconSize};
            Cursor=IsLeft(corner)==IsTop(corner)?Cursors.SizeNWSE:Cursors.SizeNESW;
            ForceCursor=true; PixelIcon.LiveResize=true;
            pendingOpenAnim=false;hasPendingResize=false;
            card.BeginAnimation(UIElement.OpacityProperty,null);
            card.Opacity=1;card.CacheMode=null;
            card.RenderTransform=Transform.Identity;
            HookResizeFrame(true);
        }
        internal void UpdateResize(Point point) {
            var g=gesture;if(g==null||closed)return;
            Vector delta=(point-g.Start)/g.Scale;
            if(!g.Moved && delta.Length<2)return;
            bool left=IsLeft(g.Corner), top=IsTop(g.Corner);
            var start=g.Original;
            double maxWidth=left?start.Right-g.Area.Left-Outer:g.Area.Right-Outer-start.Left;
            double maxHeight=top?start.Bottom-g.Area.Top-Outer:g.Area.Bottom-Outer-start.Top;
            int width=(int)Math.Round(Glass.Clamp(start.Width+delta.X*(left?-1:1),320,Math.Min(980,maxWidth)));
            int height=(int)Math.Round(Glass.Clamp(start.Height+delta.Y*(top?-1:1),180,Math.Min(1200,maxHeight)));
            if(width==g.Current.Width&&height==g.Current.Height)return;
            g.Moved=true;
            bool firstMove=!g.HostSized;
            if(firstMove){
                g.HostSized=true;
                ShieldCurrentCard();
                double reachW=Math.Max(start.Width,Math.Min(980,maxWidth));
                double reachH=Math.Max(start.Height,Math.Min(1200,maxHeight));
                double hostX=left?start.Right-reachW:start.Left;
                double hostY=top?start.Bottom-reachH:start.Top;
                SetWindowBounds(new Rect(hostX-Outer,hostY-Outer,reachW+2*Outer,reachH+2*Outer));
            }
            double factor=Math.Sqrt(width/start.Width*(height/start.Height));
            g.Icon=(int)Glass.Clamp(2*Math.Round(g.InitialIcon*factor/2),32,96);
            g.Current=new Rect(left?start.Right-width:start.Left,top?start.Bottom-height:start.Top,width,height);
            CardWidth=width;
            homeRect=g.Current;
            card.Width=width;card.Height=height;
            PlaceInRoot(card,g.Current);
            if(emptyArea!=null)emptyArea.Height=height-102;
            if(appGrid!=null) {
                int columns=Sizes.Columns(width,g.Icon);
                int rows=(Folder.Pins.Count+columns-1)/columns;
                int rowHeight=g.Icon+44;
                if(appGrid.Columns!=columns)appGrid.Columns=columns;
                if(appGrid.Rows!=rows)appGrid.Rows=rows;
                if(appGrid.Height!=rows*rowHeight)appGrid.Height=rows*rowHeight;
                scroll.Height=height-96;
                var barVis=appGrid.Height>scroll.Height?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
                if(scroll.VerticalScrollBarVisibility!=barVis)scroll.VerticalScrollBarVisibility=barVis;
                foreach(Button button in appGrid.Children) {
                    var content=(StackPanel)button.Content;
                    var art=(Grid)content.Children[0];
                    if(art.Width!=g.Icon) {
                        art.Width=art.Height=g.Icon;
                        button.Height=rowHeight;
                    }
                }
            }
            dimensions.Text=width+" × "+height+"   ·   Icons "+g.Icon+" px";
            feedback.Visibility=Visibility.Visible;
            if(firstMove)ReleaseShieldAfterRender();
        }
        internal void EndResize(bool cancel) {
            var g=gesture;if(g==null)return;
            HookResizeFrame(false);hasPendingResize=false;
            gesture=null;PixelIcon.LiveResize=false;ForceCursor=false;Cursor=null;
            if(IsMouseCaptured)ReleaseMouseCapture();
            if(!g.Moved||closed)return;
            double oldOffset=scroll==null?0:scroll.VerticalOffset;
            var bounds=cancel?g.Original:g.Current;homeOrigin=bounds.TopLeft;
            if(!cancel){
                Folder.DrawerWidth=(int)Math.Round(bounds.Width);
                Folder.DrawerHeight=(int)Math.Round(bounds.Height);
                Folder.VisibleRows=0;Folder.IconSize=g.Icon;
                host.Save();
                if(root!=null && root.Opacity>0){
                    if(feedback!=null){feedback.Visibility=Visibility.Collapsed;card.UpdateLayout();}
                    ShieldCurrentCard();
                }
            } else CloseShield();
            // Rebuild once after the drag. The final image always comes from
            // the full source, with a single high quality downsample.
            Home(oldOffset);
            if(!cancel)ReleaseShieldAfterRender();
        }
    }
}
