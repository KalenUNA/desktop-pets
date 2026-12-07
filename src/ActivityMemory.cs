using System;
using System.Drawing;
using System.IO;

namespace DeskTrio {
    // Only habitat activities survive a restart. Pointer grabs and desktop windows are always transient.
    sealed partial class Pet {
        public bool PreferSavedBed;
        bool IsHomeJob {
            get{return Job==Job.Habitat||Kind==PetKind.Crow&&(Job==Job.FindTwig||Job==Job.Rummage||
                Job==Job.BringTwig||Job==Job.Weave||Job==Job.Scout);}
        }
        public bool PerformingSpecial{get{return IsHomeJob&&Act!=HabitatAct.Doze;}}
        public bool HasHomeMemory{get{return IsHomeJob||HasHole||HasBurial||(Kind==PetKind.Cat&&BedChosen);}}
        static void WritePoint(BinaryWriter w,V point,Size world){
            w.Write(point.X/world.Width);w.Write(point.Y/world.Height);
        }
        static double Value(BinaryReader r,double min,double max){
            double n=r.ReadDouble();
            if(double.IsNaN(n)||n<min||n>max)throw new InvalidDataException();
            return n;
        }
        static V ReadPoint(BinaryReader r,Size world){
            return new V(Value(r,-4,5)*world.Width,Value(r,-4,5)*world.Height);
        }
        public void WriteHome(BinaryWriter w,Size world){
            w.Write(Kind==PetKind.Rat?2:1);w.Write((byte)Kind);
            w.Write(HasHole);w.Write(holeOnLeft);w.Write(holeHeight);w.Write(false);
            if(Kind==PetKind.Rat){w.Write(HasTunnelExit);w.Write(tunnelExitHeight);w.Write(UsingTunnelExit);}
            w.Write(HasBurial);WritePoint(w,BuriedAt,world);
            w.Write(BedChosen);WritePoint(w,HabitatProp,world);
            w.Write(IsHomeJob);if(!IsHomeJob)return;
            w.Write((byte)Job);w.Write((byte)Act);w.Write((byte)Phase);w.Write(Time);
            WritePoint(w,Pos,world);WritePoint(w,Target,world);WritePoint(w,TwigSpot,world);
            w.Write(Body);w.Write(Head);w.Write(AtIcon);w.Write(Treasure!=null);
            if(Treasure!=null)Treasure.WriteTo(w);
        }
        public void ReadHome(BinaryReader r,Size world){
            int version=r.ReadInt32();
            if((version!=1&&(version!=2||Kind!=PetKind.Rat))||r.ReadByte()!=(byte)Kind)return;
            bool hasHole=r.ReadBoolean(),left=r.ReadBoolean();double depth=Value(r,0,1);
            r.ReadBoolean(); // The old single-burrow format stored whether to re-enter it once.
            bool hasExit=false,usingExit=false;double exitDepth=0;
            if(version==2){hasExit=r.ReadBoolean();exitDepth=Value(r,0,1);usingExit=r.ReadBoolean();}
            bool buried=r.ReadBoolean();V burial=ReadPoint(r,world);
            bool bed=r.ReadBoolean();V prop=ReadPoint(r,world);
            if(r.ReadBoolean()){
                Job job=(Job)r.ReadByte();HabitatAct act=(HabitatAct)r.ReadByte();Phase phase=(Phase)r.ReadByte();
                if(!Enum.IsDefined(typeof(HabitatAct),act)||!Enum.IsDefined(typeof(Phase),phase)||
                    !(job==Job.Habitat||Kind==PetKind.Crow&&(job==Job.Scout||job==Job.FindTwig||job==Job.Rummage||job==Job.BringTwig||job==Job.Weave)))return;
                double time=Value(r,0,86400);V pos=ReadPoint(r,world),target=ReadPoint(r,world),twig=ReadPoint(r,world);
                double body=Value(r,-1000,1000),head=Value(r,-1000,1000);bool atIcon=r.ReadBoolean();
                var treasure=r.ReadBoolean()?NestIcon.ReadFrom(r):null;
                Job=job;Act=act;Phase=phase;Time=time;Pos=Start=pos;Target=target;TwigSpot=twig;
                Body=body;Head=head;AtIcon=atIcon;Treasure=treasure;
                if(Kind==PetKind.Crow&&Act==HabitatAct.NestRest&&!NestReady)Stop();
                foreach(var f in Feet){f.Pos=f.Origin=Attach(f.Offset.X,f.Offset.Y,0);f.Yaw=Body;f.Age=-1;f.Lift=0;}
            }
            HasHole=hasHole;holeOnLeft=left;holeHeight=depth;
            HasTunnelExit=hasHole&&hasExit;UsingTunnelExit=usingExit;tunnelExitHeight=exitDepth;
            if(Kind==PetKind.Rat&&version==1){
                ChooseTunnelExit();
                // A rat saved inside a one-mouth burrow resumes by digging its other entrance.
                if(HasHole&&Job==Job.Habitat&&
                    (Act==HabitatAct.EnterHole||Act==HabitatAct.RestInside||Act==HabitatAct.LeaveHole))
                    WalkToHole(world,true);
            }
            HasBurial=buried;BuriedAt=burial;BedChosen=bed;HabitatProp=prop;
            PreferSavedBed=Kind==PetKind.Cat&&bed;
            if(PreferSavedBed&&Job==Job.Habitat&&(Act==HabitatAct.SeekBed||Act==HabitatAct.CatNap||Act==HabitatAct.LeaveBed)){
                // The shell can move or resize an icon between sessions. Resolve its current footprint.
                BedChosen=false;HabitatLeg(HabitatAct.SeekBed,HabitatProp);
            }
        }
    }
    sealed class ActivityMemory{
        readonly string folder;
        public ActivityMemory(string path){folder=path;}
        string FileFor(Pet p){return Path.Combine(folder,p.Kind.ToString().ToLowerInvariant()+"-activity.bin");}
        public void Restore(Pet pet,Size world){
            try{
                using(var input=File.OpenRead(FileFor(pet)))using(var r=new BinaryReader(input)){
                    if(input.Length<=2048)pet.ReadHome(r,world);
                }
            }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public void Finish(Pet pet,Size world,bool keep){
            string path=FileFor(pet),temp=null;
            try{
                if(!keep||!pet.HasHomeMemory){if(File.Exists(path))File.Delete(path);return;}
                Directory.CreateDirectory(folder);temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=new BinaryWriter(f)){pet.WriteHome(w,world);w.Flush();f.Flush(true);}
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                temp=null;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}

