using System;
using System.Globalization;

namespace DeskTrio {
    enum ChatFrequency { Low, Medium, High }

    sealed class ChatLine {
        public readonly PetKind Speaker;
        public readonly string Text;
        public readonly bool Interrupt,Surge;

        public ChatLine(PetKind speaker,string text,bool interrupt=false,bool surge=false){
            Speaker=speaker;Text=text;Interrupt=interrupt;Surge=surge;
        }
    }

    sealed class ChatPlayback {
        ChatLine[] script;
        int index;
        int[] letters;
        double[] reveal;
        double started,previousUntil;
        double? finishedAt;
        string spoken="";
        public const int DefaultHoldSeconds=6;
        public int HoldSeconds=DefaultHoldSeconds;
        public ChatLine Current {get {return script==null?null:script[index];}}
        public ChatLine Previous {get;private set;}
        public string PreviousText {get;private set;}
        public PetKind? InterruptedSpeaker {get;private set;}
        public bool Growing {get;private set;}
        public bool Popped {get;private set;}
        public string FullText {get {return Current==null?"":spoken+Current.Text;}}
        public double Age(double now){return now-started;}

        public static double Cooldown(ChatFrequency frequency,double fraction){
            switch(frequency){
                case ChatFrequency.Low:return 95+45*fraction;
                case ChatFrequency.High:return 16+12*fraction;
                default:return 40+25*fraction;
            }
        }

        public void Play(ChatLine[] lines,double now){
            Clear();
            if(lines.Length==0)return;
            script=lines;index=0;Start(now);
        }

        public void Append(ChatLine line,double now){
            if(Current==null){Play(new[]{line},now);return;}
            Array.Resize(ref script,script.Length+1);
            script[script.Length-1]=line;
        }

        public bool HasQueuedTurn(PetKind kind){
            if(script==null)return false;
            for(int n=index+1;n<script.Length;n++)if(script[n].Speaker==kind)return true;
            return false;
        }

        public void Clear(){
            script=null;letters=null;reveal=null;finishedAt=null;Previous=null;PreviousText=null;spoken="";
            Growing=false;Popped=false;InterruptedSpeaker=null;
        }

        static double BeatAfter(char letter,double beat){
            switch(letter){
                case '.':case '!':case '?':case '。':case '！':case '？':return beat*3.2;
                case ',':case ':':case ';':case '，':case '、':case '：':case '；':return beat*2;
                case '…':case '—':return beat*2.5;
                case ' ':return beat*.60;
                default:return beat;
            }
        }

        void Start(double now){
            started=now;finishedAt=null;
            letters=StringInfo.ParseCombiningCharacters(Current.Text);
            reveal=new double[letters.Length];
            double beat=PetSpeech.LetterSeconds(Current.Speaker);
            for(int i=1;i<letters.Length;i++)
                reveal[i]=reveal[i-1]+BeatAfter(Current.Text[letters[i]-1],beat);
            Growing|=Current.Speaker==PetKind.Crow&&Current.Surge;
        }

        public int VisibleLength(double now){
            if(Current==null||letters.Length==0)return 0;
            double age=Math.Max(0,Age(now));
            int low=0,high=reveal.Length;
            while(low<high){
                int mid=(low+high)/2;
                if(reveal[mid]<=age)low=mid+1;else high=mid;
            }
            return low==letters.Length?Current.Text.Length:letters[low];
        }

        public string ShownText(double now){
            if(Current==null)return "";
            int end=VisibleLength(now);
            return spoken+(end==Current.Text.Length?Current.Text:Current.Text.Substring(0,end));
        }

        public void Tick(double now,Predicate<PetKind> canSpeak,bool receiving=false){
            if(Current==null)return;
            if(Previous!=null&&now>=previousUntil){Previous=null;PreviousText=null;}
            bool available=canSpeak(Current.Speaker);
            int next=index+1;
            while(next<script.Length&&!canSpeak(script[next].Speaker))next++;
            bool adjacent=next==index+1&&next<script.Length;
            bool continuation=available&&adjacent&&script[next].Speaker==Current.Speaker;
            double lastGlyph=reveal.Length==0?0:reveal[reveal.Length-1];

            // A deliberate Rat interruption pops the Crow bubble after its reading time.
            bool puncture=available&&adjacent&&Growing&&spoken.Length>0&&FullText.Length>=64
                &&script[next].Speaker==PetKind.Rat&&script[next].Interrupt;
            if(available){
                if(Age(now)<lastGlyph)return;
                if(!finishedAt.HasValue)finishedAt=now;
                double readFor=now-finishedAt.Value;
                if(continuation){
                    if(readFor<.16)return;
                }else if(puncture){
                    if(readFor<HoldSeconds)return;
                }else if(next<script.Length){
                    double replyGap=script[next].Interrupt?.32:.62;
                    if(readFor<replyGap||Previous!=null)return;
                }else if(receiving||readFor<HoldSeconds)return;
            }

            if(next==script.Length){Clear();return;}
            Popped=puncture;
            InterruptedSpeaker=puncture?(PetKind?)Current.Speaker:null;
            if(continuation){
                string full=FullText;
                string upcoming=script[next].Text;
                bool latin=full.Length>0&&upcoming.Length>0&&full[full.Length-1]<128&&upcoming[0]<128;
                spoken=full+(latin?" ":"");
            }else{
                if(available&&!Popped){
                    Previous=Current;
                    PreviousText=FullText;
                    previousUntil=finishedAt.Value+HoldSeconds;
                }else if(Popped){
                    Previous=null;PreviousText=null;
                }
                spoken="";Growing=false;
            }
            index=next;
            Start(now);
        }
    }
}
