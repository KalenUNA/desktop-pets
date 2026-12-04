using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeskTrio {
    enum ChatFrequency { Low, Medium, High }

    sealed class ChatLine {
        public readonly PetKind Speaker;
        public readonly string Text;
        public readonly bool Interrupt;

        public ChatLine(PetKind speaker,string text,bool interrupt=false){
            Speaker=speaker;Text=text;Interrupt=interrupt;
        }
    }

    sealed class ChatPlayback {
        ChatLine[] script;
        int index;
        int[] letters;
        double started;
        public ChatLine Current {get {return script==null?null:script[index];}}
        public ChatLine Previous {get {return Current!=null&&index>0&&script[index-1].Speaker==Current.Speaker?script[index-1]:null;}}
        public PetKind? InterruptedSpeaker {get {return Current!=null&&Current.Interrupt&&index>0?(PetKind?)script[index-1].Speaker:null;}}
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

        public void Clear(){script=null;letters=null;}

        void Start(double now){
            started=now;
            letters=StringInfo.ParseCombiningCharacters(Current.Text);
        }

        double LetterSeconds {get {return PetSpeech.LetterSeconds(Current.Speaker);}}
        bool WillBeInterrupted {get {return index+1<script.Length&&script[index+1].Interrupt&&script[index+1].Speaker!=Current.Speaker&&letters.Length>=5;}}

        public int VisibleLength(double now){
            if(Current==null)return 0;
            int count=Math.Min(letters.Length,1+(int)(Math.Max(0,Age(now))/LetterSeconds));
            return count==letters.Length?Current.Text.Length:letters[count];
        }

        public string ShownText(double now){
            if(Current==null)return "";
            int end=VisibleLength(now);
            return end==Current.Text.Length?Current.Text:Current.Text.Substring(0,end);
        }

        public void Tick(double now,Predicate<PetKind> canSpeak){
            if(Current==null)return;
            if(!canSpeak(Current.Speaker)){Next(now,canSpeak);return;}
            double read=LetterSeconds*letters.Length;
            double duration=WillBeInterrupted&&canSpeak(script[index+1].Speaker)?read*.72:read+(Previous!=null||Current.Speaker!=PetKind.Crow||index+1==script.Length?1.65:.55);
            if(Age(now)>=duration)Next(now,canSpeak);
        }

        void Next(double now,Predicate<PetKind> canSpeak){
            do{index++;}while(index<script.Length&&!canSpeak(script[index].Speaker));
            if(index==script.Length){Clear();return;}
            Start(now);
        }
    }
}
