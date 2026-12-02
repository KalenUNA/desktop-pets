using System;
using System.Collections.Generic;
using System.IO;

namespace DeskTrio {
    sealed class NestMemory {
        const int Format=0x3154534e; // NST1
        readonly string file;
        int savedVersion;
        public NestMemory(string folder){file=Path.Combine(folder,"crow-nest.bin");}
        public void Forget(){
            try{if(File.Exists(file))File.Delete(file);savedVersion=0;}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public void Restore(Pet crow){
            try{
                using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                using(var reader=new BinaryReader(input)){
                    if(input.Length>9+Pet.NestCapacity*(1+NestIcon.ByteCount)||reader.ReadInt32()!=Format)return;
                    int count=reader.ReadByte();
                    if(count>Pet.NestCapacity)return;
                    var items=new List<NestIcon>(count);
                    for(int i=0;i<count;i++){
                        byte type=reader.ReadByte();
                        if(type>1)return;
                        items.Add(type==0?null:NestIcon.ReadFrom(reader));
                    }
                    long tail=input.Length-input.Position;
                    if(tail!=0&&tail!=4)return;
                    if(tail==4){
                        int x=reader.ReadUInt16(),y=reader.ReadUInt16();
                        if(x>10000||y>10000)return;
                        crow.NestFraction=new V(x/10000.0,y/10000.0);
                    }
                    crow.ClearNest();crow.Finds.AddRange(items);savedVersion=crow.NestVersion-(tail==0?1:0);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public void SaveIfChanged(Pet crow){
            if(crow.NestVersion==savedVersion)return;
            string temporary=null;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new BinaryWriter(output)){
                    writer.Write(Format);writer.Write((byte)crow.Finds.Count);
                    foreach(var icon in crow.Finds){
                        writer.Write((byte)(icon==null?0:1));
                        if(icon!=null)icon.WriteTo(writer);
                    }
                    writer.Write((ushort)Math.Round(crow.NestFraction.X*10000));writer.Write((ushort)Math.Round(crow.NestFraction.Y*10000));
                    writer.Flush();output.Flush(true);
                }
                if(File.Exists(file))File.Replace(temporary,file,null);
                else File.Move(temporary,file);
                temporary=null;savedVersion=crow.NestVersion;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            finally{
                if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
