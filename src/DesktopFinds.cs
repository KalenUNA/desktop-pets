using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DeskTrio {
    sealed class DesktopFind {
        public Point Pixel;
        public int IconPixels;
        public RectangleF[] Silhouette;
        public static RectangleF[] OpaqueRuns(Bitmap icon){
            var runs=new List<RectangleF>();
            for(int y=0;y<icon.Height;y++){
                int start=-1;
                for(int x=0;x<=icon.Width;x++){
                    bool solid=x<icon.Width&&icon.GetPixel(x,y).A>=96;
                    if(solid&&start<0)start=x;
                    if(!solid&&start>=0){
                        runs.Add(new RectangleF((float)start/icon.Width,(float)y/icon.Height,
                            (float)(x-start)/icon.Width,1f/icon.Height));start=-1;
                    }
                }
            }
            return runs.ToArray();
        }
        public static DesktopFind FindBed(Rectangle area,Point? saved,int seed){
            var choices=Scan(area,true).FindAll(x=>x.Uncovered());
            if(saved.HasValue)choices.Sort((a,b)=>Distance(a.Pixel,saved.Value).CompareTo(Distance(b.Pixel,saved.Value)));
            var rng=new Random(seed);
            while(choices.Count>0){
                int i=saved.HasValue?0:rng.Next(choices.Count);var c=choices[i];choices.RemoveAt(i);
                using(var icon=NestIcon.ShellBitmap(c.PathName)){
                    if(icon==null)continue;
                    c.Silhouette=OpaqueRuns(icon);
                    if(c.Silhouette.Length>0)return c;
                }
            }
            return null;
        }
        static double Distance(Point a,Point b){double x=a.X-b.X,y=a.Y-b.Y;return x*x+y*y;}
        public string PathName;
        public IntPtr View;
        public NestIcon Material;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]static extern bool IsChild(IntPtr parent,IntPtr child);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        public bool Uncovered(){
            IntPtr hit=WindowFromPoint(Pixel);
            return View!=IntPtr.Zero&&(hit==View||IsChild(View,hit));
        }
        static IntPtr DesktopList(){
            IntPtr view=FindWindowEx(FindWindow("Progman",null),IntPtr.Zero,"SHELLDLL_DefView",null);
            IntPtr worker=IntPtr.Zero;
            while(view==IntPtr.Zero&&(worker=FindWindowEx(IntPtr.Zero,worker,"WorkerW",null))!=IntPtr.Zero)
                view=FindWindowEx(worker,IntPtr.Zero,"SHELLDLL_DefView",null);
            return view==IntPtr.Zero?IntPtr.Zero:FindWindowEx(view,IntPtr.Zero,"SysListView32",null);
        }
        static void AddName(Dictionary<string,string> paths,string name,string path){
            string previous;
            if(!paths.TryGetValue(name,out previous))paths.Add(name,path);
            else if(!string.Equals(previous,path,StringComparison.OrdinalIgnoreCase))paths[name]=null;
        }
        static Dictionary<string,string> DesktopPaths(){
            var exact=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var special in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory}){
                string root=Environment.GetFolderPath(special);
                if(string.IsNullOrEmpty(root))continue;
                try{
                    foreach(string entry in Directory.EnumerateFileSystemEntries(root)){
                        string name=Path.GetFileName(entry);
                        AddName(exact,name,entry);
                        if(Path.HasExtension(name))AddName(aliases,Path.GetFileNameWithoutExtension(name),entry);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            foreach(var alias in aliases)if(!exact.ContainsKey(alias.Key))exact.Add(alias.Key,alias.Value);
            return exact;
        }
        public static List<DesktopFind> Scan(Rectangle area,bool forBed=false){
            var result=new List<DesktopFind>();
            IntPtr list=DesktopList();
            if(list==IntPtr.Zero||!IsWindowVisible(list))return result;
            var paths=DesktopPaths();
            object setting=forBed?Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Bags\1\Desktop","IconSize",48):48;
            int configured=setting is int?Math.Max(16,Math.Min(256,(int)setting)):48;
            try{
                var cache=new CacheRequest();cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.BoundingRectangleProperty);
                using(cache.Activate()){
                    var icons=AutomationElement.FromHandle(list).FindAll(TreeScope.Children,
                        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
                    foreach(AutomationElement icon in icons){
                        var box=icon.Cached.BoundingRectangle;
                        string path,name=icon.Cached.Name;
                        if(box.IsEmpty||box.Width<4||box.Height<4||string.IsNullOrEmpty(name)||
                           !paths.TryGetValue(name,out path)||path==null)continue;
                        int side=(int)Math.Min(configured,Math.Min(box.Width,box.Height));
                        var pt=new Point((int)(box.Left+box.Width*.5),(int)(box.Top+2+side*.5));
                        var image=forBed?icon.FindFirst(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Image)):null;
                        if(image!=null){
                            var rect=image.Current.BoundingRectangle;
                            if(!rect.IsEmpty&&rect.Width>=8&&rect.Height>=8){
                                side=(int)Math.Min(rect.Width,rect.Height);pt=new Point((int)(rect.X+rect.Width/2),(int)(rect.Y+rect.Height/2));
                            }
                        }
                        if(!forBed)pt=new Point((int)(box.Left+box.Width*.5),(int)(box.Top+Math.Min(box.Height*.38,box.Width*.4)));
                        if(area.Contains(pt))result.Add(new DesktopFind{Pixel=pt,IconPixels=side,PathName=path,View=list});
                    }
                }
            }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}catch(UnauthorizedAccessException){}
            return result;
        }
        // A shortcut to a folder is a doorway; an application shortcut supplies its own shell icon.
        static string CollectionPath(string source){
            if(!string.Equals(Path.GetExtension(source),".lnk",StringComparison.OrdinalIgnoreCase))return source;
            object shell=null,shortcut=null;
            try{
                var type=Type.GetTypeFromProgID("WScript.Shell");
                if(type==null)return source;
                shell=Activator.CreateInstance(type);
                shortcut=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{source});
                string target=(string)shortcut.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,shortcut,null);
                if(!string.IsNullOrEmpty(target)&&Directory.Exists(target))return target;
            }catch(COMException){}catch(TargetInvocationException){}finally{
                if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.ReleaseComObject(shortcut);
                if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
            }
            return source;
        }
        // Reservoir sampling avoids privileging the first filenames or storing a whole directory.
        internal static NestIcon PickIcon(string source,Random rng,HashSet<string> recent){
            try{
                var attributes=File.GetAttributes(source);
                if(!NestIcon.IsAvailable(attributes))return null;
                if((attributes&FileAttributes.Directory)==0)return NestIcon.Read(source);
                const int sampleSize=24;
                var sample=new List<string>(sampleSize);int visited=0;
                foreach(string entry in Directory.EnumerateFileSystemEntries(source)){
                    if(visited>=4096)break;
                    int idx=rng.Next(++visited);
                    if(sample.Count<sampleSize)sample.Add(entry);
                    else if(idx<sampleSize)sample[idx]=entry;
                }
                for(int i=sample.Count-1;i>0;i--){
                    int j=rng.Next(i+1);string swap=sample[i];sample[i]=sample[j];sample[j]=swap;
                }
                // Sometimes take the folder itself, and use it when there are no usable contents.
                sample.Insert(rng.Next(3)==0?0:sample.Count,source);
                NestIcon repeat=null;
                foreach(string path in sample){
                    NestIcon icon=NestIcon.Read(path);
                    if(icon==null)continue;
                    if(!recent.Contains(icon.Key)){
                        if(repeat!=null)repeat.Dispose();
                        return icon;
                    }
                    if(repeat==null)repeat=icon;
                    else icon.Dispose();
                }
                return repeat;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return null;
        }
        [StructLayout(LayoutKind.Sequential)]struct WinRect{public int L,T,R,B;}
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out WinRect r);
        static void OpenFolders(Rectangle area,List<DesktopFind> found){
            object shell=null,windows=null;
            try{
                var type=Type.GetTypeFromProgID("Shell.Application");if(type==null)return;
                shell=Activator.CreateInstance(type);
                windows=type.InvokeMember("Windows",BindingFlags.InvokeMethod,null,shell,null);
                var collection=windows.GetType();
                int count=Convert.ToInt32(collection.InvokeMember("Count",BindingFlags.GetProperty,null,windows,null));
                for(int i=0;i<count;i++){
                    object window=null;
                    try{
                        window=collection.InvokeMember("Item",BindingFlags.InvokeMethod,null,windows,new object[]{i});
                        if(window==null)continue;
                        var w=window.GetType();
                        string url=w.InvokeMember("LocationURL",BindingFlags.GetProperty,null,window,null) as string;
                        Uri uri;if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||!uri.IsFile||uri.IsUnc||!Directory.Exists(uri.LocalPath))continue;
                        IntPtr hwnd=new IntPtr(Convert.ToInt64(w.InvokeMember("HWND",BindingFlags.GetProperty,null,window,null)));
                        WinRect r;if(!IsWindowVisible(hwnd)||!GetWindowRect(hwnd,out r))continue;
                        var rect=Rectangle.Intersect(area,Rectangle.FromLTRB(r.L,r.T,r.R,r.B));
                        if(rect.Width<110||rect.Height<120)continue;
                        var candidate=new DesktopFind{Pixel=new Point(rect.Left+rect.Width*2/3,rect.Top+rect.Height/2),View=hwnd,PathName=uri.LocalPath};
                        if(candidate.Uncovered())found.Add(candidate);
                    }catch(TargetInvocationException){}catch(COMException){}finally{if(window!=null&&Marshal.IsComObject(window))Marshal.ReleaseComObject(window);}
                }
            }catch(TargetInvocationException){}catch(COMException){}finally{
                if(windows!=null&&Marshal.IsComObject(windows))Marshal.ReleaseComObject(windows);
                if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
            }
        }
        public static DesktopFind Choose(Rectangle area,Point? previous,HashSet<string> recent,int seed){
            var rng=new Random(seed);var candidates=new List<DesktopFind>();
            foreach(var icon in Scan(area)){
                if(!icon.Uncovered())continue;
                icon.PathName=CollectionPath(icon.PathName);
                candidates.Add(icon);
            }
            OpenFolders(area,candidates);
            if(candidates.Count==0)return null;
            if(previous.HasValue&&candidates.Exists(c=>c.Pixel!=previous.Value))candidates.RemoveAll(c=>c.Pixel==previous.Value);
            int attempts=Math.Min(6,candidates.Count);
            for(int i=0;i<attempts;i++){
                int pick=rng.Next(candidates.Count);var source=candidates[pick];
                candidates.RemoveAt(pick);
                source.Material=PickIcon(source.PathName,rng,recent);
                if(source.Material!=null)return source;
            }
            return null;
        }
    }
}
