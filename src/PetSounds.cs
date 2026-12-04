using System;
using System.IO;


namespace DeskTrio {
    enum Cue {
        Step, Rustle, Grab, Squeak, Mew, Caw, Bark,
        RatTalk0, RatTalk1, RatTalk2, RatTalk3, RatTalk4, RatTalk5,
        CatTalk0, CatTalk1, CatTalk2, CatTalk3, CatTalk4, CatTalk5,
        CrowTalk0, CrowTalk1, CrowTalk2, CrowTalk3, CrowTalk4, CrowTalk5,
        DogTalk0, DogTalk1, DogTalk2, DogTalk3, DogTalk4, DogTalk5
    }
    sealed class PetSounds : IDisposable {
        readonly PcmOutput output=new PcmOutput(), speech=new PcmOutput();
        public uint OutputError{get{return output.Error;}}
        public void Idle(double now){output.Idle(now);speech.Idle(now);}
        public void Speak(PetKind pet,string text,int index,double now){speech.Play(PetSpeech.Sample(pet,text,index),now);}
        public void StopSpeaking(){speech.Reset();}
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
            if(PetSpeech.IsVoice(cue))return PetSpeech.Wave(cue);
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
        public void Dispose(){speech.Dispose();output.Dispose();}
    }
}
