using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;

namespace AppNest {
    public sealed class Pin {
        public string Name {get;set;}
        public string Target {get;set;}
        public bool Same(Pin p) { return p!=null && String.Equals(Target,p.Target,StringComparison.OrdinalIgnoreCase); }
        public Pin Copy() {return new Pin{Name=Name,Target=Target};}
    }
    internal static class Shell {
        const string Prefix = @"shell:AppsFolder\";
        [StructLayout(LayoutKind.Sequential)] struct Size {public int cx,cy;}
        [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ImageFactory {
            [PreserveSig] int GetImage(Size size, uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll", CharSet=CharSet.Unicode,PreserveSig=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid id,[MarshalAs(UnmanagedType.Interface)] out ImageFactory item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr ILCreateFromPathW(string name);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr pidl);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ExecInfo {
            public int cbSize, fMask; public IntPtr hwnd; public string verb,file,parameters,directory;
            public int show; public IntPtr instance,pidl; public string className;
            public IntPtr classKey; public uint hotkey; public IntPtr icon,process;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool ShellExecuteExW(ref ExecInfo info);
        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationActivationManager {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint pid);
        }
        static void LaunchPackaged(string id) {
            var type=Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"));
            var launcher=(IApplicationActivationManager)Activator.CreateInstance(type);
            try {
                uint pid;
                int hr=launcher.ActivateApplication(id,null,2,out pid);
                if(hr<0) Marshal.ThrowExceptionForHR(hr);
            } finally {Marshal.ReleaseComObject(launcher);}
        }

        public static bool FilePin(string path) {
            return !String.IsNullOrWhiteSpace(path) && path.Length>=3 && Char.IsLetter(path[0]) && path[1]==':' && path[2]=='\\'
                && path.IndexOf(':',2)<0 && path.IndexOfAny(Path.GetInvalidPathChars())<0;
        }
        public static bool IsDocument(Pin p) {
            return FilePin(p.Target) && !p.Target.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)
                && !p.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
        }
        public static bool Valid(string target) {
            return FilePin(target) || (!String.IsNullOrEmpty(target) && target.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)
                && target.Length>Prefix.Length && target.IndexOfAny(new[]{'"','\0','\r','\n'})<0);
        }
        public static Pin FromFile(string path) {
            if(!FilePin(path) || (!File.Exists(path)&&!Directory.Exists(path))) return null;
            var p=new Pin{Target=Path.GetFullPath(path)};
            if(p.Target.Length>3)p.Target=p.Target.TrimEnd('\\');
            p.Name=IsDocument(p)?Path.GetFileName(p.Target):Path.GetFileNameWithoutExtension(p.Target);
            if(String.IsNullOrWhiteSpace(p.Name))p.Name=p.Target;
            return p;
        }
        public static Pin App(string label,string id) {return new Pin{Name=label,Target=Prefix+id};}
        public static List<Pin> Starter() {
            var pins = new[] {
                App("File Explorer","Microsoft.Windows.Explorer"),
                App("Edge","MSEdge"),
                App("Notepad","Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"),
                App("Calculator","Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
                App("Paint","Microsoft.Paint_8wekyb3d8bbwe!App"),
                App("Snipping Tool","Microsoft.ScreenSketch_8wekyb3d8bbwe!App"),
                App("Terminal","Microsoft.WindowsTerminal_8wekyb3d8bbwe!App"),
                App("Settings","windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel")
            };
            return pins.Where(p=>Exists(p)).ToList();
        }
        public static bool Exists(Pin pin) {
            if(!Valid(pin.Target)) return false;
            if(FilePin(pin.Target)) return File.Exists(pin.Target)||Directory.Exists(pin.Target);
            var id=ILCreateFromPathW(pin.Target);
            if(id==IntPtr.Zero) return false;
            ILFree(id); return true;
        }
        internal static ProcessStartInfo FileAction(Pin pin) {
            if(!FilePin(pin.Target)||!Exists(pin))throw new FileNotFoundException("The file or shortcut has moved.");
            var info=new ProcessStartInfo(pin.Target){UseShellExecute=true};
            if(pin.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                info.WorkingDirectory=Path.GetDirectoryName(pin.Target);
            return info;
        }
        public static void Launch(Pin pin) {
            if(!Valid(pin.Target)) throw new InvalidOperationException("Unsupported shortcut.");
            if(FilePin(pin.Target)) {
                using(var p=Process.Start(FileAction(pin))){} return;
            }
            if(pin.Target.Contains("!")) {
                LaunchPackaged(pin.Target.Substring(Prefix.Length));return;
            }
            var pidl=ILCreateFromPathW(pin.Target);
            if(pidl==IntPtr.Zero) throw new FileNotFoundException("Windows could not find this app.");
            try {
                var exec=new ExecInfo {cbSize=Marshal.SizeOf(typeof(ExecInfo)), fMask=0x0000000C|0x00000400, show=1, pidl=pidl};
                if(!ShellExecuteExW(ref exec)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            } finally { ILFree(pidl); }
        }
        static object Dispatch(object source,string name,params object[] args) {
            return source.GetType().InvokeMember(name,BindingFlags.InvokeMethod|BindingFlags.GetProperty,null,source,args);
        }
        static void Release(object value){if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
        public static List<Pin> Installed() {
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list=new List<Pin>();
            object shell=null,folder=null,items=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                folder=Dispatch(shell,"NameSpace","shell:AppsFolder");
                items=Dispatch(folder,"Items");
                int total=Convert.ToInt32(Dispatch(items,"Count"));
                for(int index=0;index<total;index++) {
                    object item=null;
                    try {
                        item=Dispatch(items,"Item",index);
                        string name=Dispatch(item,"Name") as string, key=Dispatch(item,"Path") as string;
                        if(String.IsNullOrWhiteSpace(name)||String.IsNullOrWhiteSpace(key)) continue;
                        var app=FilePin(key)?FromFile(key):App(name,key);
                        if(app!=null && Valid(app.Target) && seen.Add(app.Target)) {app.Name=name;list.Add(app);}
                    } catch {} finally { Release(item); }
                }
            } catch {} finally {Release(items);Release(folder);Release(shell);}
            if(list.Count==0) {
                foreach(var location in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}) {
                    try {
                        foreach(var path in Directory.EnumerateFiles(Environment.GetFolderPath(location),"*.lnk",SearchOption.AllDirectories)) {
                            var p=FromFile(path); if(p!=null && seen.Add(path)) list.Add(p);
                        }
                    } catch(IOException){} catch(UnauthorizedAccessException){}
                }
            }
            return list.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // Some versions of the Shell return the generic document icon for packaged apps.
        // Resolve their declared logo locally and prefer the unplated transparent asset.
        static BitmapSource PackageIcon(string id,int edge) {
            object shell=null,folder=null,app=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                folder=Dispatch(shell,"NameSpace","shell:AppsFolder");
                app=Dispatch(folder,"ParseName",id);
                if(app==null)return null;
                string root=Dispatch(app,"ExtendedProperty","System.AppUserModel.PackageInstallPath") as string;
                if(String.IsNullOrEmpty(root)||!Path.IsPathRooted(root)||root.StartsWith(@"\\"))return null;
                var xml=new XmlDocument{XmlResolver=null};
                using(var reader=XmlReader.Create(Path.Combine(root,"AppxManifest.xml"),
                    new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))xml.Load(reader);
                string key=id.Substring(id.LastIndexOf('!')+1);
                foreach(XmlElement item in xml.SelectNodes("//*[local-name()='Applications']/*[local-name()='Application']")) {
                    if(!key.Equals(item.GetAttribute("Id"),StringComparison.OrdinalIgnoreCase))continue;
                    var visuals=item.SelectSingleNode("*[local-name()='VisualElements']") as XmlElement;
                    if(visuals==null)continue;
                    string logo=visuals.GetAttribute("Square44x44Logo");
                    if(String.IsNullOrEmpty(logo))logo=visuals.GetAttribute("Square30x30Logo");
                    if(String.IsNullOrEmpty(logo))continue;
                    string path=Path.GetFullPath(Path.Combine(root,logo.Replace('/','\\').TrimStart('\\')));
                    if(!path.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))continue;
                    string prefix=Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path));
                    string ext=Path.GetExtension(path);
                    string[] sizes={".targetsize-256_altform-unplated",".targetsize-256_altform-lightunplated",
                        ".targetsize-256",".targetsize-128_altform-unplated",".targetsize-128",
                        ".targetsize-96_altform-unplated",".targetsize-96",".scale-400",".scale-200",
                        ".targetsize-80_altform-unplated",".targetsize-80",".targetsize-64_altform-unplated",
                        ".targetsize-64",".scale-150",".scale-125",".targetsize-48_altform-unplated",".scale-100",""};
                    if(edge<=96)sizes=new[]{".targetsize-64_altform-unplated",".targetsize-96_altform-unplated",".targetsize-64"}.Concat(sizes).ToArray();
                    foreach(string size in sizes) {
                        string file=prefix+size+ext;
                        if(!File.Exists(file))continue;
                        using(var stream=File.OpenRead(file)){
                            var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
                            img.StreamSource=stream;if(edge<256)img.DecodePixelWidth=edge;img.EndInit();img.Freeze();return img;
                        }
                    }
                }
            } catch(Exception){} finally {
                if(app!=null)Marshal.ReleaseComObject(app);
                if(folder!=null)Marshal.ReleaseComObject(folder);
                if(shell!=null)Marshal.ReleaseComObject(shell);
            }
            return null;
        }
        public static BitmapSource ReadIcon(string target,int edge=256) {
            if(target.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)&&target.Contains("!")){
                var asset=PackageIcon(target.Substring(Prefix.Length),edge);if(asset!=null)return asset;
            }
            Guid id=typeof(ImageFactory).GUID;
            IntPtr bmp=IntPtr.Zero;
            ImageFactory factory=null;
            try {
                if(SHCreateItemFromParsingName(target,IntPtr.Zero,ref id,out factory)==0 && factory!=null &&
                    factory.GetImage(new Size{cx=edge,cy=edge},edge==256?5u:4u,out bmp)==0 && bmp!=IntPtr.Zero) {
                    var original=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    // Keep the WIC format tag. Shell bitmaps on Windows 11 can contain
                    // straight BGRA, which must be premultiplied before filtering.
                    original.Freeze(); return original;
                }
            } catch{} finally {
                if(bmp!=IntPtr.Zero) DeleteObject(bmp);
                if(factory!=null) Marshal.ReleaseComObject(factory);
            }
            if(FilePin(target)) try {
                using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(target)) {
                    var img=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze(); return img;
                }
            } catch{}
            return null;
        }
    }

    // Keep Shell icon handlers and app discovery off the input thread.
    internal sealed class Catalog {
        readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        readonly BlockingCollection<Action> jobs=new BlockingCollection<Action>();
        readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,BitmapSource> previews=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
        readonly Queue<string> recent=new Queue<string>();
        readonly Queue<string> previewOrder=new Queue<string>();
        List<Pin> names;
        DateTime refreshed;
        int generation;
        internal int PreviewCount {get{return previews.Count;}}
        internal int CacheCount {get{return cache.Count;}}
        readonly Dictionary<string,List<Action<BitmapSource>>> pending=new Dictionary<string,List<Action<BitmapSource>>>(StringComparer.OrdinalIgnoreCase);
        public Catalog(){
            var thread=new Thread(delegate(){
                foreach(var work in jobs.GetConsumingEnumerable()) {
                    try {work();} catch(Exception ex){Trace.WriteLine(ex.Message);}
                }
            });
            thread.IsBackground=true; thread.SetApartmentState(ApartmentState.STA); thread.Start();
        }
        public void GetApps(Action<List<Pin>> ready) {
            if(names!=null && (DateTime.UtcNow-refreshed).TotalSeconds<60){ready(names);return;}
            jobs.Add(delegate{
                var apps=Shell.Installed(); dispatcher.BeginInvoke(new Action(delegate{
                    if(apps.Count>0){names=apps;refreshed=DateTime.UtcNow;}
                    ready(apps);
                }));
            });
        }
        public void EndPreview(){
            Interlocked.Increment(ref generation);
            previews.Clear();previewOrder.Clear();
            foreach(var key in pending.Keys.Where(k=>k.StartsWith("P:")).ToArray())pending.Remove(key);
        }
        public void Trim(){
            EndPreview();
            while(recent.Count>8)cache.Remove(recent.Dequeue());
        }
        public void Icon(Pin item,Action<BitmapSource> ready,bool preview=false) {
            string target=item.Target,key=(preview?"P:":"F:")+target;
            BitmapSource found;
            var store=preview?previews:cache;
            var order=preview?previewOrder:recent;
            if(store.TryGetValue(target,out found)) { ready(found); return; }
            if(pending.ContainsKey(key)){pending[key].Add(ready);return;}
            pending[key]=new List<Action<BitmapSource>>{ready};
            int ticket=generation;
            jobs.Add(delegate{
                if(preview&&ticket!=Volatile.Read(ref generation))return;
                var icon=Shell.ReadIcon(target,preview?64:256);
                dispatcher.BeginInvoke(new Action(delegate{
                    if(preview&&ticket!=generation)return;
                    while(order.Count>=(preview?24:16))store.Remove(order.Dequeue());
                    store[target]=icon;order.Enqueue(target);
                    var callbacks=pending[key]; pending.Remove(key);
                    foreach(var action in callbacks) action(icon);
                }));
            });
        }
    }
}
