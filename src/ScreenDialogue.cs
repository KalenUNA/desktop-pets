using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeskTrio {
    sealed class ScreenDialogueFrame {
        internal readonly string Image;
        internal readonly int[] Colors;
        internal readonly bool RecentInput;

        internal ScreenDialogueFrame(string image,int[] colors,bool recentInput){
            Image=image;Colors=colors;RecentInput=recentInput;
        }

        internal ScreenDialogueFrame WithRecentInput(bool recent){
            return recent==RecentInput?this:new ScreenDialogueFrame(Image,Colors,recent);
        }
        internal bool ChangedFrom(ScreenDialogueFrame previous){
            return previous==null||HasMeaningfulChange(Colors,previous.Colors,RecentInput);
        }
        internal static bool HasMeaningfulChange(int[] colors,int[] baseline,bool recentInput=false){
            if(Object.ReferenceEquals(colors,baseline))return false;
            if(colors.Length!=baseline.Length)return true;
            int changed=0;
            for(int i=0;i<colors.Length;i++){
                int a=colors[i],b=baseline[i];
                int delta=Math.Abs((a>>16&255)-(b>>16&255))
                    +Math.Abs((a>>8&255)-(b>>8&255))+Math.Abs((a&255)-(b&255));
                if(delta>=85)changed++;
            }
            int divisor=recentInput?150:20;
            return changed>=(colors.Length+divisor-1)/divisor;
        }
    }

    sealed class ScreenDialogueWindow {
        [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)]struct LastInput{public uint Size,Time;}
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr window,StringBuilder text,int length);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect bounds);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out Rect bounds,int size);
        [DllImport("gdi32.dll")]static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,
            int sx,int sy,int sw,int sh,uint operation);
        [DllImport("gdi32.dll")]static extern int SetStretchBltMode(IntPtr dc,int mode);
        static readonly uint ownPid=CurrentPid();
        static readonly string[] protectedTitles={"api key","api 密钥","password","passwords","密码","登录",
            "sign in","credential","结算","payment","billing","recovery code","recovery phrase","windows security"};
        static uint CurrentPid(){using(var p=Process.GetCurrentProcess())return (uint)p.Id;}

        internal readonly IntPtr Handle;
        internal readonly uint Pid;
        internal readonly string App;
        internal readonly string Title;
        ScreenDialogueWindow(IntPtr handle,uint pid,string app,string title){Handle=handle;Pid=pid;App=app;Title=title;}

        internal bool SameWindow(ScreenDialogueWindow other){return other!=null&&other.Handle==Handle&&other.Pid==Pid;}
        internal bool SameContent(ScreenDialogueWindow other){return SameWindow(other)&&String.Equals(other.Title,Title,StringComparison.Ordinal);}
        internal bool StillActive(){return Handle==GetForegroundWindow()&&!IsIconic(Handle)&&
            !Protected(App,Title)&&String.Equals(Title,ReadTitle(Handle),StringComparison.Ordinal);}

        internal static bool Protected(string app,string title){
            if(string.IsNullOrWhiteSpace(title))return true;
            if(string.Equals(app,"CredentialUIBroker",StringComparison.OrdinalIgnoreCase)
                ||string.Equals(app,"LogonUI",StringComparison.OrdinalIgnoreCase)
                ||string.Equals(app,"LockApp",StringComparison.OrdinalIgnoreCase))return true;
            foreach(string term in protectedTitles)
                if(title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)return true;
            return false;
        }

        static string ReadTitle(IntPtr handle){
            var title=new StringBuilder(180);
            GetWindowText(handle,title,title.Capacity);
            return title.ToString().Trim();
        }

        internal static ScreenDialogueWindow Current(){
            IntPtr handle=GetForegroundWindow();
            if(handle==IntPtr.Zero||IsIconic(handle))return null;
            uint pid;GetWindowThreadProcessId(handle,out pid);
            if(pid==0||pid==ownPid)return null;
            string title=ReadTitle(handle);
            if(Protected("",title))return null;
            try{
                using(var process=Process.GetProcessById((int)pid)){
                    string app=process.ProcessName;
                    return Protected(app,title)?null:new ScreenDialogueWindow(handle,pid,app,title);
                }
            }catch(ArgumentException){return null;}
            catch(InvalidOperationException){return null;}
            catch(System.ComponentModel.Win32Exception){return null;}
        }

        internal bool TryCenter(out Point center){
            Rect bounds;
            if(GetWindowRect(Handle,out bounds)){
                center=new Point(bounds.Left+(bounds.Right-bounds.Left)/2,bounds.Top+(bounds.Bottom-bounds.Top)/2);
                return true;
            }
            center=Point.Empty;
            return false;
        }

        internal ScreenDialogueFrame Capture(ScreenDialogueFrame reusable){
            if(!StillActive())return null;
            Rect bounds;
            if(DwmGetWindowAttribute(Handle,9,out bounds,Marshal.SizeOf(typeof(Rect)))!=0&&!GetWindowRect(Handle,out bounds))return null;
            var area=Rectangle.Intersect(Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom),SystemInformation.VirtualScreen);
            if(area.Width<80||area.Height<60)return null;
            double scale=Math.Min(1,960.0/Math.Max(area.Width,area.Height));
            using(var frame=new Bitmap((int)(area.Width*scale),(int)(area.Height*scale),PixelFormat.Format24bppRgb)){
                IntPtr screen=GetDC(IntPtr.Zero);
                if(screen==IntPtr.Zero)return null;
                try{
                    using(var graphics=Graphics.FromImage(frame)){
                        IntPtr target=graphics.GetHdc();
                        try{
                            SetStretchBltMode(target,3);
                            if(!StretchBlt(target,0,0,frame.Width,frame.Height,screen,area.X,area.Y,area.Width,area.Height,0x00cc0020))return null;
                        }finally{graphics.ReleaseHdc(target);}
                    }
                }finally{ReleaseDC(IntPtr.Zero,screen);}
                if(!StillActive())return null;
                const int cols=30,rows=20;
                int[] colors=new int[cols*rows];
                for(int y=0;y<rows;y++)
                    for(int x=0;x<cols;x++)
                        colors[y*cols+x]=frame.GetPixel((2*x+1)*frame.Width/(2*cols),(2*y+1)*frame.Height/(2*rows)).ToArgb();
                var input=new LastInput{Size=(uint)Marshal.SizeOf(typeof(LastInput))};
                bool recent=GetLastInputInfo(ref input)&&unchecked((uint)Environment.TickCount-input.Time)<6500;
                // Keep the fingerprint paired with the frame that was actually encoded.
                if(reusable!=null&&!ScreenDialogueFrame.HasMeaningfulChange(colors,reusable.Colors,recent))
                    return reusable.WithRecentInput(recent);
                using(var jpeg=new MemoryStream()){
                    frame.Save(jpeg,ImageFormat.Jpeg);
                    return new ScreenDialogueFrame(Convert.ToBase64String(jpeg.ToArray()),colors,recent);
                }
            }
        }
    }
}
