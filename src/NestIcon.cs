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
        public static NestIcon Pebble(int shade){
            using(var rock=new Bitmap(Side,Side,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(rock)){
                    int grey=117+shade%23;
                    using(var edge=new SolidBrush(Color.FromArgb(grey-31,grey-25,grey-24)))
                        g.FillPolygon(edge,new[]{new Point(1,9),new Point(4,5),new Point(11,4),new Point(15,8),new Point(13,12),new Point(5,13)});
                    using(var top=new SolidBrush(Color.FromArgb(grey+18,grey+20,grey+25)))
                        g.FillPolygon(top,new[]{new Point(2,8),new Point(5,5),new Point(11,5),new Point(14,8),new Point(10,10),new Point(5,10)});
                }
                return SnapshotImage(rock);
            }
        }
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
        internal static bool IsAvailable(FileAttributes attributes){
            const FileAttributes recall=(FileAttributes)(0x00040000|0x00400000); // Cloud placeholder flags
            return (attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline|recall))==0;
        }
        public static NestIcon Read(string path){
            try{
                var attributes=File.GetAttributes(path);
                if(!IsAvailable(attributes))return null;
                string ext=(attributes&FileAttributes.Directory)!=0?"":Path.GetExtension(path).ToLowerInvariant();
                if(ext==".ico"){
                    using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                        if(file.Length>0&&file.Length<=4*1024*1024)
                            using(var artwork=new Icon(file,Side,Side))return Snapshot(artwork);
                    }
                }
                if(ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".gif"||ext==".bmp"){
                    try{
                        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                            // Decode one bounded local photo on the forage worker, then keep only its 16px snapshot.
                            if(file.Length<=16L*1024*1024)using(var image=System.Drawing.Image.FromStream(file,false,false)){
                                if((long)image.Width*image.Height<=16000000)return SnapshotImage(image);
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
