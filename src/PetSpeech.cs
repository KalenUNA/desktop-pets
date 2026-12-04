using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DeskTrio {
    static class PetSpeech {
        const int Rate=24000;
        internal const int Variants=6;
        struct Voice {
            public readonly int Beat,Length;
            public readonly double Pitch,Start,Turn,End,Attack,Volume,Body,Brightness,Flutter;
            public Voice(int beat,int length,double pitch,double start,double turn,double end,
                double attack,double volume,double body,double brightness,double flutter){
                Beat=beat;Length=length;Pitch=pitch;Start=start;Turn=turn;End=end;
                Attack=attack;Volume=volume;Body=body;Brightness=brightness;Flutter=flutter;
            }
        }
        static readonly Voice rat=new Voice(61,54,805,.90,1.29,.77,.13,.117,.05,1.20,.065);
        static readonly Voice cat=new Voice(81,171,449,.85,1.27,.78,.18,.106,.20,.71,.009);
        static readonly Voice crow=new Voice(39,35,593,.80,1.36,.97,.11,.122,.04,1.09,.025);
        static readonly Voice dog=new Voice(103,403,169,.86,1.08,.78,.34,.129,.34,.53,.005);
        static readonly double[] second={.24,.17,.11,.30,.34,.13};
        static readonly double[] third={.12,.19,.24,.083,.062,.11};
        static readonly double[] vowelPitch={1.01,1.10,1.17,.89,.94,.98};
        static readonly double[] vowelLength={1,.89,.77,1.03,.96,.60};
        public static bool IsVoice(Cue cue){return cue>=Cue.RatTalk0&&cue<=Cue.DogTalk5;}

        static Voice For(PetKind pet){
            switch(pet){
                case PetKind.Rat:return rat;
                case PetKind.Cat:return cat;
                case PetKind.Crow:return crow;
                default:return dog;
            }
        }

        public static double LetterSeconds(PetKind pet){return For(pet).Beat/1000.0;}

        public static int[] Plan(PetKind pet,string text){
            var voiced=new List<int>();
            for(int i=0;i<text.Length;i++)
                if(char.IsLetterOrDigit(text[i]))voiced.Add(i);
            if(voiced.Count==0)return new int[0];
            if(pet==PetKind.Dog){
                if(voiced.Count<10)return new[]{voiced[0]};
                return new[]{voiced[0],voiced[voiced.Count*2/3]};
            }
            var points=new List<int>();
            for(int i=0;i<voiced.Count;i++){
                bool accent;
                switch(pet){
                    case PetKind.Crow:accent=i%5!=4;break;
                    case PetKind.Rat:accent=i%6<2;break;
                    default:accent=i%6==0;break;
                }
                if(accent)points.Add(voiced[i]);
            }
            return points.ToArray();
        }

        public static Cue Sample(PetKind pet,string text,int index){
            char glyph=char.ToLowerInvariant(text[index]);
            int variant=Vowel(glyph);
            if(variant==5&&glyph>='\u3400'&&glyph<='\u9fff'){
                string reading=HanSpeech.Read(glyph);
                for(int i=reading.Length-1;i>=0&&variant==5;i--)variant=Vowel(reading[i]);
                if(variant==5)variant=(glyph^(glyph>>5))%5;
            }
            return (Cue)((int)Cue.RatTalk0+(int)pet*Variants+variant);
        }

        static int Vowel(char glyph){
            switch(glyph){
                case 'a':case 'à':case 'á':case 'â':case 'ä':return 0;
                case 'e':case 'è':case 'é':case 'ê':case 'ë':return 1;
                case 'i':case 'ì':case 'í':case 'î':case 'ï':case 'y':return 2;
                case 'o':case 'ò':case 'ó':case 'ô':case 'ö':return 3;
                case 'u':case 'ù':case 'ú':case 'û':case 'ü':case 'v':return 4;
                default:return 5;
            }
        }

        public static Stream Wave(Cue cue){
            int sample=(int)cue-(int)Cue.RatTalk0;
            var pet=(PetKind)(sample/Variants);
            Voice voice=For(pet);
            int variant=sample%Variants;
            bool sustained=pet==PetKind.Dog||pet==PetKind.Cat;
            double length=sustained?(.86+.14*vowelLength[variant]):vowelLength[variant];
            int count=(int)(Rate*voice.Length*length/1000);
            var memory=new MemoryStream(44+2*count);
            using(var writer=new BinaryWriter(memory,Encoding.ASCII,true)){
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+count*2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);
                writer.Write(Rate);writer.Write(Rate*2);writer.Write((short)2);writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(count*2);

                double phase=0,rasp=0;
                uint noise=(uint)(0x7f42+variant*73);
                double pitch=voice.Pitch*vowelPitch[variant];
                double crest=pet==PetKind.Dog?.51:.33;
                for(int i=0;i<count;i++){
                    double t=i/(double)(count-1);
                    double contour=t<crest?Glide(voice.Start,voice.Turn,t/crest)
                        :Glide(voice.Turn,voice.End,(t-crest)/(1-crest));
                    double flutter=1+voice.Flutter*Math.Sin(3.5*Math.PI*t);
                    phase+=2*Math.PI*pitch*contour*flutter/Rate;
                    double attack=Math.Min(1,t/voice.Attack);
                    double envelope=attack*attack*Math.Pow(1-t,.86);
                    double color=second[variant]*Math.Sin(2*phase-.21)+third[variant]*Math.Sin(3*phase+.22);
                    double vowel=.73*Math.Sin(phase)+voice.Body*Math.Sin(.5*phase)+voice.Brightness*color;
                    if(pet==PetKind.Crow){
                        // Two quick chirps on open vowels, separated by a tiny dip.
                        if(variant<=2)envelope*=.38+.62*Math.Pow(Math.Cos(1.8*Math.PI*t),2);
                    }else if(pet==PetKind.Rat){
                        noise=unchecked(noise*1664525u+1013904223u);
                        double grain=((noise>>16)/32767.5)-1;
                        rasp=.57*rasp+.43*grain;
                        double rattle=.78+.22*Math.Sin(2*Math.PI*92*i/Rate);
                        vowel=.77*vowel*rattle+.38*rasp;
                    }else if(pet==PetKind.Cat){
                        // A soft closed-mouth onset opens into a brighter tail.
                        double mouth=Glide(0,1,t);
                        double hum=.72*Math.Sin(phase)+.20*Math.Sin(.5*phase);
                        vowel=hum*(1-.50*mouth)+mouth*(.43*Math.Sin(2*phase-.3)+.26*Math.Sin(3*phase));
                        envelope*=.89+.11*Math.Cos(2*Math.PI*22*i/Rate);
                    }else if(pet==PetKind.Dog){
                        // One rounded, continuous voiced breath with no fluttering attacks.
                        double breath=Math.Sin(Math.PI*t);
                        envelope=breath*breath;
                        vowel=.76*Math.Sin(phase)+.31*Math.Sin(2*phase-.15)
                            +.14*Math.Sin(.5*phase)+.07*Math.Sin(3*phase);
                    }
                    writer.Write((short)(32767*voice.Volume*envelope*vowel));
                }
            }
            memory.Position=0;
            return memory;
        }

        static double Glide(double from,double to,double t){return from+(to-from)*t*t*(3-2*t);}
    }
}
