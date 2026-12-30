using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;

namespace AppNest {
    static class Checks {
        static Host host;
        static string dir=Path.GetFullPath("build");
        static int n;
        static void Verify(bool ok,string details) {
            if(!ok)throw new Exception("FAIL: "+details);
            Console.WriteLine("OK "+(++n)+" "+details);
        }
        static void Pump(int ms) {
            var stop=Stopwatch.StartNew();
            do{
                var loop=new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{loop.Continue=false;}));
                Dispatcher.PushFrame(loop);Thread.Sleep(12);
            }while(stop.ElapsedMilliseconds<ms);
        }
        static void Snap(Window w,string name) {
            w.UpdateLayout();Pump(35);
            var root=(FrameworkElement)w.Content;
            var dpi=VisualTreeHelper.GetDpi(w);
            var pic=new RenderTargetBitmap((int)Math.Round(w.ActualWidth*dpi.DpiScaleX),(int)Math.Round(w.ActualHeight*dpi.DpiScaleY),
                dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
            pic.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(pic));
            using(var file=File.Create(Path.Combine(dir,name+".png")))png.Save(file);
        }
        static IEnumerable<DependencyObject> All(DependencyObject parent) {
            if(parent==null)yield break;yield return parent;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach(var o in All(VisualTreeHelper.GetChild(parent,i))) yield return o;
        }
        static Button Find(string tip) {
            host.Panel.UpdateLayout();
            return All(host.Panel).OfType<Button>().FirstOrDefault(b=>AutomationProperties.GetName(b).StartsWith(tip,StringComparison.OrdinalIgnoreCase));
        }
        static void Press(string tip) {
            var b=Find(tip);if(b==null)throw new Exception("Missing button: "+tip);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(80);
        }
        static TextBox Input(){return All(host.Panel).OfType<TextBox>().First();}
        static int Probes(){
            try{return File.ReadAllLines(Path.Combine(dir,"probe-result.txt")).Length;}catch(IOException){return 0;}
        }
        static bool AlphaOk(BitmapSource bitmap) {
            BitmapSource src=bitmap;
            if(src.Format!=PixelFormats.Pbgra32)src=new FormatConvertedBitmap(src,PixelFormats.Pbgra32,null,0);
            var pixels=new byte[src.PixelWidth*src.PixelHeight*4];
            src.CopyPixels(pixels,src.PixelWidth*4,0);
            for(int i=0;i<pixels.Length;i+=4)if(pixels[i]>pixels[i+3]||pixels[i+1]>pixels[i+3]||pixels[i+2]>pixels[i+3])return false;
            return true;
        }
        static void CheckScales(List<BitmapSource> pictures) {
            Verify(pictures.All(AlphaOk),"Valid premultiplied source alpha");
            foreach(double scale in new double[]{1,1.25,1.5,1.75,2}) {
                int px=(int)(56*scale);
                var sample=new PixelIcon(pictures[0]);
                VisualTreeHelper.SetRootDpi(sample,new DpiScale(scale,scale));
                sample.Measure(new Size(56,56));sample.Arrange(new Rect(0,0,56,56));sample.UpdateLayout();
                var frame=new RenderTargetBitmap(px,px,scale*96,scale*96,PixelFormats.Pbgra32);
                frame.Render(sample);
                bool valid=sample.Displayed!=null && sample.Displayed.PixelWidth==px && sample.Displayed.PixelHeight==px;
                foreach(var icon in pictures) {
                    var resized=IconFilter.Fit(icon,px,px);
                    valid&=AlphaOk(resized) && resized.PixelWidth==px && resized.PixelHeight==px;
                    var glazed=IconFilter.Fit(icon,px,px,true);
                    valid&=AlphaOk(glazed) && SameShape(resized,glazed);
                    var clearGlazed=IconFilter.Fit(icon,px,px,true,true,false);
                    valid&=AlphaOk(clearGlazed) && TranslucentGlass(clearGlazed);
                    var lightGlazed=IconFilter.Fit(icon,px,px,true,true,true);
                    valid&=AlphaOk(lightGlazed) && TranslucentGlass(lightGlazed);
                }
                Verify(valid,String.Format("Rendered at {0}% with {1} px icons and valid edge alpha",scale*100,px));
            }
        }
        static bool TranslucentGlass(BitmapSource glass){
            int stride=4*glass.PixelWidth;
            byte[] y=new byte[stride*glass.PixelHeight];
            glass.CopyPixels(y,stride,0);
            int translucent=0, rim=0;
            for(int i=3;i<y.Length;i+=4){
                if(y[i]>0 && y[i]<160)translucent++;
                if(y[i]>=160)rim++;
            }
            return translucent>0 && rim>0;
        }
        static bool SameShape(BitmapSource a,BitmapSource b){
            if(a.PixelWidth!=b.PixelWidth||a.PixelHeight!=b.PixelHeight)return false;
            int stride=4*a.PixelWidth;
            byte[] x=new byte[stride*a.PixelHeight],y=new byte[x.Length];
            a.CopyPixels(x,stride,0);b.CopyPixels(y,stride,0);
            for(int i=3;i<x.Length;i+=4)if(x[i]!=y[i])return false;
            return !x.SequenceEqual(y);
        }
        static void Regression(string parent,BitmapSource icon){
            var oldDir=Path.Combine(parent,"v11");
            Directory.CreateDirectory(oldDir);
            File.WriteAllText(Path.Combine(oldDir,"folders.json"),
                "{\"Folders\":[{\"Name\":\"Old collection\",\"X\":220,\"Y\":80,\"Pins\":[{\"Name\":\"Explorer\",\"Target\":\"shell:AppsFolder\\\\Microsoft.Windows.Explorer\"}]}],\"Light\":true,\"Blur\":2}");
            var old=new Store(oldDir).Read();
            var legacy=old.Folders.Single();
            Verify(legacy.Theme=="White" && legacy.IconSize==56 && legacy.TileSize==84 && legacy.Pins.Count==1 &&
               legacy.Name=="Old collection" && legacy.X==220 && old.Blur==2,"Previous format keeps name, position, apps, theme and blur");
            bool shapes=true, layouts=true;
            foreach(int size in Sizes.Icons){
                foreach(double scale in new double[]{1,1.25,1.5,1.75,2}){
                    int pixels=PixelIcon.Pixels(size,scale);
                    var original=IconFilter.Fit(icon,pixels,pixels);
                    var gloss=IconFilter.Fit(icon,pixels,pixels,true);
                    shapes&=SameShape(original,gloss) && AlphaOk(gloss);
                }
                foreach(int width in Sizes.Widths)layouts&=Sizes.Columns(width,size)*(size+24)<=width-58;
            }
            Verify(shapes,"All 45 glass size and scale combinations preserve alpha and change the finish");
            Verify(layouts,"Every drawer width leaves room at every icon size");
        }
        static void CheckLayouts(Tile tile) {
            var f=tile.Model;
            var keep=f.Theme;
            foreach(int width in new[]{340,852}) {
                f.Theme=width==340?"Black":"Jade";f.IconSize=96;f.DrawerWidth=width;f.TileSize=width==340?60:132;f.VisibleRows=6;
                tile.FitTile();tile.Constrain();tile.Draw();host.Panel.Home();Pump(140);
                var sv=All(host.Panel).OfType<ScrollViewer>().First();
                int columns=Sizes.Columns((int)Math.Min(width,tile.WorkArea.Width-48),96);
                var items=All(host.Panel).OfType<Button>().Where(b=>b.Height==140).ToList();
                Verify(items.Count==f.Pins.Count && items.All(b=>b.ActualWidth>=96) &&
                    host.Panel.Height<=tile.WorkArea.Height+.9 && host.Panel.Width<=tile.WorkArea.Width+.9 &&
                    (f.Pins.Count<=columns*6 || sv.ScrollableHeight>0),"Largest icons fit drawer width "+width+" without stretching");
                Snap(host.Panel,"layout-"+width);
            }
            f.VisibleRows=1;f.DrawerWidth=340;f.IconSize=32;f.Theme="Midnight";host.Panel.Home(2000);Pump(200);
            var scroller=All(host.Panel).OfType<ScrollViewer>().First();
            Verify(scroller.ScrollableHeight>0 && scroller.VerticalOffset>0,"Compact drawer can scroll to the final row");
            Snap(host.Panel,"compact");
            f.Theme=keep;f.DefaultSizes();tile.FitTile();tile.Constrain();tile.Draw();host.Panel.Home();Pump(130);
        }
        static void CheckCorners(Store store) {
            var panel=host.Panel;
            var tile=host.Tiles[0];
            var initial=panel.DrawerBounds;
            panel.UpdateLayout();
            var grips=All(panel).OfType<Border>().Where(b=>AutomationProperties.GetName(b).StartsWith("Resize drawer ")).ToArray();
            Verify(grips.Length==4 && grips.All(g=>g.ActualWidth>=30 && (g.Cursor==Cursors.SizeNESW||g.Cursor==Cursors.SizeNWSE)),"Four hover targets have diagonal resize cursors");
            foreach(var g in grips){
                var hit=g.InputHitTest(new Point(15,15));
                if(hit==null)throw new Exception("Handle lacks a hit region");
            }
            var hover=grips.Last();
            hover.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            Verify(hover.Child.Opacity>0,"Corner indicator appears on hover");
            Snap(panel,"hover");
            double scale=panel.DeviceScale;
            foreach(PanelWindow.Corner corner in Enum.GetValues(typeof(PanelWindow.Corner))){
                bool left=corner==PanelWindow.Corner.TopLeft||corner==PanelWindow.Corner.BottomLeft;
                bool top=corner==PanelWindow.Corner.TopLeft||corner==PanelWindow.Corner.TopRight;
                panel.BeginResize(corner,new Point(0,0));
                panel.UpdateResize(new Point((left?44:-44)*scale,(top?32:-32)*scale));
                Pump(80);
                var b=panel.DrawerBounds;
                bool anchor=Math.Abs((left?b.Right:b.Left)-(left?initial.Right:initial.Left))<=1 &&
                    Math.Abs((top?b.Bottom:b.Top)-(top?initial.Bottom:initial.Top))<=1;
                Verify(anchor && panel.LiveIconSize<56 && b.Width==392 && b.Height==264,corner+" shrinks the icons and holds the opposite corner");
                panel.EndResize(true);Pump(60);
                if(panel.DrawerBounds.Width!=initial.Width||tile.Model.IconSize!=56)throw new Exception("Resize cancellation failed");
            }
            panel.BeginResize(PanelWindow.Corner.BottomLeft,new Point(0,0));
            panel.UpdateResize(new Point(-102*scale,88*scale));Pump(80);
            Snap(panel,"drag");
            panel.EndResize(false);Pump(250);
            var custom=store.Read().Folders.First();
            Verify(custom.DrawerWidth==538&&custom.DrawerHeight==384&&custom.IconSize>56,"A custom width, height and larger icons survive reload");
            var pictures=All(panel).OfType<PixelIcon>().ToList();
            Verify(pictures.Count==tile.Model.Pins.Count && pictures.All(p=>p.Displayed!=null&&p.Displayed.PixelWidth==PixelIcon.Pixels(custom.IconSize,scale)),"New icon rasters match physical pixels after drag");
            Snap(panel,"resized");
            tile.Model.DefaultSizes();host.Save();host.Open(tile);Pump(450);
        }
        static void CheckPicker(){
            var picker=host.Panel.PickerList;
            Pump(650);
            int total=picker.ResultCount;
            Console.WriteLine("Installed items: "+total+"; live rows: "+picker.RowCount);
            Verify(total>0 && picker.HintVisible && picker.Search.Text.Length==0,"Empty search uses centered placeholder");
            Verify(picker.RowCount<=12 && picker.View.ScrollableHeight>0,"Continuous scroll uses no more than twelve row controls");
            var thumb=All(picker.View).OfType<Thumb>().First(t=>t.IsVisible);
            double startOffset=picker.View.VerticalOffset;
            thumb.RaiseEvent(new DragStartedEventArgs(2,4){RoutedEvent=Thumb.DragStartedEvent});
            thumb.RaiseEvent(new DragDeltaEventArgs(0,70){RoutedEvent=Thumb.DragDeltaEvent});
            thumb.RaiseEvent(new DragCompletedEventArgs(0,70,false){RoutedEvent=Thumb.DragCompletedEvent});
            Pump(230);
            Verify(picker.View.VerticalOffset>startOffset,"Dragging the scrollbar thumb advances the installed app list");
            Verify(All(host.Panel).OfType<Button>().Count(b=>AutomationProperties.GetName(b).StartsWith("Jump to "))==27,"A-Z and number index present");
            if(Find("Jump to A").IsEnabled)Press("Jump to A");
            Pump(750);Snap(host.Panel,"app-list");
            if(Find("Jump to W").IsEnabled) {
                Press("Jump to W");Pump(350);
                Verify(picker.View.VerticalOffset>0 && All(host.Panel).OfType<Button>().Any(b=>b.IsVisible && AutomationProperties.GetName(b).Contains(": W")),"Letter index scrolls directly to W");
            }
            picker.View.ScrollToEnd();Pump(450);
            Verify(picker.View.VerticalOffset>=picker.View.ScrollableHeight-1,"All apps reachable through the last row");
            Verify(host.Apps.PreviewCount<=24 && host.Apps.CacheCount<=16,"Artwork cache stays bounded while scrolling");
            Input().Text="zzz no such app 398423";Pump(100);
            Verify(picker.ResultCount==0&&!picker.HintVisible,"No-match message with placeholder hidden");
            Press("Clear search");
            Verify(picker.ResultCount==total&&picker.HintVisible&&picker.View.VerticalOffset==0,"Clear restores full list and top position");
            Input().Text="  wInDows ";Pump(250);
            Verify(picker.ResultCount>0 && picker.ResultCount<total&&!picker.HintVisible,"Whitespace and case-insensitive app search");
            Verify(PanelWindow.AppList.Rank("Visual Studio Code","vsc")<99 && PanelWindow.AppList.Rank("Visual Studio Code","code vis")<99,"Initials and reordered terms match");
            Press("Clear search");
        }
        static void Test() {
            var testdir=Path.Combine(dir,"test-"+Guid.NewGuid().ToString("N"));
            var store=new Store(testdir);
            var path=Path.Combine(dir,"Probe.exe");
            var probe=Shell.FromFile(path);
            int initial=Probes();
            Shell.Launch(probe);for(int i=0;i<60 && Probes()==initial;i++)Thread.Sleep(50);
            Verify(Probes()==initial+1,"Test program opened once");
            string link=Path.Combine(dir,"Test shortcut.lnk");
            dynamic ws=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=ws.CreateShortcut(link);shortcut.TargetPath=path;shortcut.WorkingDirectory=dir;shortcut.Save();
            var p=Shell.FromFile(link);
            Shell.Launch(p);for(int i=0;i<60 && Probes()==initial+1;i++)Thread.Sleep(50);
            Verify(Probes()==initial+2,"Shortcut opens its target");
            Verify(!Shell.Valid("powershell") && !Shell.Valid("https://example.org") && Shell.FromFile(Path.Combine(dir,"none.exe"))==null,"Unsupported and missing files rejected");
            host=new Host(store);host.Start(true);Pump(1100);
            Verify(host.Tiles.Count==1 && host.Panel!=null,"First run opens one Favorites folder");
            var tile=host.Tiles[0];
            Console.WriteLine("Wallpaper read: "+Glass.HasWallpaper+" | DPI scale: "+Glass.Dpi);
            Verify(tile.Model.Pins.Count>0 && tile.Model.Pins.All(x=>Shell.Exists(x)),"Windows app targets resolve ("+tile.Model.Pins.Count+")");
            var pictures=tile.Model.Pins.Select(x=>Shell.ReadIcon(x.Target)).ToList();
            Verify(pictures.All(x=>x!=null),"Shell app icons load");
            CheckScales(pictures);
            Regression(testdir,pictures[0]);
            var fingerprints=pictures.Select(x=>{var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(x));
                 using(var bytes=new MemoryStream()){enc.Save(bytes);return Convert.ToBase64String(bytes.ToArray());}});
            Verify(fingerprints.Distinct().Count()==pictures.Count,"Starter icons are distinct, with no repeated placeholder artwork");
            Snap(host.Panel,"home"); Snap(tile,"tile");
            var current=All(host.Panel).OfType<PixelIcon>().ToList();
            Verify(current.Count==pictures.Count && current.All(i=>i.Displayed!=null && i.Displayed.PixelWidth==PixelIcon.Pixels(56,host.Panel.DeviceScale)),
                "Every visible starter icon matches this screen's pixel grid");
            Press("Collection options");Snap(host.Panel,"settings");
            Verify(host.Panel.MenuOpen && All(host.Panel).OfType<PixelIcon>().Count()==pictures.Count,"3-dot menu overlays intact home drawer");
            Press("Appearance");Snap(host.Panel,"appearance");
            Press("Wallpaper blur");Verify(Glass.Blur==1 && store.Read().Blur==1,"High blur selected and saved");
            Press("Wallpaper blur");Verify(Glass.Blur==2,"Low blur selected");
            Press("Wallpaper blur");Verify(Glass.Blur==0,"Medium blur restored");
            Press("Original");Verify(!tile.Model.GlassIcons,"Original artwork selected");
            Press("Liquid glass");Verify(tile.Model.GlassIcons,"Glass finish restored");
            foreach(string palette in Palette.Names){Press(palette+" theme");Verify(store.Read().Folders[0].Theme==palette,palette+" theme selected");}
            Press("White theme");Press("Done");Pump(160);Snap(host.Panel,"light");
            Verify(!host.Panel.MenuOpen && Find("Wallpaper blur")==null,"Closing 3-dot menu detaches settings controls from visual tree");
            Press("Collection options");Press("Size & layout");
            Press("Increase icon size");Press("Increase drawer width");Press("Increase desktop tile");Press("Increase drawer rows");
            Snap(host.Panel,"resize");Press("Done");
            var sized=store.Read().Folders.Single();
            Verify(sized.IconSize==64&&sized.DrawerWidth==484 && sized.VisibleRows==1 && sized.TileSize==96 &&
               host.Panel.Width==532 && tile.Height==140,"Icon, drawer width, rows and tile resize persist");
            Press("Collection options");Press("Size & layout");Press("Reset sizes");Press("Done");
            Verify(host.Panel.Width==484 && tile.Height==128 && tile.Model.IconSize==56 && tile.Model.VisibleRows==0,"Reset sizes");
            CheckLayouts(tile);
            CheckCorners(store);
            tile.Model.Theme="Black";tile.Draw();host.Panel.Home();
            Press("Add");
            var timer=Stopwatch.StartNew();
            while(Find("Add to collection: ")==null && Find("Remove from collection: ")==null && timer.ElapsedMilliseconds<20000)Pump(100);
            Verify(Find("Add to collection: ")!=null,"Installed apps listed");
            CheckPicker();
            Input().Text="Windows";Pump(450);Snap(host.Panel,"picker");
            Input().Text="";Pump(120);
            var count=tile.Model.Pins.Count; Press("Add to collection: ");
            Verify(tile.Model.Pins.Count==count+1,"Picker adds an installed app");
            var last=tile.Model.Pins.Last();Press("Remove from collection: "+last.Name);
            Verify(tile.Model.Pins.Count==count,"Picker removes an app");
            Press("Done");Verify(host.Apps.PreviewCount==0 && host.Panel.PickerList==null,"Leaving the picker releases the rows and preview cache");
            tile.Model.Theme="White";tile.Draw();host.Panel.Home();Press("Switch collection");Press("New collection");Snap(host.Panel,"naming");
            Press("Gaming");Press("Create collection");
            Verify(host.Tiles.Count==2 && host.Panel.Tile.Model.Name=="Gaming","Created independent desktop tile from preset");
            Snap(host.Panel,"empty");host.Panel.AddPaths(new[]{path,path,link}); Pump(400);
            var dev=host.Tiles[1].Model;
            Verify(dev.Pins.Count==2,"Multiple dropped items imported, duplicate ignored");
            dev.Move(0,1); host.Save();
            var copy=store.Read();
            Verify(copy.Light && copy.Folders.Count==2 && copy.Folders[1].Pins[0].Target==link &&
                copy.Folders[1].X==dev.X && copy.Folders[1].Y==dev.Y,"JSON round-trip preserves order, position, folders and theme");
            Press("Collection options");Press("Rename collection");Input().Text="Editing";Press("Save");
            Verify(store.Read().Folders[1].Name=="Editing","Renaming persists");
            Press("Collection options");Press("Appearance");Press("Violet theme");Press("Done");
            Verify(dev.Theme=="Violet" && tile.Model.Theme=="White","Independent collection themes");
            string doc=Path.Combine(testdir,"Project notes.txt");
            File.WriteAllText(doc,"AppNest file test");
            host.Panel.AddPaths(new[]{doc,testdir,doc});Pump(300);
            Verify(dev.Pins.Count==4 && dev.Pins[2].Name=="Project notes.txt" && Shell.Exists(dev.Pins[3]) &&
                Shell.FileAction(dev.Pins[2]).UseShellExecute && Shell.FileAction(dev.Pins[2]).FileName==doc,"Documents and folders pinned and delegated to Windows");
            var restored=store.Read().Folders[1];
            Verify(restored.Pins[2].Target==doc&&restored.Pins[3].Target==testdir && restored.Theme=="Violet","File and folder paths survive a layout reload");
            host.Panel.Edit(dev.Pins[2]);Press("Move to collection");Press("Move to Favorites");
            Verify(host.Panel.Tile==tile && dev.Pins.Count==3 && tile.Model.Pins.Last().Target==doc && File.Exists(doc),"Moving a file shortcut preserves original file");
            Press("Switch collection");Snap(host.Panel,"collections");Press("Open Editing");
            Verify(host.Panel.Tile.Model==dev,"Collection switcher opens selected tile");
            host.Panel.Edit(dev.Pins[2]);Press("Move to collection");Press("New collection");Press("Productivity");Press("Create collection");
            Verify(host.Tiles.Count==3 && host.Panel.Tile.Model.Pins.Single().Target==testdir && dev.Pins.Count==2,"Move shortcut to newly created collection");
            Press("Collection options");Press("Delete collection");Press("Delete collection");
            host.Open(host.Tiles[1]);Pump(300);
            Press("Probe");Pump(700);
            Verify(Probes()==initial+3&&host.Panel==null,"Button opens app once and dismisses panel");
            host.Open(host.Tiles[1]);Pump(350);Press("Collection options");Press("Delete collection");Press("Delete collection");
            Verify(host.Tiles.Count==1 && File.Exists(link)&&File.Exists(path),"Deleting a folder leaves original files alone");
            host.Restore(true);Pump(400);Verify(host.Panel!=null&&host.Panel.IsVisible,"Tray restore path");
            host.Panel.Run(new Pin{Name="Unavailable",Target=Path.Combine(dir,"DoesNotExist.exe")});Pump(100);
            Verify(Find("Choose another item")!=null,"Moved target recovery screen");Snap(host.Panel,"error");
            host.HidePanel();host.Clean();
            Console.WriteLine("All checks passed.");
        }
        [STAThread]public static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e){Console.Error.WriteLine(e.Exception);e.Handled=true;Environment.Exit(2);};
            try{Test();app.Shutdown();return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
