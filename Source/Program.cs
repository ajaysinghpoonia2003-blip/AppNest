using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Reflection;
using Forms=System.Windows.Forms;
[assembly: AssemblyTitle("AppNest")]
[assembly: AssemblyDescription("Glass app folders for Windows")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyProduct("AppNest")]

namespace AppNest {
    public sealed class Folder {
        public string Name {get;set;}
        public double X {get;set;}
        public double Y {get;set;}
        public List<Pin> Pins {get;set;}
        public string Theme {get;set;}
        public bool GlassIcons {get;set;}
        public int IconSize {get;set;}
        public int DrawerWidth {get;set;}
        public int DrawerHeight {get;set;}
        public int VisibleRows {get;set;}
        public int TileSize {get;set;}
        public Folder(){Pins=new List<Pin>();GlassIcons=true;DefaultSizes();}
        public void DefaultSizes(){IconSize=56;DrawerWidth=436;VisibleRows=0;TileSize=84;DrawerHeight=0;}
        internal void Normalize(bool wasLight){
            if(!Palette.Names.Contains(Theme))Theme=wasLight?"White":"Midnight";
            if(IconSize<32||IconSize>96)IconSize=56;
            if(DrawerWidth<320||DrawerWidth>980)DrawerWidth=436;
            if(DrawerHeight<180||DrawerHeight>1200)DrawerHeight=0;
            if(!Sizes.Tiles.Contains(TileSize))TileSize=84;
            if(VisibleRows<0||VisibleRows>6)VisibleRows=0;
        }
        public bool Add(Pin pin){
            if(pin==null || !Shell.Valid(pin.Target) || Pins.Any(p=>p.Same(pin)))return false;
            Pins.Add(pin.Copy());return true;
        }
        public void Move(int from,int to) {
            if(from<0||from>=Pins.Count||to<0||to>=Pins.Count||from==to)return;
            var p=Pins[from];Pins.RemoveAt(from);Pins.Insert(to,p);
        }
    }
    public sealed class Layout {
        public List<Folder> Folders {get;set;}
        public bool Light {get;set;}
        public bool OnTop {get;set;}
        public int Blur {get;set;}
        public Layout(){Folders=new List<Folder>();}
    }
    internal sealed class Store {
        readonly string file;
        public Store(string dir) {file=Path.Combine(dir,"folders.json");}
        public Layout Read() {
            if(!File.Exists(file) && !File.Exists(file+".bak")) return new Layout();
            foreach(string path in new[]{file,file+".bak"}) {
                if(!File.Exists(path))continue;
                try {
                    var state=new JavaScriptSerializer().Deserialize<Layout>(File.ReadAllText(path));
                    if(state==null||state.Folders==null)continue;
                    state.Folders.RemoveAll(f=>f==null || String.IsNullOrWhiteSpace(f.Name));
                    foreach(var f in state.Folders) {
                        f.Normalize(state.Light);
                        if(f.Pins==null)f.Pins=new List<Pin>();
                        f.Pins.RemoveAll(p=>p==null || !Shell.Valid(p.Target) || String.IsNullOrWhiteSpace(p.Name));
                    }
                    return state;
                } catch(Exception) {}
            }
            throw new IOException("AppNest couldn't read your saved folders. Your files were left in "+Path.GetDirectoryName(file)+".");
        }
        public void Write(Layout state) {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temp,new JavaScriptSerializer().Serialize(state));
                if(File.Exists(file)) File.Replace(temp,file,file+".bak",true);
                else File.Move(temp,file);
            } finally {if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal sealed class Host {
        public Layout State;
        public Catalog Apps=new Catalog();
        public List<Tile> Tiles=new List<Tile>();
        public PanelWindow Panel;
        readonly Store store;
        Forms.NotifyIcon tray;
        System.Drawing.Icon icon;
        bool warned;
        public Host(Store storage){
            store=storage;State=store.Read();
            if(State.Blur<0||State.Blur>2) State.Blur=0;
            Glass.Blur=State.Blur;
        }
        public void Start(bool withTray) {
            // For these small transparent panels, use WPF's software compositor.
            // This avoids keeping a D3D device and its surfaces resident at idle.
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var h=new HwndSource(new HwndSourceParameters("AppNest DPI"){Width=0,Height=0,WindowStyle=0});
            Glass.Dpi=h.CompositionTarget.TransformToDevice.M11;h.Dispose();
            Glass.LoadWallpaper();
            bool first=State.Folders.Count==0;
            if(first) {
                var f=Place("Favorites");f.Pins=Shell.Starter();State.Folders.Add(f);Save();
            }
            if(withTray) SetupTray();
            foreach(var folder in State.Folders) ShowTile(folder);
            if(first) Open(Tiles[0]);
        }
        public Folder Place(string name) {
            var area=SystemParameters.WorkArea;
            var next=new Folder{Name=name,Theme=State.Folders.Count>0?State.Folders[0].Theme:"Grey"};
            double start=area.Right-156;next.X=start;next.Y=area.Top+50;
            for(double x=start;x>=area.Left;x-=128)
                for(double y=area.Top+50;y+128<area.Bottom;y+=44)
                    if(!State.Folders.Any(f=>x<f.X+Math.Max(120,f.TileSize+36)&&x+120>f.X&&y<f.Y+f.TileSize+44&&y+128>f.Y))
                        {next.X=x;next.Y=y;return next;}
            return next;
        }
        void ShowTile(Folder folder) {
            var tile=new Tile(this,folder);Tiles.Add(tile);tile.Show();
        }
        public void New(string name,Pin initial=null) {
            HidePanel();var folder=Place(name);
            if(initial!=null)folder.Add(initial);
            State.Folders.Add(folder); Save();ShowTile(folder);Open(Tiles.Last());
        }
        public void Delete(Tile t) {
            HidePanel();Tiles.Remove(t);State.Folders.Remove(t.Model); t.Close();
            if(Tiles.Count==0) {
                var f=Place("Favorites");State.Folders.Add(f);ShowTile(f);
            }
            Save();
        }
        public void Open(Tile t) {
            HidePanel();
            if(t.WindowState==WindowState.Minimized)t.WindowState=WindowState.Normal;
            Panel=new PanelWindow(this,t);
            Panel.Show();Panel.Activate();Panel.AnimateIn();
        }
        public void HidePanel(){
            if(Panel==null)return;
            var old=Panel;Panel=null;old.Close();
        }
        public void Save(){
            try{store.Write(State);warned=false;}
            catch(Exception e){if(!warned){
                warned=true;MessageBox.Show("Your changes are available for this session, but could not be saved.\n\n"+e.Message,"AppNest",MessageBoxButton.OK,MessageBoxImage.Warning);}}
        }
        public void Restore(bool expand) {
            HidePanel();
            foreach(var t in Tiles){
                t.BeginAnimation(UIElement.OpacityProperty,null);t.Opacity=1;
                t.Constrain(); t.WindowState=WindowState.Normal;
                if(!t.IsVisible)t.Show();
                t.Topmost=true; t.Topmost=State.OnTop; t.Activate();
            }
            if(expand && Tiles.Count>0)Open(Tiles[0]);
        }
        public void Refresh() {
            if(Glass.Blur!=State.Blur){Glass.Blur=State.Blur;Glass.LoadWallpaper();}
            foreach(var t in Tiles){t.Topmost=State.OnTop;t.Draw();}
            Save();
        }
        void SetupTray() {
            tray=new Forms.NotifyIcon();
            icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray.Icon=icon;tray.Text="AppNest  •  Show collections";
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Show collections",null,delegate{Restore(false);});
            menu.Items.Add("New collection…",null,delegate{Open(Tiles[0]); Panel.NameScreen(null,true);});
            menu.Items.Add("Refresh glass",null,delegate{HidePanel();Glass.LoadWallpaper();Refresh();});
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit AppNest",null,delegate{Application.Current.Shutdown();});
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left)Restore(false);};
            tray.Visible=true;
        }
        public void Clean(){
            if(tray!=null){tray.Visible=false;tray.Dispose();} if(icon!=null)icon.Dispose();
        }
    }
    static class Program {
        [STAThread] static void Main() {
            try {
                bool owner;
                string key=@"Local\AppNest_1_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,key,out owner)){
                    if(!owner){wake.Set();return;}
                    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var data=new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AppNest"));
                    var host=new Host(data);
                    var reg=ThreadPool.RegisterWaitForSingleObject(wake,delegate(object o,bool timeout){
                        app.Dispatcher.BeginInvoke(new Action(delegate{host.Restore(true);}));
                    },null,Timeout.Infinite,false);
                    app.Startup+=delegate{host.Start(true);};
                    app.Exit+=delegate{reg.Unregister(null);host.Clean();};
                    app.Run();
                }
            } catch(Exception e) {
                MessageBox.Show(e.GetBaseException().Message,"AppNest couldn't open",MessageBoxButton.OK,MessageBoxImage.Error);
            }
        }
    }
}
