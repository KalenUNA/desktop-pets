using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskTrio {
    sealed partial class Painter {
        void Feather(Graphics g,Color color,params V[] outline){
            g.FillPolygon(Brush(color),Array.ConvertAll(outline,v=>v.Point));
        }
        void DrawSleeping(Graphics g,Pet p,Size world){
            double remaining=p.NapDuration-p.Time;
            double tuck=Pet.Ease(Math.Min(p.Time,remaining)/.9);
            double breath=.65*tuck*Math.Sin(p.Time*2.5);
            int face=Math.Cos(p.Body)>=0?1:-1;
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.None;
            g.TranslateTransform((float)Math.Round(p.Pos.X),(float)Math.Round(p.Pos.Y));
            if(p.Act==HabitatAct.CatNap){tuck=1;breath=0;}
            g.ScaleTransform(face,1);
            Color[] colors=palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults;
            int index=3*(int)p.Kind;Color coat=colors[index],paws=colors[index+1],ink=colors[index+2];
            switch(p.Kind){
                case PetKind.Crow:Roost(g,tuck,breath,coat,paws,ink);break;
                case PetKind.Dog:DogDown(g,tuck,breath,coat,paws,ink);break;
                case PetKind.Cat:CatCurl(g,tuck,breath,coat,paws,ink,p.CatAlert);break;
                default:RatCurl(g,tuck,breath,coat,paws,ink);break;
            }
            g.Restore(state);
            if(tuck>.8)SleepMark(g,p.Pos+new V(face*17,-23),p.Time);
        }
        void Roost(Graphics g,double t,double b,Color coat,Color feet,Color ink){
            double belly=-14+6*t+b;
            foreach(int x in new[]{-4,5}){
                V ankle=new V(x,-1-3*t);
                Stroke(g,feet,2,new V(x+1,belly),ankle,ankle+new V(3,1));
            }
            Feather(g,ink,new V(-8,belly-5),new V(-26,belly-4),new V(-20,belly+2),new V(-8,belly+5));
            Pad(g,new V(-1,belly-2),15.5,11.5,coat);
            // The bill sweeps back into the shoulder. The nearer folded wing covers its tip.
            double turn=1-2*t;
            V head=new V(12-10*t,belly-10+2*t);
            Pad(g,head,8,8.5,coat);
            Feather(g,ink,head+new V(3*turn,-2),head+new V(15*turn,2+6*t),head+new V(3*turn,3));
            Stroke(g,ink,1,head+new V(turn*2,-2),head+new V(turn*5,-2+t));
            Color wing=Shift(Color.FromArgb(42,48,59),PetOptions.Defaults[6],coat);
            V shoulder=new V(-2,belly-2);
            Feather(g,wing,shoulder+new V(6,-4),shoulder+new V(3,4),shoulder+new V(-17,5),shoulder+new V(-9,-2));
            Pad(g,shoulder,7,4.9,wing);
        }
        void DogDown(Graphics g,double t,double b,Color coat,Color feet,Color ink,double nibble=-1){
            Color cream=Color.FromArgb(247,224,188),ear=Shift(Color.FromArgb(129,78,53),PetOptions.Defaults[9],coat);
            double back=-12+3*t+b;
            V tail=new V(-21,back-5+9*t);
            Stroke(g,coat,5,new V(-12,back),new V(-19,back+2),tail);Pad(g,tail,2.4,2.4,cream);
            Pad(g,new V(-4,back),15,9.8,coat);
            Pad(g,new V(-10,back+3),7.7,6.5,coat);Pad(g,new V(-6,-2),5.3,2.4,feet);
            Pad(g,new V(14,-2.6),7.6,2.6,feet);Pad(g,new V(18,-1.4),4.2,2,cream);
            V head=new V(11+2*t,-17+9*t+b*.4+Math.Max(0,nibble)*1.6);
            Pad(g,head,9.7,8.5,coat);
            Pad(g,head+new V(6.5,3),6,3.7,cream);Pad(g,head+new V(11,1.7),2.6,1.9,ink);
            if(nibble<0)Stroke(g,ink,1.3f,head+new V(3.5,-.9),head+new V(6,-1));
            else Pad(g,head+new V(4,-1),1.4,1.6,ink);
            Stroke(g,ear,6,head+new V(-4,-3),head+new V(-5,4));Pad(g,head+new V(-5,4),3.2,3.5,ear);
        }
        void CatCurl(Graphics g,double t,double b,Color coat,Color feet,Color ink,double alert){
            double back=-11+2*t+b;
            Pad(g,new V(-4,back),14,10.8,coat);Pad(g,new V(-9,-6),8,6,coat);
            V h=new V(11-3*t,-15+7*t+b*.4);
            Color ear=Shift(Color.FromArgb(220,181,184),PetOptions.Defaults[3],coat);
            foreach(int x in new[]{-5,5}){
                Feather(g,coat,h+new V(x-3,-3),h+new V(x-2,-14),h+new V(x+4,-4));
                Feather(g,ear,h+new V(x-1,-6),h+new V(x-2,-12),h+new V(x+2,-6));
            }
            Pad(g,h,9.1,7.3,coat);
            double turn=1-2*t;
            Stroke(g,ink,1,h+new V(turn,-1),h+new V(4*turn,0));Pad(g,h+new V(6*turn,2),1.3,1,ear);
            // The tail curves from the haunch across the forepaws.
            Color tail=ControlPaintDark(feet);
            Stroke(g,tail,4.2f,new V(-17,back),new V(-20,back+5),new V(-17,-1),new V(-8,1),new V(1+6*t-4*alert,-2*alert),new V(5+5*t-9*alert,-2-6*alert));
            if(alert>.45)Pad(g,h+new V(2*turn,-1),1.35,1.8,ink);
        }
        void RatCurl(Graphics g,double t,double b,Color coat,Color feet,Color ink){
            double back=-10+2*t+b;
            Stroke(g,feet,2.1f,new V(-13,back),new V(-22,back+2),new V(-25,-3),new V(-21,1),new V(-13,2),new V(-8+4*t,1));
            Pad(g,new V(-6,back),13.8,10.1,coat);
            Pad(g,new V(-9,-1.5),3,2,feet);Pad(g,new V(9,-1),2.8,1.8,feet);
            V h=new V(9-2*t,-12+5*t+b*.4);
            Feather(g,coat,h+new V(-6,-6),h+new V(3,-5),h+new V(12-2*t,4),h+new V(1,6),h+new V(-5,4));
            Pad(g,h+new V(-2,-1),7.5,6.5,coat);
            Pad(g,h+new V(-2,-6),4,4.5,coat);Pad(g,h+new V(-2,-6),2.25,2.7,feet);
            Stroke(g,ink,1,h+new V(3,0),h+new V(5,.5));Pad(g,h+new V(11-2*t,4),2,1.8,feet);
        }
    }
}
