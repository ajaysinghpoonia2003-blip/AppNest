using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AppNest {
    internal sealed partial class PanelWindow {
        const double MenuWidth=428;
        const double MenuTabHeight=396;
        Border menuScrim;
        Grid menuCard;
        Border menuNav,menuPane;
        StackPanel menuNavStack,menuBody;
        string menuTab="menu";
        bool menuClosing;
        internal bool MenuOpen {get{return menuCard!=null;}}

        static Brush CardBg(){return Glass.Light?Glass.B("#74FFFFFF"):Glass.B("#12FFFFFF");}
        static Brush CardBorder(){return Glass.Light?Glass.B("#20101C33"):Glass.B("#16FFFFFF");}
        static Brush Accent(){return Glass.Light?Glass.B("#0067C0"):Glass.B("#60CDFF");}

        void Section(string text,StackPanel target=null){
            var label=Glass.Text(text,12,true);label.Foreground=Glass.Soft;
            label.Margin=new Thickness(2,2,2,6);(target??body).Children.Add(label);
        }
        static void Mark(Button button,bool active) {
            button.Background=active?(Glass.Light?Glass.B("#401E579B"):Glass.B("#2E60CDFF")):Glass.Fill;
            button.BorderBrush=active?Accent():CardBorder();
        }
        Button MakeMenuBtn(UIElement content,string name,Action click,double radius=7,Brush bg=null,Brush border=null) {
            var b=Glass.Button(content,name,click,false,radius);
            b.ToolTip=null;
            if(bg!=null)b.Background=bg;
            if(border!=null)b.BorderBrush=border;
            return b;
        }
        FrameworkElement WinToggle(bool on) {
            var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var state=Glass.Text(on?"On":"Off",11.5);state.Foreground=Glass.Soft;
            state.Margin=new Thickness(0,0,8,0);row.Children.Add(state);
            var track=new Border{
                Width=36,Height=18,CornerRadius=new CornerRadius(9),
                Background=on?Accent():Brushes.Transparent,
                BorderBrush=on?Accent():(Glass.Light?Glass.B("#7A203048"):Glass.B("#88FFFFFF")),
                BorderThickness=new Thickness(1),Padding=new Thickness(2)
            };
            var knob=new Border{
                Width=12,Height=12,CornerRadius=new CornerRadius(6),
                HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Center,
                Background=on?(Glass.Light?Brushes.White:Glass.B("#0F1824")):(Glass.Light?Glass.B("#4B5B78"):Glass.B("#DDE6F5"))
            };
            track.Child=knob;row.Children.Add(track);
            return row;
        }
        void SettingCard(StackPanel target,string icon,string title,string subtitle,Action command,bool danger=false,UIElement right=null,string chevronValue=null) {
            var dock=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            if(right!=null){
                var fe=right as FrameworkElement;
                if(fe!=null)fe.VerticalAlignment=VerticalAlignment.Center;
                DockPanel.SetDock(right,Dock.Right);dock.Children.Add(right);
            } else if(chevronValue!=null || command!=null) {
                var r=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                if(chevronValue!=null){
                    var v=Glass.Text(chevronValue,12);v.Foreground=Glass.Soft;
                    v.Margin=new Thickness(0,0,7,0);r.Children.Add(v);
                }
                var chev=Glass.Glyph("\uE76C",10);chev.Foreground=Glass.Soft;
                r.Children.Add(chev);
                DockPanel.SetDock(r,Dock.Right);dock.Children.Add(r);
            }
            var glyph=Glass.Glyph(icon,15);glyph.Width=22;glyph.Margin=new Thickness(0,0,11,0);
            DockPanel.SetDock(glyph,Dock.Left);dock.Children.Add(glyph);
            var textStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var lbl=Glass.Text(title,12.5,true);
            textStack.Children.Add(lbl);
            if(!String.IsNullOrEmpty(subtitle)){
                var sub=Glass.Text(subtitle,11);sub.Foreground=Glass.Soft;sub.Opacity=.88;
                sub.Margin=new Thickness(0,1,0,0);textStack.Children.Add(sub);
            }
            if(danger)lbl.Foreground=glyph.Foreground=Glass.Light?Glass.B("#AC1C32"):Glass.B("#FFBDC8");
            dock.Children.Add(textStack);
            var cardBtn=MakeMenuBtn(dock,title,command,7,CardBg(),CardBorder());
            cardBtn.Height=String.IsNullOrEmpty(subtitle)?36:46;
            cardBtn.Padding=new Thickness(11,0,11,0);
            cardBtn.Margin=new Thickness(0,0,0,4);
            target.Children.Add(cardBtn);
        }
        Rect AnchorMenuRect(double width,double height) {
            var area=Tile.WorkArea;
            double w=Math.Min(width,area.Width-2*Outer);
            double h=Math.Min(height,area.Height-2*Outer);
            double x=Glass.Clamp(homeRect.Right-w-4,area.Left+Outer,area.Right-Outer-w);
            double y=Glass.Clamp(homeRect.Top+58,area.Top+Outer,area.Bottom-Outer-h);
            return new Rect(Glass.Snap(x,Tile.DeviceScale),Glass.Snap(y,Tile.DeviceScale),w,h);
        }
        void PositionWithMenu() {
            if(menuCard==null)return;
            var menuRect=AnchorMenuRect(menuCard.Width,menuCard.Height);
            var union=Rect.Union(homeRect,menuRect);
            SetWindowBounds(new Rect(union.Left-Outer,union.Top-Outer,union.Width+2*Outer,union.Height+2*Outer));
            if(card!=null)PlaceInRoot(card,homeRect);
            PlaceInRoot(menuCard,menuRect);
        }
        void RestoreHomeBounds() {
            if(closed||card==null||mode!="home")return;
            SetWindowBounds(new Rect(homeRect.Left-Outer,homeRect.Top-Outer,homeRect.Width+2*Outer,homeRect.Height+2*Outer));
            PlaceInRoot(card,homeRect);
        }
        internal void DetachMenu() {
            menuClosing=false;
            if(menuCard!=null){
                menuCard.BeginAnimation(UIElement.OpacityProperty,null);
                menuCard.CacheMode=null;menuCard.RenderTransform=Transform.Identity;
                if(root!=null)root.Children.Remove(menuCard);
                menuCard=null;menuNav=null;menuPane=null;menuNavStack=null;menuBody=null;
            }
            if(menuScrim!=null){
                if(root!=null)root.Children.Remove(menuScrim);
                menuScrim=null;
            }
            if(card!=null){
                card.BeginAnimation(UIElement.OpacityProperty,null);
                card.Opacity=1;card.IsHitTestVisible=true;
            }
        }
        public void Options() {
            if(mode!="home"){Home();return;}
            if(menuCard!=null && !menuClosing){CloseMenu();return;}
            OpenMenu("menu");
        }
        internal void HandleMenuEscape() {
            if(menuTab=="name_rename"||menuTab=="name_new"||menuTab=="confirm")OpenMenu("menu");
            else CloseMenu();
        }
        internal void OpenMenu(string tab) {
            if(closed||dismissing||mode!="home")return;
            if(menuClosing)DetachMenu();
            menuTab=tab;
            if(menuCard==null) {
                pendingOpenAnim=false;
                if(card!=null){
                    card.BeginAnimation(UIElement.OpacityProperty,null);
                    card.RenderTransform=Transform.Identity;card.CacheMode=null;
                    card.IsHitTestVisible=false;
                    if(SystemParameters.ClientAreaAnimation)
                        card.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(card.Opacity,.48,145,true));
                    else card.Opacity=.48;
                }
                menuScrim=new Border{Background=Glass.B("#01000000")};
                menuScrim.MouseLeftButtonDown+=delegate{CloseMenu();};
                root.Children.Add(menuScrim);
                CreateMenuSurface();
                if(SystemParameters.ClientAreaAnimation) {
                    var target=menuCard;
                    target.CacheMode=new BitmapCache(Math.Min(2.0,DeviceScale));
                    var group=new TransformGroup();
                    var scale=new ScaleTransform(1,1);
                    var shift=new TranslateTransform(0,0);
                    group.Children.Add(scale);group.Children.Add(shift);
                    target.RenderTransformOrigin=new Point(.88,.02);
                    target.RenderTransform=group;
                    var scaleAnim=Glass.Ease(.92,1,165);
                    scaleAnim.Completed+=delegate{
                        target.CacheMode=null;
                        if(target.RenderTransform==group)target.RenderTransform=Transform.Identity;
                    };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,scaleAnim);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,Glass.Ease(.92,1,165));
                    shift.BeginAnimation(TranslateTransform.YProperty,Glass.Ease(-7,0,165));
                    target.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(0,1,130));
                }
                return;
            }
            RebuildMenuSurface(true,false);
        }
        void BuildMenuShell(Rect menuRect) {
            menuCard=Glass.Surface(menuRect.Left,menuRect.Top,menuRect.Width,menuRect.Height,16,false,Tile.DeviceScale,Folder.Theme);
            var split=new DockPanel();
            menuNav=new Border{
                Width=138,CornerRadius=new CornerRadius(16,0,0,16),
                Background=Glass.Light?Glass.B("#24E0E8F4"):Glass.B("#26040812"),
                BorderBrush=Glass.Light?Glass.B("#1A101C33"):Glass.B("#14FFFFFF"),
                BorderThickness=new Thickness(0,0,1,0),Padding=new Thickness(8,14,8,12)
            };
            menuNavStack=new StackPanel();
            menuNav.Child=menuNavStack;
            DockPanel.SetDock(menuNav,Dock.Left);split.Children.Add(menuNav);
            menuBody=new StackPanel();
            menuPane=new Border{Padding=new Thickness(14,14,14,12),Child=menuBody};
            split.Children.Add(menuPane);
            menuCard.Children.Add(split);
            PlaceInRoot(menuCard,menuRect);
        }
        void CreateMenuSurface() {
            var menuRect=AnchorMenuRect(MenuWidth,MenuTabHeight);
            var union=Rect.Union(homeRect,menuRect);
            SetWindowBounds(new Rect(union.Left-Outer,union.Top-Outer,union.Width+2*Outer,union.Height+2*Outer));
            if(card!=null)PlaceInRoot(card,homeRect);
            BuildMenuShell(menuRect);
            root.Children.Add(menuCard);
            PopulateMenuContent();
        }
        void RebuildMenuSurface(bool animateInner,bool rebuildGlass=false) {
            if(menuCard==null)return;
            if(rebuildGlass) {
                int idx=root.Children.IndexOf(menuCard);
                var old=menuCard;
                var menuRect=AnchorMenuRect(MenuWidth,MenuTabHeight);
                var union=Rect.Union(homeRect,menuRect);
                SetWindowBounds(new Rect(union.Left-Outer,union.Top-Outer,union.Width+2*Outer,union.Height+2*Outer));
                if(card!=null)PlaceInRoot(card,homeRect);
                BuildMenuShell(menuRect);
                if(idx>=0){root.Children.Remove(old);root.Children.Insert(idx,menuCard);}
                else root.Children.Add(menuCard);
            }
            PopulateMenuContent();
            if(animateInner && SystemParameters.ClientAreaAnimation)AnimateSwap(menuBody);
        }
        internal void CloseMenu() {
            if(menuCard==null||menuClosing)return;
            if(!SystemParameters.ClientAreaAnimation){
                DetachMenu();RestoreHomeBounds();return;
            }
            menuClosing=true;
            var target=menuCard;
            target.IsHitTestVisible=false;
            if(menuScrim!=null)menuScrim.IsHitTestVisible=false;
            if(card!=null)card.BeginAnimation(UIElement.OpacityProperty,Glass.Ease(card.Opacity,1,125,true));
            target.CacheMode=new BitmapCache(Math.Min(2.0,DeviceScale));
            var group=new TransformGroup();
            var scale=new ScaleTransform(1,1);
            var shift=new TranslateTransform(0,0);
            group.Children.Add(scale);group.Children.Add(shift);
            target.RenderTransformOrigin=new Point(.88,.02);
            target.RenderTransform=group;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,Glass.Ease(1,.92,125,true));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,Glass.Ease(1,.92,125,true));
            shift.BeginAnimation(TranslateTransform.YProperty,Glass.Ease(0,-6,125,true));
            var fade=Glass.Ease(1,0,120,true);
            fade.Completed+=delegate{
                if(menuCard!=target||closed)return;
                DetachMenu();RestoreHomeBounds();
            };
            target.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        void PopulateNav() {
            if(menuNavStack==null)return;
            menuNavStack.Children.Clear();
            var brand=new StackPanel{Margin=new Thickness(6,0,4,12)};
            brand.Children.Add(Glass.Text("Settings",14,true));
            var sub=Glass.Text(Folder.Name,11);sub.Foreground=Glass.Soft;sub.Margin=new Thickness(0,1,0,0);
            brand.Children.Add(sub);menuNavStack.Children.Add(brand);
            Action<string,string,string,string> nav=(id,icon,label,autoName)=>{
                bool active=menuTab==id || (id=="menu" && (menuTab=="name_rename"||menuTab=="name_new"||menuTab=="confirm"));
                var row=new DockPanel();
                var pill=new Border{
                    Width=3,Height=15,CornerRadius=new CornerRadius(1.5),
                    Background=active?Accent():Brushes.Transparent,Margin=new Thickness(0,0,5,0),
                    VerticalAlignment=VerticalAlignment.Center
                };
                DockPanel.SetDock(pill,Dock.Left);row.Children.Add(pill);
                var g=Glass.Glyph(icon,13);g.Width=16;g.Margin=new Thickness(0,0,7,0);
                DockPanel.SetDock(g,Dock.Left);row.Children.Add(g);
                var txt=Glass.Text(label,12,active);row.Children.Add(txt);
                var b=MakeMenuBtn(row,autoName,delegate{if(menuTab!=id)OpenMenu(id);},6,
                    active?(Glass.Light?Glass.B("#24142442"):Glass.B("#16FFFFFF")):Brushes.Transparent,Brushes.Transparent);
                b.Height=33;b.Padding=new Thickness(4,0,4,0);b.Margin=new Thickness(0,0,0,3);
                menuNavStack.Children.Add(b);
            };
            nav("menu","\uE71D","General","Menu tab");
            nav("appearance","\uE790","Appearance","Appearance");
            nav("size","\uE740","Size & layout","Size & layout");
            var sep=new Border{Height=1,Margin=new Thickness(6,136,6,8),Background=Glass.Light?Glass.B("#18101C33"):Glass.B("#14FFFFFF")};
            menuNavStack.Children.Add(sep);
            var quitRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var qg=Glass.Glyph("\uE7E8",13);qg.Width=16;qg.Margin=new Thickness(4,0,7,0);quitRow.Children.Add(qg);
            quitRow.Children.Add(Glass.Text("Quit AppNest",12));
            var quit=MakeMenuBtn(quitRow,"Quit AppNest",delegate{Application.Current.Shutdown();},6);
            quit.Height=32;quit.Padding=new Thickness(4,0,4,0);
            menuNavStack.Children.Add(quit);
        }
        void PopulateMenuContent() {
            if(menuBody==null)return;
            PopulateNav();
            menuBody.Children.Clear();
            if(menuTab=="name_rename"||menuTab=="name_new"||menuTab=="confirm"){
                var bar=new DockPanel{Height=30,Margin=new Thickness(0,0,0,12)};
                var done0=MakeMenuBtn(Glass.Text("Done",12,true),"Done",delegate{CloseMenu();},6,CardBg(),CardBorder());
                done0.Height=26;done0.Padding=new Thickness(10,0,10,0);DockPanel.SetDock(done0,Dock.Right);bar.Children.Add(done0);
                var back=MakeMenuBtn(Glass.Glyph("\uE72B",12),"Back to options",delegate{OpenMenu("menu");},6,CardBg(),CardBorder());
                back.Width=28;back.Height=26;back.Margin=new Thickness(0,0,8,0);bar.Children.Add(back);
                bar.Children.Add(Glass.Text(menuTab=="name_new"?"New collection":menuTab=="name_rename"?"Rename collection":
                    (host.Tiles.Count==1?"Clear collection?":"Delete collection?"),15,true));
                menuBody.Children.Add(bar);
                if(menuTab=="confirm"){
                    bool last=host.Tiles.Count==1;
                    var msg=Glass.Text("This removes "+(last?"the shortcuts in this collection.":"the collection and its shortcuts.")+" Your original files stay untouched.",12.5);
                    msg.TextWrapping=TextWrapping.Wrap;msg.Foreground=Glass.Soft;msg.Margin=new Thickness(2,0,2,12);
                    menuBody.Children.Add(msg);
                    SettingCard(menuBody,"\uE74D",last?"Clear shortcuts":"Delete collection",null,delegate{
                        if(last){Folder.Pins.Clear();Changed();RefreshHomeBehindMenu(0);CloseMenu();}
                        else host.Delete(Tile);
                    },true);
                } else PopulateNameForm(menuBody,null,menuTab=="name_new",null);
                return;
            }
            var top=new DockPanel{Height=30,Margin=new Thickness(0,0,0,10)};
            var done=MakeMenuBtn(Glass.Text("Done",12,true),"Done",delegate{CloseMenu();},6,CardBg(),CardBorder());
            done.Height=26;done.Padding=new Thickness(10,0,10,0);DockPanel.SetDock(done,Dock.Right);top.Children.Add(done);
            string heading=menuTab=="menu"?"General":menuTab=="appearance"?"Appearance":"Size & layout";
            top.Children.Add(Glass.Text(heading,17,true));
            menuBody.Children.Add(top);

            if(menuTab=="menu") {
                SettingCard(menuBody,"\uE790","Appearance","Theme, glass icons and blur",delegate{OpenMenu("appearance");},false,null,Folder.Theme);
                SettingCard(menuBody,"\uE740","Size & layout","Icons, drawer size and rows",delegate{OpenMenu("size");},false,null,Folder.IconSize+" px");
                Section("Collection",menuBody);
                SettingCard(menuBody,"\uE70F","Rename collection",null,delegate{OpenMenu("name_rename");});
                SettingCard(menuBody,"\uE8F4","New collection",null,delegate{OpenMenu("name_new");});
                SettingCard(menuBody,"\uE8B7","Add files or shortcuts",null,delegate{DetachMenu();RestoreHomeBounds();Browse();});
                SettingCard(menuBody,"\uE718","Keep tiles on top","Float above other windows",delegate{
                    host.State.OnTop=!host.State.OnTop;host.Refresh();PopulateMenuContent();
                },false,WinToggle(host.State.OnTop));
                SettingCard(menuBody,"\uE74D",host.Tiles.Count>1?"Delete collection":"Clear collection",null,delegate{OpenMenu("confirm");},true);
                return;
            }
            if(menuTab=="appearance") {
                Section("Theme",menuBody);
                var choices=new UniformGrid{Columns=3,Rows=2,Margin=new Thickness(-2,0,-2,10)};
                foreach(var key in Palette.Names) {
                    var palette=Palette.For(key);bool active=Folder.Theme==key;
                    var inner=new Grid{Height=44};
                    var label=Glass.Text(key,12,true);label.Foreground=palette.Light?Glass.B("#14203D"):Brushes.White;
                    label.Margin=new Thickness(9,0,0,0);inner.Children.Add(label);
                    if(active){
                        var check=Glass.Glyph("\uE73E",11);check.Foreground=label.Foreground;
                        check.HorizontalAlignment=HorizontalAlignment.Right;check.Margin=new Thickness(0,0,8,0);inner.Children.Add(check);
                    }
                    var swatch=new Border{Background=palette.Swatch(),CornerRadius=new CornerRadius(7),Child=inner,
                        BorderBrush=active?Accent():CardBorder(),BorderThickness=new Thickness(active?2:1)};
                    var choose=MakeMenuBtn(swatch,key+" theme",delegate{
                        Folder.Theme=key;
                        if(host.State.Folders[0]==Folder)host.State.Light=key=="White";
                        Changed();RefreshHomeBehindMenu();RebuildMenuSurface(false,true);
                    },8);
                    choose.Height=48;choose.Margin=new Thickness(2);choices.Children.Add(choose);
                }
                menuBody.Children.Add(choices);
                Section("Icons & backdrop",menuBody);

                var finishDock=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
                var pills=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                foreach(bool glass in new[]{false,true}) {
                    var b=MakeMenuBtn(Glass.Text(glass?"Liquid glass":"Original",11.5,Folder.GlassIcons==glass),
                        glass?"Liquid glass":"Original",delegate{
                            Folder.GlassIcons=glass;Changed();RefreshHomeBehindMenu();PopulateMenuContent();
                        },6);
                    b.Height=26;b.Padding=new Thickness(9,0,9,0);b.Margin=new Thickness(glass?4:0,0,0,0);
                    Mark(b,Folder.GlassIcons==glass);pills.Children.Add(b);
                }
                DockPanel.SetDock(pills,Dock.Right);finishDock.Children.Add(pills);
                var fg=Glass.Glyph("\uE81E",15);fg.Width=22;fg.Margin=new Thickness(0,0,10,0);
                DockPanel.SetDock(fg,Dock.Left);finishDock.Children.Add(fg);
                finishDock.Children.Add(Glass.Text("Icon style",12.5,true));
                menuBody.Children.Add(new Border{
                    CornerRadius=new CornerRadius(7),Background=CardBg(),BorderBrush=CardBorder(),
                    BorderThickness=new Thickness(1),Height=46,Padding=new Thickness(11,0,10,0),
                    Margin=new Thickness(0,0,0,4),Child=finishDock
                });

                var blurPill=new Border{
                    CornerRadius=new CornerRadius(6),Background=Glass.Fill,BorderBrush=CardBorder(),
                    BorderThickness=new Thickness(1),Height=26,Padding=new Thickness(10,0,10,0)
                };
                var br=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                br.Children.Add(Glass.Text(new[]{"Medium","High","Low"}[host.State.Blur],11.5,true));
                var bChev=Glass.Glyph("\uE70D",9);bChev.Foreground=Glass.Soft;bChev.Margin=new Thickness(6,1,0,0);
                br.Children.Add(bChev);blurPill.Child=br;
                SettingCard(menuBody,"\uE793","Wallpaper blur","Shared across collections",delegate{
                    host.State.Blur=(host.State.Blur+1)%3;host.Refresh();RefreshHomeBehindMenu();RebuildMenuSurface(false,true);
                },false,blurPill);
                return;
            }
            if(menuTab=="size") {
                Section("Scale & layout",menuBody);
                Stepper(menuBody,"Icon size","32 to 96 px",Folder.IconSize,Sizes.Icons,v=>Folder.IconSize=v,Folder.IconSize+" px");
                Stepper(menuBody,"Drawer width","320 to 980 px",Folder.DrawerWidth,Sizes.Widths,v=>Folder.DrawerWidth=v,Folder.DrawerWidth+" px");
                Stepper(menuBody,"Drawer rows","Auto or 1 to 6 rows",Folder.DrawerHeight>0?-1:Folder.VisibleRows,Sizes.Rows,v=>{Folder.VisibleRows=v;Folder.DrawerHeight=0;},
                    Folder.DrawerHeight>0?"Custom":Folder.VisibleRows==0?"Auto":Folder.VisibleRows.ToString());
                Stepper(menuBody,"Desktop tile","Closed folder size",Folder.TileSize,Sizes.Tiles,v=>Folder.TileSize=v,Folder.TileSize+" px");
                var footer=new DockPanel{Margin=new Thickness(2,8,2,0)};
                var reset=MakeMenuBtn(Glass.Text("Reset sizes",12,true),"Reset sizes",delegate{
                    Folder.DefaultSizes();Tile.FitTile();Tile.Constrain();Changed();RefreshHomeBehindMenu();PopulateMenuContent();
                },6,CardBg(),CardBorder());
                reset.Height=28;reset.Padding=new Thickness(11,0,11,0);
                DockPanel.SetDock(reset,Dock.Right);footer.Children.Add(reset);
                int available=(int)Math.Min(Folder.DrawerWidth,Tile.WorkArea.Width-Outer*2);
                var summary=Glass.Text(Sizes.Columns(available,Folder.IconSize)+" per row · Drag corners",11.5);
                summary.Foreground=Glass.Soft;footer.Children.Add(summary);menuBody.Children.Add(footer);
            }
        }
        void Stepper(StackPanel target,string caption,string sub,int value,int[] values,Action<int> assign,string formatted) {
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            Func<int,Button> ctrl=direction=>{
                var b=MakeMenuBtn(Glass.Glyph(direction==1?"\uE710":"\uE738",11),
                    (direction==1?"Increase ":"Decrease ")+caption.ToLowerInvariant(),delegate{
                        assign(Sizes.Step(values,value,direction));Tile.FitTile();Tile.Constrain();Changed();RefreshHomeBehindMenu();PopulateMenuContent();
                    },6,Glass.Fill,CardBorder());
                b.Width=26;b.Height=26;
                b.IsEnabled=Sizes.Step(values,value,direction)!=value;b.Opacity=b.IsEnabled?1:.28;
                return b;
            };
            controls.Children.Add(ctrl(-1));
            var now=Glass.Text(formatted,12.5,true);now.TextAlignment=TextAlignment.Center;now.Width=54;
            controls.Children.Add(now);
            controls.Children.Add(ctrl(1));
            var dock=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(controls,Dock.Right);dock.Children.Add(controls);
            var textStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            textStack.Children.Add(Glass.Text(caption,12.5,true));
            var s=Glass.Text(sub,11);s.Foreground=Glass.Soft;s.Opacity=.85;textStack.Children.Add(s);
            dock.Children.Add(textStack);
            target.Children.Add(new Border{
                CornerRadius=new CornerRadius(7),Background=CardBg(),BorderBrush=CardBorder(),
                BorderThickness=new Thickness(1),Height=48,Padding=new Thickness(11,0,9,0),
                Margin=new Thickness(0,0,0,4),Child=dock
            });
        }
        internal void Collections(Pin move) {
            var targets=host.Tiles.Where(t=>move==null||t!=Tile).ToList();
            PutCard(164+Math.Max(1,Math.Min(6,targets.Count))*57,"collections");
            Header(move==null?"Collections":"Move to collection",Back());
            var list=new StackPanel();
            foreach(var other in targets){
                var model=other.Model;
                var line=new DockPanel{Margin=new Thickness(8,0,10,0)};
                var count=Glass.Text(model.Pins.Count.ToString(),13);count.Foreground=Glass.Soft;
                DockPanel.SetDock(count,Dock.Right);line.Children.Add(count);
                var mini=new UniformGrid{Rows=2,Columns=2,Margin=new Thickness(3)};
                foreach(var item in model.Pins.Take(4))
                    mini.Children.Add(Glass.Icon(host.Apps,item,13,model.GlassIcons));
                var thumb=new Border{Width=38,Height=38,Margin=new Thickness(0,0,13,0),CornerRadius=new CornerRadius(11),
                    BorderBrush=Glass.B("#63FFFFFF"),BorderThickness=new Thickness(1),Background=Palette.For(model.Theme).Swatch(),Child=mini};
                line.Children.Add(thumb);
                var text=Glass.Text(model.Name,15,true);line.Children.Add(text);
                var button=Glass.Button(line,(move==null?"Open ":"Move to ")+model.Name,delegate{
                    if(move!=null) {
                        if(!model.Add(move))return;
                        Folder.Pins.Remove(move);Changed();other.Draw();
                    }
                    if(other==Tile)Home();else host.Open(other);
                },other==Tile,14);
                button.Height=53;button.Margin=new Thickness(2);
                if(move!=null && model.Pins.Any(p=>p.Same(move))){
                    count.Text="Already added";button.IsEnabled=false;button.Opacity=.62;
                }
                list.Children.Add(button);
            }
            if(targets.Count==0) {
                var hint=Glass.Text("Create a collection to move this item.",14);hint.Height=57;
                hint.Margin=new Thickness(6,0,0,0);list.Children.Add(hint);
            }
            var viewer=new ScrollViewer{Height=Math.Max(1,Math.Min(6,targets.Count))*57,Content=list,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Glass.StyleScroll(viewer);body.Children.Add(viewer);Separator();
            Row("\uE710","New collection",delegate{NameScreen(null,true,move);});
        }
    }
}
