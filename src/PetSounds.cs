using System;
using System.IO;


namespace DeskTrio {
    enum Cue { Step, Rustle, Grab, Squeak, Mew, Caw, Bark }
    sealed class PetSounds : IDisposable {
        readonly PcmOutput output=new PcmOutput();
        public uint OutputError{get{return output.Error;}}
        public void Idle(double now){output.Idle(now);}
        public void Preview(double now){output.Play(Cue.Step,now);nextSound=now+.18;}
        double nextSound;
        Pet stepSource;
        double sourceUntil;
        public void Footfall(Pet pet,double now){
            if(now<nextSound)return;
            // When several animals cross, follow one gait until it pauses.
            if(stepSource!=pet&&stepSource!=null&&stepSource.Phase==Phase.Move&&now<sourceUntil)return;
            Play(Cue.Step,now);stepSource=pet;sourceUntil=now+.38;
        }
        public static Stream Wave(Cue cue){
            var stream=typeof(PetSounds).Assembly.GetManifestResourceStream("sounds."+cue+".wav");
            if(stream==null)throw new InvalidOperationException("Missing sound: "+cue);
            return stream;
        }
        public static Cue Voice(PetKind kind){
            switch(kind){case PetKind.Cat:return Cue.Mew;case PetKind.Dog:return Cue.Bark;case PetKind.Crow:return Cue.Caw;default:return Cue.Squeak;}
        }
        public void Play(Cue cue,double now){
            bool foot=cue==Cue.Step;
            if(foot&&now<nextSound)return;
            if(output.Play(cue,now)){
                if(foot)nextSound=now+.155;
                else using(var wave=Wave(cue))nextSound=now+Math.Max(.23,(wave.Length-44)/48000.0);
            }
        }
        public void Dispose(){output.Dispose();}
    }
}
