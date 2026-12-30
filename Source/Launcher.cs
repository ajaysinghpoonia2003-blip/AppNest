using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AppNest {
    internal sealed class Tile : FloatingWindow {
        public readonly Folder Model;
        readonly Host host;
        Point? down;
        bool drag,hadPanel;
        public Tile(Host app,Folder folder) {
            Model=folder;host=app;
            Left=folder.X;Top=folder.Y;ShowActivated=false;Topmost=app.State.OnTop;FitTile();
            Constrain();Draw();Cursor=Cursors.Hand; AllowDrop=true;
            DpiChanged+=delegate{
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                    if(!IsVisible||drag)return;
                    Constrain();Draw();
                }));
            };
            ToolTipService.SetInitialShowDelay(this,700);
            MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(host.Panel!=null) {
                    hadPanel=host.Panel.Tile==this && !host.Panel.IsClosing;
                    host.Panel.Dismiss();
                }
                down=e.GetPosition(this);drag=false;CaptureMouse();e.Handled=true;
            };
            MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!down.HasValue||e.LeftButton!=MouseButtonState.Pressed)return;
                var delta=e.GetPosition(this)-down.Value;
                if(!drag && delta.Length<5)return;
                drag=true; Cursor=Cursors.SizeAll;
                Left+=delta.X;Top+=delta.Y;
            };
            MouseLeftButtonUp+=delegate{
                if(!down.HasValue)return;
                down=null;ReleaseMouseCapture();Cursor=Cursors.Hand;
                if(drag){ Constrain();Draw();host.Save(); }
                else if(!hadPanel)host.Open(this);
                hadPanel=false;
            };
            LostMouseCapture+=delegate{
                if(drag){Constrain();Draw();host.Save();}
                down=null;drag=false;hadPanel=false;Cursor=Cursors.Hand;
            };
            MouseRightButtonUp+=delegate{host.Open(this);host.Panel.Options();};
            DragOver+=PanelWindow.FileOver;
            Drop+=delegate(object sender,DragEventArgs e){
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                string[] paths=(string[])e.Data.GetData(DataFormats.FileDrop);
                host.Open(this);host.Panel.AddPaths(paths);e.Effects=DragDropEffects.Link;e.Handled=true;
            };
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Space||e.Key==Key.Enter)host.Open(this);};
        }
        public Rect WorkArea {get{return Glass.Work(Left+Width/2,Top+Height/2,DeviceScale);}}
        internal void FitTile(){Width=Math.Max(120,Model.TileSize+36);Height=Model.TileSize+44;}
        public void Constrain(){
            var r=WorkArea;
            Left=Model.X=Glass.Snap(Glass.Clamp(Left,r.Left,r.Right-Width),DeviceScale);
            Top=Model.Y=Glass.Snap(Glass.Clamp(Top,r.Top,r.Bottom-Height),DeviceScale);
        }
        public void Draw() {
            Title="AppNest • "+Model.Name;
            ToolTip=Model.Name+"  •  Click to open, drag to move, right-click for options";
            var root=new Grid{Background=Brushes.Transparent};
            double size=Model.TileSize;
            var card=Glass.Surface(Left+(Width-size)/2,Top+8,size,size,.285*size,true,DeviceScale,Model.Theme);
            card.VerticalAlignment=VerticalAlignment.Top;card.Margin=new Thickness(0,8,0,0);
            var grid=new UniformGrid{Columns=2,Rows=2,Margin=new Thickness(size*.09)};
            if(Model.Pins.Count==0){var plus=Glass.Glyph("\uE710",size*.32);plus.Foreground=Model.Theme=="White"?Glass.B("#243455"):Brushes.White;card.Children.Add(plus);}
            else {
                foreach(var p in Model.Pins.Take(4)) grid.Children.Add(Glass.Icon(host.Apps,p,size/3,Model.GlassIcons,false,Model.GlassIcons,Model.Theme=="White"));
                while(grid.Children.Count<4)grid.Children.Add(new Border{CornerRadius=new CornerRadius(size*.08),Margin=new Thickness(size*.065),Background=Model.Theme=="White"?Glass.B("#480D3963"):Glass.B("#21FFFFFF")});
                card.Children.Add(grid);
            }
            root.Children.Add(card);
            var text=Glass.Text(Model.Name,13,true);text.Foreground=Brushes.White;text.MaxWidth=Width-16;
            text.TextAlignment=TextAlignment.Center;
            var tag=new Border{Background=Glass.B("#6C0A1020"),CornerRadius=new CornerRadius(9),
                Padding=new Thickness(7,2,7,3),Margin=new Thickness(0,size+12,0,0),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Child=text};
            root.Children.Add(tag);
            Content=root;
        }
    }
    internal sealed partial class PanelWindow : FloatingWindow {
        const string MoveFormat="AppNest.Pin.Order.1";
        double CardWidth;
        const double Outer=24;
        public readonly Tile Tile;
        readonly Host host;
        Folder Folder {get{return Tile.Model;}}
        Grid root,card;
        StackPanel body;
        List<Pin> installed;
        bool loading,dialog,closed,dismissing,rendered,pendingOpenAnim;
        string mode="home";
        Pin moving;
        Point start;
        Rect homeRect;
        ScrollViewer scroll;
        internal bool IsClosing {get{return closed||dismissing;}}
        void LeavePicker(){
            if(PickerList!=null){PickerList.Dispose();PickerList=null;}
        }
        public PanelWindow(Host app,Tile tile) {
            host=app; Tile=tile;Title="AppNest • "+Folder.Name;
            Topmost=true;AllowDrop=true;
            root=new Grid();Content=root;
            WireResize();
            ContentRendered+=delegate{
                rendered=true;
                if(pendingOpenAnim && !closed && !dismissing)StartAnimateIn();
            };
            Closed+=delegate{
                closed=true;pendingOpenAnim=false;EndResize(true);CloseShield();DetachMenu();LeavePicker();
                Tile.BeginAnimation(UIElement.OpacityProperty,null);Tile.Opacity=1;
                installed=null;Content=null;root=null;card=null;body=null;scroll=null;
                feedback=null;dimensions=null;appGrid=null;emptyArea=null;
                if(host.Panel==this)host.Panel=null;
                host.Apps.Trim();
            };
            Deactivated+=delegate{
                if(dialog||closed||dismissing||moving!=null)return;
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    if(!IsActive && !dialog && !closed && moving==null && !dismissing)Dismiss();
                }));
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(Resizing){if(e.Key==Key.Escape)EndResize(true);e.Handled=true;return;}
                if(menuCard!=null && !menuClosing){
                    if(e.Key==Key.Escape){HandleMenuEscape();e.Handled=true;return;}
                    if((Keyboard.Modifiers&ModifierKeys.Control)!=0){
                        if(e.Key==Key.N){OpenMenu("name_new");e.Handled=true;return;}
                        if(e.Key==Key.O){CloseMenu();Browse();e.Handled=true;return;}
                        if(e.Key==Key.F){DetachMenu();Picker();e.Handled=true;return;}
                    }
                    return;
                }
                if(e.Key==Key.Escape){
                    if(PickerList!=null && PickerList.Search.Text.Length>0)PickerList.Search.Clear();
                    else if(mode=="home")Dismiss();else Home();
                    e.Handled=true;
                }
                else if(e.Key==Key.F2 && mode=="home"){OpenMenu("name_rename");e.Handled=true;}
                else if((Keyboard.Modifiers&ModifierKeys.Control)!=0) {
                    if(e.Key==Key.N){if(mode=="home")OpenMenu("name_new");else NameScreen(null,true);e.Handled=true;}
                    else if(e.Key==Key.O){Browse();e.Handled=true;}
                    else if(e.Key==Key.F){Picker();e.Handled=true;}
                }
            };
            PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                if(Resizing||mode!="home"||menuCard!=null||Keyboard.Modifiers!=ModifierKeys.Control)return;
                Folder.IconSize=Sizes.Step(Sizes.Icons,Folder.IconSize,e.Delta>0?1:-1);
                Changed();Home();e.Handled=true;
            };
            DragOver+=FileOver;
            Drop+=delegate(object sender,DragEventArgs e){
                if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
                AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));
                e.Effects=DragDropEffects.Link;e.Handled=true;
            };
            Home();
        }
        public static void FileOver(object sender,DragEventArgs e) {
            if(e.Handled)return;
            if(e.Data.GetDataPresent(MoveFormat)){e.Effects=DragDropEffects.None;e.Handled=true;return;}
            e.Effects=DragDropEffects.None;
            if(e.Data.GetDataPresent(DataFormats.FileDrop)) {
                var paths=(string[])e.Data.GetData(DataFormats.FileDrop);
                if(paths!=null && paths.Any(p=>Shell.FilePin(p)))e.Effects=(e.AllowedEffects&DragDropEffects.Link)!=0?DragDropEffects.Link:DragDropEffects.Copy;
            }
            e.Handled=true;
        }
        internal void SetWindowBounds(Rect bounds) {
            double s=Tile.DeviceScale;
            Left=Glass.Snap(bounds.Left,s);Top=Glass.Snap(bounds.Top,s);
            Width=bounds.Width;Height=bounds.Height;
        }
        internal void PlaceInRoot(FrameworkElement element,Rect screenRect) {
            double s=Tile.DeviceScale;
            element.HorizontalAlignment=HorizontalAlignment.Left;
            element.VerticalAlignment=VerticalAlignment.Top;
            element.Margin=new Thickness(Glass.Snap(screenRect.Left-Left,s),Glass.Snap(screenRect.Top-Top,s),0,0);
        }
        void AnimateSwap(FrameworkElement target) {
            if(!rendered || !SystemParameters.ClientAreaAnimation || target==null)return;
            var shift=new TranslateTransform(0,6);
            target.RenderTransform=shift;
            var slide=Glass.Ease(6,0,120);
            slide.Completed+=delegate{if(target.RenderTransform==shift)target.RenderTransform=Transform.Identity;};
            shift.BeginAnimation(TranslateTransform.YProperty,slide);
            target.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(.35,1,120));
        }
        Rect ComputeCardRect(double width,double h,string screen) {
            var area=Tile.WorkArea;
            double tileCX=Tile.Left+Tile.Width*.5;
            double tileCY=Tile.Top+8+Folder.TileSize*.5;
            double x=tileCX-width*.5;
            double y=tileCY-h*.5;
            if(screen=="home" && homeOrigin.HasValue){x=homeOrigin.Value.X;y=homeOrigin.Value.Y;}
            x=Glass.Snap(Glass.Clamp(x,area.Left+Outer,area.Right-Outer-width),Tile.DeviceScale);
            y=Glass.Snap(Glass.Clamp(y,area.Top+Outer,area.Bottom-Outer-h),Tile.DeviceScale);
            return new Rect(x,y,width,h);
        }
        void PutCard(double h,string screen) {
            DetachMenu();
            LeavePicker();mode=screen;scroll=null;appGrid=null;emptyArea=null;feedback=null;dimensions=null;
            var area=Tile.WorkArea;
            double room=area.Height-Outer*2;
            Glass.Light=Folder.Theme=="White";
            CardWidth=Math.Min(screen=="home"?Folder.DrawerWidth:screen=="picker"?468:436,area.Width-2*Outer);
            bool clip=h>room && screen!="home";
            h=Math.Min(room,h);
            var rect=ComputeCardRect(CardWidth,h,screen);
            if(screen=="home")homeRect=rect;
            SetWindowBounds(new Rect(rect.Left-Outer,rect.Top-Outer,CardWidth+Outer*2,h+Outer*2));
            card=Glass.Surface(rect.Left,rect.Top,CardWidth,h,28,false,Tile.DeviceScale,Folder.Theme);
            body=new StackPanel{Margin=new Thickness(20,20,20,16)};
            if(clip){
                var viewer=new ScrollViewer{Margin=new Thickness(3,14,3,14),Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                Glass.StyleScroll(viewer);card.Children.Add(viewer);
            }
            else card.Children.Add(body);
            PlaceInRoot(card,rect);
            if(!rendered && pendingOpenAnim)card.Opacity=0;
            root.Children.Clear();root.Children.Add(card);
            if(rendered && screen!="home")AnimateSwap(body);
        }
        public void AnimateIn(){
            if(closed||dismissing)return;
            if(!SystemParameters.ClientAreaAnimation || card==null){
                if(card!=null)card.Opacity=1;
                return;
            }
            if(!rendered){
                pendingOpenAnim=true;
                card.Opacity=0;
                return;
            }
            StartAnimateIn();
        }
        void StartAnimateIn() {
            pendingOpenAnim=false;
            if(closed||dismissing||card==null)return;
            var target=card;
            target.Opacity=1;
            target.CacheMode=new BitmapCache(Math.Min(2.0,DeviceScale));
            double cardCX=Left+target.Margin.Left+target.Width*.5;
            double cardCY=Top+target.Margin.Top+target.Height*.5;
            double tileCX=Tile.Left+Tile.Width*.5;
            double tileCY=Tile.Top+8+Folder.TileSize*.5;
            double dx=tileCX-cardCX, dy=tileCY-cardCY;
            double sx0=Glass.Clamp(Folder.TileSize/Math.Max(1,target.Width),.15,.65);
            double sy0=Glass.Clamp(Folder.TileSize/Math.Max(1,target.Height),.15,.65);
            var group=new TransformGroup();
            var scale=new ScaleTransform(1,1);
            var shift=new TranslateTransform(0,0);
            group.Children.Add(scale);group.Children.Add(shift);
            target.RenderTransformOrigin=new Point(.5,.5);
            target.RenderTransform=group;
            var scaleAnim=Glass.Ease(sx0,1,210);
            scaleAnim.Completed+=delegate{
                target.CacheMode=null;
                if(target.RenderTransform==group)target.RenderTransform=Transform.Identity;
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,scaleAnim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,Glass.Ease(sy0,1,210));
            shift.BeginAnimation(TranslateTransform.XProperty,Glass.Ease(dx,0,210));
            shift.BeginAnimation(TranslateTransform.YProperty,Glass.Ease(dy,0,210));
            target.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(.2,1,130));
            Tile.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(Tile.Opacity,0,100,true));
        }
        public void Dismiss() {
            if(closed||dismissing)return;
            dismissing=true;pendingOpenAnim=false;
            if(!SystemParameters.ClientAreaAnimation||root==null||card==null){
                Tile.BeginAnimation(UIElement.OpacityProperty,null);Tile.Opacity=1;
                Close();return;
            }
            card.IsHitTestVisible=false;
            if(menuCard!=null)menuCard.IsHitTestVisible=false;
            if(menuScrim!=null)menuScrim.IsHitTestVisible=false;
            root.CacheMode=new BitmapCache(Math.Min(2.0,DeviceScale));
            double rootCX=Left+ActualWidth*.5;
            double rootCY=Top+ActualHeight*.5;
            double tileCX=Tile.Left+Tile.Width*.5;
            double tileCY=Tile.Top+8+Folder.TileSize*.5;
            double dx=tileCX-rootCX, dy=tileCY-rootCY;
            double sx1=Glass.Clamp(Folder.TileSize/Math.Max(1,card.Width),.15,.65);
            double sy1=Glass.Clamp(Folder.TileSize/Math.Max(1,card.Height),.15,.65);
            var group=new TransformGroup();
            var scale=new ScaleTransform(1,1);
            var shift=new TranslateTransform(0,0);
            group.Children.Add(scale);group.Children.Add(shift);
            root.RenderTransformOrigin=new Point(.5,.5);
            root.RenderTransform=group;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,Glass.Ease(1,sx1,195,true));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,Glass.Ease(1,sy1,195,true));
            shift.BeginAnimation(TranslateTransform.XProperty,Glass.Ease(0,dx,195,true));
            shift.BeginAnimation(TranslateTransform.YProperty,Glass.Ease(0,dy,195,true));
            var fadeOut=Glass.Ease(1,0,145,true);
            fadeOut.BeginTime=TimeSpan.FromMilliseconds(45);
            fadeOut.Completed+=delegate{if(!closed)Close();};
            root.BeginAnimation(UIElement.OpacityProperty,fadeOut);
            var tileBack=Glass.Ease(Tile.Opacity,1,125,true);
            tileBack.BeginTime=TimeSpan.FromMilliseconds(65);
            Tile.BeginAnimation(UIElement.OpacityProperty,tileBack);
        }
        void Header(string caption,params Button[] actions) {
            var bar=new DockPanel{Height=40,Margin=new Thickness(4,0,2,14)};
            foreach(var b in actions.Reverse()){
                b.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(b,Dock.Right);bar.Children.Add(b);
            }
            var title=Glass.Text(caption,22,true);title.ToolTip=caption;
            if(mode=="home") {
                var pair=new DockPanel{HorizontalAlignment=HorizontalAlignment.Left};
                var arrow=Glass.Glyph("\uE70D",12);arrow.Margin=new Thickness(9,3,4,0);
                DockPanel.SetDock(arrow,Dock.Right);pair.Children.Add(arrow);pair.Children.Add(title);
                var choose=Glass.Button(pair,"Switch collection",delegate{Collections(null);});
                choose.HorizontalAlignment=HorizontalAlignment.Left;choose.Height=38;bar.Children.Add(choose);
            }else bar.Children.Add(title);
            body.Children.Add(bar);
        }
        Button Back(){return Glass.Circle("\uE711","Back to collection",delegate{Home();});}
        Button Row(string icon,string name,Action command,bool danger=false,string state=null) {
            var line=new DockPanel();
            if(state!=null){var value=Glass.Text(state,13);value.Foreground=Glass.Soft; DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);}
            var glyph=Glass.Glyph(icon,16);glyph.Width=25;glyph.Margin=new Thickness(0,0,13,0);line.Children.Add(glyph);
            var label=Glass.Text(name,14);line.Children.Add(label);
            if(danger)label.Foreground=glyph.Foreground=Glass.Light?Glass.B("#AC1C32"):Glass.B("#FFBDC8");
            var button=Glass.Button(line,name,command,false,11);button.Height=45;button.Padding=new Thickness(12,0,12,0);
            body.Children.Add(button);return button;
        }
        void Separator(){
            body.Children.Add(new Border{Height=1,Margin=new Thickness(12,6,12,6),Background=Glass.Light?Glass.B("#24122033"):Glass.B("#33FFFFFF")});
        }
        void Explain(string message) {
            var tb=Glass.Text(message,14);tb.TextWrapping=TextWrapping.Wrap;tb.Foreground=Glass.Soft;tb.Margin=new Thickness(5,3,5,13);body.Children.Add(tb);
        }
        void Changed(){
            host.Save();Tile.Draw();Title="AppNest • "+Folder.Name;
        }
        void ComputeHomeLayout(out double width,out double view,out int columns,out int rows,out int itemHeight) {
            var area=Tile.WorkArea;
            width=Math.Min(Folder.DrawerWidth,area.Width-2*Outer);
            columns=Sizes.Columns((int)width,Folder.IconSize);
            rows=(Folder.Pins.Count+columns-1)/columns;
            itemHeight=Folder.IconSize+44;
            view=Folder.VisibleRows>0?Folder.VisibleRows*itemHeight:rows==0?160:Math.Min(4,rows)*itemHeight;
            if(Folder.DrawerHeight>0)view=Folder.DrawerHeight-96;
            view=Math.Max(84,Math.Min(view,area.Height-144));
        }
        void PopulateHome(double width,double view,int columns,int rows,int itemHeight,double offset) {
            AddGrips();
            Header(Folder.Name,Glass.Pill("Add","\uE710",Picker),Glass.Circle("\uE712","Collection options",Options));
            if(rows==0) {
                var empty=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var icon=Glass.Glyph("\uE8B7",view<105?22:34);icon.Margin=new Thickness(0,0,0,10);empty.Children.Add(icon);
                var hint=Glass.Text("Drop apps or files here",15,true);hint.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(hint);
                var btn=Glass.Button(empty,"Add apps or files",Picker,true,18);emptyArea=btn;btn.Height=view-6;btn.Margin=new Thickness(2,0,2,0);body.Children.Add(btn);return;
            }
            var cells=new UniformGrid{Columns=columns,Rows=rows,Height=rows*itemHeight,VerticalAlignment=VerticalAlignment.Top};
            appGrid=cells;
            scroll=new ScrollViewer{Height=view,Content=cells,VerticalScrollBarVisibility=rows*itemHeight>view?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
            foreach(var p in Folder.Pins)cells.Children.Add(AppButton(p));
            Glass.StyleScroll(scroll);
            body.Children.Add(scroll);scroll.ScrollToVerticalOffset(offset);
        }
        public void Home(double offset=0) {
            double width,view;int columns,rows,itemHeight;
            ComputeHomeLayout(out width,out view,out columns,out rows,out itemHeight);
            PutCard(96+view,"home");
            PopulateHome(width,view,columns,rows,itemHeight,offset);
        }
        internal void RefreshHomeBehindMenu(double? requestedOffset=null) {
            if(menuCard==null){Home(requestedOffset??(scroll==null?0:scroll.VerticalOffset));return;}
            double offset=requestedOffset??(scroll==null?0:scroll.VerticalOffset);
            double width,view;int columns,rows,itemHeight;
            ComputeHomeLayout(out width,out view,out columns,out rows,out itemHeight);
            Glass.Light=Folder.Theme=="White";
            CardWidth=width;
            double h=96+view;
            homeRect=ComputeCardRect(width,h,"home");
            var oldCard=card;
            scroll=null;appGrid=null;emptyArea=null;feedback=null;dimensions=null;
            card=Glass.Surface(homeRect.Left,homeRect.Top,CardWidth,h,28,false,Tile.DeviceScale,Folder.Theme);
            body=new StackPanel{Margin=new Thickness(20,20,20,16)};
            card.Children.Add(body);
            PopulateHome(width,view,columns,rows,itemHeight,offset);
            card.Opacity=.50;card.IsHitTestVisible=false;
            if(oldCard!=null)root.Children.Remove(oldCard);
            root.Children.Insert(0,card);
            PositionWithMenu();
        }
        Button AppButton(Pin pin) {
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var img=Glass.Icon(host.Apps,pin,Folder.IconSize,Folder.GlassIcons,false,Folder.GlassIcons,Glass.Light);
            var label=Glass.Text(pin.Name,13);label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(2,6,2,0);
            stack.Children.Add(img);stack.Children.Add(label);
            var b=Glass.Button(stack,pin.Name,delegate{Run(pin);},false,16);b.Height=Folder.IconSize+44;
            if(Shell.IsDocument(pin))b.ToolTip=pin.Name+Environment.NewLine+pin.Target;
            b.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){start=e.GetPosition(this);};
            b.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(!b.IsPressed||e.LeftButton!=MouseButtonState.Pressed||moving!=null||(e.GetPosition(this)-start).Length<7)return;
                moving=pin; b.ReleaseMouseCapture();
                try {DragDrop.DoDragDrop(b,new DataObject(MoveFormat,pin.Name),DragDropEffects.Move);}
                finally {moving=null;}
            };
            b.DragOver+=delegate(object sender,DragEventArgs e){
                if(moving==null||!e.Data.GetDataPresent(MoveFormat))return;
                b.Background=Glass.Hover;e.Effects=DragDropEffects.Move;e.Handled=true;
            };
            b.DragLeave+=delegate{b.Background=Brushes.Transparent;};
            b.Drop+=delegate(object sender,DragEventArgs e) {
                if(moving==null||!e.Data.GetDataPresent(MoveFormat))return;
                e.Handled=true; e.Effects=DragDropEffects.Move;
                Folder.Move(Folder.Pins.IndexOf(moving),Folder.Pins.IndexOf(pin));
                Changed();Home(scroll.VerticalOffset);
            };
            b.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;Edit(pin);};
            b.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Apps||e.Key==Key.Delete||(e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift)){Edit(pin);e.Handled=true;}
            };
            return b;
        }
        public void Run(Pin pin) {
            dialog=true;
            try {Shell.Launch(pin);Dismiss();}
            catch(Exception e) {
                PutCard(282,"error");Header("Couldn't open item",Back());
                var native=e as System.ComponentModel.Win32Exception;
                if(Shell.IsDocument(pin))
                    Explain("Check that the file or folder still exists and the file has a default app.");
                else if(e is UnauthorizedAccessException || (native!=null&&native.NativeErrorCode==5))
                    Explain("Windows denied access to this app. Check that you can open it from Start.");
                else Explain("Check that the app is still installed and its shortcut points to the right location.");
                Row("\uE710","Choose another item",Picker);Row("\uE74D","Remove from collection",delegate{Remove(pin);},true);
                Activate();
            } finally {dialog=false;}
        }
        void Remove(Pin p) {Folder.Pins.Remove(p);Changed();Home();}
        internal void Edit(Pin p) {
            PutCard(290,"edit");Header(p.Name,Back());
            Row("\uE8A7","Open",delegate{Run(p);});
            Row("\uE70F","Rename shortcut",delegate{NameScreen(p,false);});
            Row("\uE8DE","Move to collection",delegate{Collections(p);});
            Separator();Row("\uE74D","Remove from collection",delegate{Remove(p);},true);
        }
        TextBox Input(string value,int max,string desc,StackPanel target=null) {
            var hostStack=target??body;
            var text=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Glass.Ink,CaretBrush=Glass.Ink,
                FontSize=15,Text=value,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=max,Padding=new Thickness(0),
                VerticalAlignment=VerticalAlignment.Stretch};
            AutomationProperties.SetName(text,desc);
            var surface=new Border{CornerRadius=new CornerRadius(13),BorderThickness=new Thickness(1),BorderBrush=Glass.B("#52FFFFFF"),
                Height=42,Background=Glass.Light?Glass.B("#77FFFFFF"):Glass.B("#37131C32"),Padding=new Thickness(12,1,12,1),Child=text};
            hostStack.Children.Add(surface);
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{if(text.IsVisible){text.Focus();text.SelectAll();}}));return text;
        }
        void PopulateNameForm(StackPanel target,Pin pin,bool create,Pin moveOnCreate) {
            var input=Input(create?"New collection":(pin==null?Folder.Name:pin.Name),36,"Name",target);
            if(create){
                var presets=new UniformGrid{Columns=3,Rows=1,Margin=new Thickness(0,12,0,2)};
                foreach(string name in new[]{"Productivity","Gaming","Editing"}){
                    var opt=Glass.Pill(name,null,delegate{input.Text=name;input.Focus();input.SelectAll();});
                    opt.Margin=new Thickness(3,0,3,0);opt.Padding=new Thickness(4,0,4,0);presets.Children.Add(opt);
                }
                target.Children.Add(presets);
            }
            Action commit=delegate{
                string value=input.Text.Trim(); if(value.Length==0){input.Focus();return;}
                if(create){
                    if(moveOnCreate!=null){Folder.Pins.Remove(moveOnCreate);Tile.Draw();}
                    host.New(value,moveOnCreate);return;
                }
                if(pin==null)Folder.Name=value;else pin.Name=value;
                Changed();
                if(menuCard!=null){RefreshHomeBehindMenu();CloseMenu();}
                else Home();
            };
            input.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;commit();}};
            var ok=Glass.Pill(create?"Create collection":"Save","\uE73E",commit);ok.Margin=new Thickness(0,14,0,0);
            ok.HorizontalAlignment=HorizontalAlignment.Right;target.Children.Add(ok);
        }
        public void NameScreen(Pin pin,bool create,Pin moveOnCreate=null) {
            PutCard(create?270:208,"name");Header(create?"New collection":(pin!=null?"Rename shortcut":"Rename collection"),Back());
            PopulateNameForm(body,pin,create,moveOnCreate);
        }

        public void AddPaths(string[] paths) {
            int before=Folder.Pins.Count;
            foreach(var p in paths??new string[0]){
                try{Folder.Add(Shell.FromFile(p));}catch(ArgumentException){}catch(System.IO.IOException){}
            }
            if(Folder.Pins.Count>before) {Changed();Home(160.0*Folder.Pins.Count);}
            else {
                PutCard(220,"info");Header("No new items",Back());
                Explain("Choose a local file, folder or app shortcut that isn't already in this collection.");
                Row("\uE710","Choose installed apps",Picker);
            }
        }
        void Browse() {
            dialog=true;
            try{
                var pick=new OpenFileDialog{Title="Add files to "+Folder.Name,Multiselect=true,CheckFileExists=true,
                    DereferenceLinks=false,Filter="All files (*.*)|*.*|Applications and shortcuts (*.exe, *.lnk)|*.exe;*.lnk"};
                if(pick.ShowDialog(this)==true)AddPaths(pick.FileNames);
            } finally {dialog=false;if(!closed)Activate();}
        }
    }
}
