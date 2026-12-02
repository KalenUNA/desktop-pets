using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace DeskTrio {
    sealed class GalleryImage : IDisposable {
        readonly MemoryStream bytes;
        public readonly Image Image;
        public GalleryImage(string path) {
            bytes=new MemoryStream();
            try {
                using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    if(source.Length>32L*1024*1024)throw new InvalidDataException("Image exceeds 32 MiB");
                    source.CopyTo(bytes);
                }
                bytes.Position=0;
                Image=Image.FromStream(bytes,false,true);
                if((long)Image.Width*Image.Height>32000000)throw new InvalidDataException("Image exceeds 32 megapixels");
            } catch {Dispose();throw;}
        }
        public void Dispose(){if(Image!=null)Image.Dispose();bytes.Dispose();}
    }
    sealed class Gallery {
        public readonly string Folder;
        readonly Random random=new Random();
        string previous;
        readonly HashSet<string> seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Gallery(string folder){Folder=folder;}
        static bool Supported(string file){
            switch(Path.GetExtension(file).ToLowerInvariant()){
                case ".png": case ".jpg": case ".jpeg": case ".gif": return true;
                default:return false;
            }
        }
        public GalleryImage Pick(){
            lock(random){
                var files=new List<string>();
                try{
                    foreach(string file in Directory.GetFiles(Folder))if(Supported(file))files.Add(file);
                }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
                for(int i=files.Count-1;i>0;i--){int j=random.Next(i+1);string swap=files[i];files[i]=files[j];files[j]=swap;}
                if(files.Remove(previous))files.Add(previous);
                seen.IntersectWith(files);
                // A corrupt new file must never block recycling the readable ones.
                for(int pass=0;pass<2;pass++){
                  foreach(string file in files){
                    if(seen.Contains(file))continue;
                    try{var picked=new GalleryImage(file);previous=file;seen.Add(file);return picked;}
                    catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                    catch(ExternalException){}catch(OutOfMemoryException){}catch(InvalidDataException){}
                  }
                  seen.Clear();
                }
                return null;
            }
        }
    }
}
