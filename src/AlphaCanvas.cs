using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskTrio {
    sealed class AlphaCanvas:IDisposable {
        [StructLayout(LayoutKind.Sequential)]struct DibInfo {
            public int Size,Width,Height;public ushort Planes,Bits;public int Compression,ImageSize,X,Y,Used,Important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend {public byte Operation,Flags,Opacity,Alpha;}
        [DllImport("gdi32.dll",SetLastError=true)]static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll",SetLastError=true)]static extern IntPtr CreateDIBSection(IntPtr dc,ref DibInfo info,uint usage,out IntPtr pixels,IntPtr section,uint offset);
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point at,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
        IntPtr dc,dib,previous;public Bitmap Surface;
        public Graphics Graphics;
        public void Ensure(Size size){
            if(Surface!=null&&Surface.Size==size)return;
            Dispose();
            dc=CreateCompatibleDC(IntPtr.Zero);
            var info=new DibInfo{Size=40,Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
            IntPtr pixels;dib=CreateDIBSection(dc,ref info,0,out pixels,IntPtr.Zero,0);
            if(dc==IntPtr.Zero||dib==IntPtr.Zero)throw new Win32Exception();
            previous=SelectObject(dc,dib);
            Surface=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,pixels);
            Graphics=System.Drawing.Graphics.FromImage(Surface);
        }
        public void Present(IntPtr handle,Rectangle bounds){
            Size size=bounds.Size;
            Point at=bounds.Location,origin=Point.Empty;Blend blend=new Blend{Opacity=255,Alpha=1};
            if(!UpdateLayeredWindow(handle,IntPtr.Zero,ref at,ref size,dc,ref origin,0,ref blend,2))throw new Win32Exception();
        }
        public void Dispose(){
            if(Graphics!=null){Graphics.Dispose();Graphics=null;}if(Surface!=null){Surface.Dispose();Surface=null;}
            if(previous!=IntPtr.Zero)SelectObject(dc,previous);if(dib!=IntPtr.Zero)DeleteObject(dib);if(dc!=IntPtr.Zero)DeleteDC(dc);
            previous=dib=dc=IntPtr.Zero;
        }
    }
}
