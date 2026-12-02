using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeskTrio {
    // A shell icon snapshot owns no file handle. Only icons actually drawn acquire a bitmap.
    sealed class NestIcon:IDisposable {
        public const int Side=16,ByteCount=Side*Side*4;
        readonly byte[] pixels;
        public readonly string Key;
        Bitmap image;
        NestIcon(byte[] data){
            pixels=data;
            using(var hash=SHA256.Create())Key=Convert.ToBase64String(hash.ComputeHash(pixels));
        }
        public void WriteTo(BinaryWriter writer){writer.Write(pixels);}
        public static NestIcon ReadFrom(BinaryReader reader){
            byte[] data=reader.ReadBytes(ByteCount);
            if(data.Length!=ByteCount)throw new EndOfStreamException();
            return new NestIcon(data);
        }
        public Bitmap Image{
            get{
                if(image==null){
                    image=new Bitmap(Side,Side,PixelFormat.Format32bppArgb);
                    var data=image.LockBits(new Rectangle(0,0,Side,Side),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                    // The desktop overlay uses a color key. Fractional alpha would mix with its magenta background.
                    // Keep the original RGBA bytes for persistence and identity.
                    var display=(byte[])pixels.Clone();
                    for(int i=3;i<display.Length;i+=4)display[i]=display[i]<128?(byte)0:(byte)255;
                    try{Marshal.Copy(display,0,data.Scan0,ByteCount);}finally{image.UnlockBits(data);}
                }
                return image;
            }
        }
        public void ReleaseImage(){if(image!=null){image.Dispose();image=null;}}
        public void Dispose(){ReleaseImage();}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ShellInfo{
            public IntPtr Icon;public int Index;public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string TypeName;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path,uint attributes,out ShellInfo info,uint size,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        static NestIcon Snapshot(Icon source){
            using(var original=source.ToBitmap())return SnapshotImage(original);
        }
        static NestIcon SnapshotImage(Image original){
            using(var small=new Bitmap(Side,Side,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(small)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    double scale=Math.Min((double)Side/original.Width,(double)Side/original.Height);
                    int w=Math.Max(1,(int)Math.Round(original.Width*scale)),h=Math.Max(1,(int)Math.Round(original.Height*scale));
                    g.DrawImage(original,new Rectangle((Side-w)/2,(Side-h)/2,w,h));
                }
                var data=small.LockBits(new Rectangle(0,0,Side,Side),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    var pixels=new byte[ByteCount];Marshal.Copy(data.Scan0,pixels,0,ByteCount);
                    return new NestIcon(pixels);
                }finally{small.UnlockBits(data);}
            }
        }
        internal static Bitmap ShellBitmap(string path){
            ShellInfo info;
            if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x100)==IntPtr.Zero||info.Icon==IntPtr.Zero)return null;
            try{using(var icon=Icon.FromHandle(info.Icon))return icon.ToBitmap();}
            finally{DestroyIcon(info.Icon);}
        }
        public static NestIcon Read(string path){
            try{
                if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline))!=0)return null;
                if(string.Equals(Path.GetExtension(path),".ico",StringComparison.OrdinalIgnoreCase)&&File.Exists(path)){
                    using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                        if(file.Length>0&&file.Length<=4*1024*1024)
                            using(var artwork=new Icon(file,Side,Side))return Snapshot(artwork);
                    }
                }
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".gif"){
                    try{
                        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                            if(file.Length<=2*1024*1024)using(var image=System.Drawing.Image.FromStream(file,false,false)){
                                if((long)image.Width*image.Height<=2000000)return SnapshotImage(image);
                            }
                        }
                    }catch(ArgumentException){}catch(OutOfMemoryException){}
                }
                ShellInfo info;
                if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x101)==IntPtr.Zero||
                   info.Icon==IntPtr.Zero)return null;
                try{
                    using(var borrowed=Icon.FromHandle(info.Icon))return Snapshot(borrowed);
                }finally{DestroyIcon(info.Icon);}
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ExternalException){}catch(ArgumentException){}
            return null;
        }
    }
}
