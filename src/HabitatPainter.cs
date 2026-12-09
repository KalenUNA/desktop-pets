using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DeskTrio {
    sealed partial class Painter {
        RectangleF[] bedRuns;
        Region bedCover;
        V bedCenter;
        double bedSide;
        void DrawCatAtIcon(Graphics g,Pet p,Size world){
            if(bedRuns!=p.BedMask||bedCenter.X!=p.HabitatProp.X||bedCenter.Y!=p.HabitatProp.Y||bedSide!=p.BedSize){
                if(bedCover!=null)bedCover.Dispose();
                bedRuns=p.BedMask;bedCenter=p.HabitatProp;bedSide=p.BedSize;
                using(var outline=new GraphicsPath(FillMode.Winding)){
                    foreach(var run in bedRuns)outline.AddRectangle(new RectangleF(
                        (float)(bedCenter.X+(run.X-.5)*bedSide),(float)(bedCenter.Y+(run.Y-.5)*bedSide),
                        (float)(run.Width*bedSide),(float)(run.Height*bedSide)));
                    bedCover=new Region(outline);
                }
            }
            var saved=g.Save();
            // Punch out the actual icon silhouette in the transparent pet overlay.
            // Explorer remains visible through this area while the cat walks behind it.
            g.ExcludeClip(bedCover);
            double distance=(p.Pos-(bedCenter+new V(0,Math.Min(9,bedSide*.23)))).Length;
            double tucked=Pet.Ease(1-distance/23);
            double scale=1-(1-Pet.Clamp(bedSide/35,.62,1))*tucked;
            g.TranslateTransform((float)p.Pos.X,(float)p.Pos.Y);g.ScaleTransform((float)scale,(float)scale);
            g.TranslateTransform((float)-p.Pos.X,(float)-p.Pos.Y);
            if(p.Act==HabitatAct.CatNap)DrawSleeping(g,p,world);else DrawAnimal(g,p);
            g.Restore(saved);
        }

        Bitmap diveSprite;
        Graphics diveGraphics;
        void DrawDivingRat(Graphics g,Pet p,Size world){
            double visible=p.BurrowScale;
            if(visible<=0)return;
            if(diveSprite==null){
                diveSprite=new Bitmap(112,72,PixelFormat.Format32bppArgb);
                diveGraphics=Graphics.FromImage(diveSprite);
            }
            var pg=diveGraphics;pg.ResetTransform();pg.Clear(Color.Transparent);
            pg.TranslateTransform((float)(56-p.Pos.X),(float)(48-p.Pos.Y));
            DrawAnimal(pg,p);pg.Flush();
            V hole=p.Hole(world);int side=p.HoleOnLeft?1:-1;
            double advance=(1-visible)*(Math.Abs(p.Pos.X-hole.X)+72);
            var state=g.Save();g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            // Each slice follows the same curved dive. Its cross-section sinks inside the
            // ellipse before disappearing, leaving the hindquarters and then the tail above ground.
            for(int x=0;x<112;x++){
                double outside=side*(p.Pos.X+x-56-hole.X)-advance;
                double bend=Pet.Clamp((12-outside)/27,0,1);
                if(bend>=1)continue;
                double angle=bend*Math.PI*.5;
                double projected=outside>=12?outside:12-14*Math.Sin(angle);
                double thickness=Math.Cos(angle);
                double spine=(p.Pos.Y-10)+(hole.Y+2-(p.Pos.Y-10))*(1-thickness);
                float left=(float)(hole.X+side*projected);
                float top=(float)(spine-38*thickness);
                g.DrawImage(diveSprite,new RectangleF(left,top,1,(float)(72*thickness)),new RectangleF(x,0,1,72),GraphicsUnit.Pixel);
            }
            g.Restore(state);
            // The near lip covers submerged pixels, staying in front while the head emerges.
            using(var pen=new Pen(Color.FromArgb(119,98,83),2))
                g.DrawArc(pen,(float)hole.X-12,(float)hole.Y-6,24,13,35,110);
        }

        void DrawDogAtBone(Graphics g,Pet p){
            DrawDogAtBurial(g,p,p.Act,p.HabitatProp,p.Time,true);
        }
        public void DrawFoodDig(Graphics g,Pet p,DeskItem food){
            DrawGround(g,p);
            bool bury=food.InMouth;
            double time=bury?food.Touch*Pet.FinishBury/1.32:food.Touch*2.05/.96;
            DrawDogAtBurial(g,p,bury?HabitatAct.Bury:HabitatAct.Unbury,bury?food.StorageSpot:food.Pos,time,false);
        }
        void DrawDogAtBurial(Graphics g,Pet p,HabitatAct act,V spot,double t,bool bone){
            var c=palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults;
            Color coat=c[9],paw=c[10],ink=c[11],cream=Color.FromArgb(247,224,188);
            Color ear=Shift(Color.FromArgb(129,78,53),PetOptions.Defaults[9],coat);
            bool chew=act==HabitatAct.Chew,retrieve=act==HabitatAct.Unbury;
            int side=chew?(Math.Cos(p.Body)>=0?1:-1):(spot.X>=p.Pos.X?1:-1);
            var state=g.Save();g.TranslateTransform((float)p.Pos.X,(float)p.Pos.Y);g.ScaleTransform(side,1);
            if(chew){
                double settle=Pet.Ease(t/.50),jaw=.5+.5*Math.Sin(t*12);
                DogDown(g,settle,0,coat,paw,ink,jaw);
                V food=new V(20+2*settle,-10+8*settle+.5*jaw);
                DrawBone(g,food);Pad(g,new V(17,-1),3,1.7,cream);
                g.Restore(state);return;
            }
            V pit=new V(side*(spot.X-p.Pos.X),spot.Y-p.Pos.Y);
            double depth=retrieve?Pet.Ease(t/1.15):Pet.Ease(t/Pet.BoneDrop)*(1-Pet.Ease((t-Pet.FillStart)/(Pet.FinishBury-Pet.FillStart)));
            if(depth>.01){
                Pad(g,pit,2+7*depth,1+2.8*depth,Color.FromArgb(138,108,81));
                Pad(g,pit+new V(.5,-.3),6.1*depth,2.5*depth,Color.FromArgb(82,68,55));
            }
            bool filling=!retrieve&&t>=Pet.FillStart;
            bool digging=retrieve?t<1.4:t<Pet.BoneDrop||filling;
            double rhythm=t*(filling?2.2:2.65);
            for(int i=0;i<2&&digging;i++){
                double f=(rhythm+.5*i)%1;
                V crumb=pit+new V(-5-f*16,2-5*Math.Sin(Math.PI*f));
                Pad(g,crumb,1.6,1.1,Color.FromArgb(152,118,83));
            }
            double drop=retrieve?Pet.Ease((t-1.4)/.32)*(1-Pet.Ease((t-1.72)/.3)):
                Pet.Ease((t-Pet.BoneDrop)/.37)*(1-Pet.Ease((t-2.35)/.35));
            V hip=new V(-9,-13),chest=new V(6,-10+2*drop);
            for(int i=0;i<2;i++){
                double y=i==0?-4:1;
                V hock=new V(-14,y-2);
                Stroke(g,paw,3.8f,hip,new V(-8,-6+y),hock,hock+new V(4,2));
            }
            Stroke(g,coat,5,new V(-14,-12),new V(-20,-14),new V(-22,-20));
            Pad(g,new V(-22,-20),2.5,2.5,cream);
            Stroke(g,coat,17,hip,chest);
            for(int i=0;i<2;i++){
                double f=(rhythm+i*.5)%1;
                double reach=digging?(f<.52?Pet.Ease(f/.52):1-Pet.Ease((f-.52)/.48)):.4;
                double lift=digging&&f<.52?4*Math.Sin(Math.PI*f/.52):0;
                if(filling)reach=1-reach;
                double y=i==0?-3.0:1.5;
                V shoulder=new V(5,y-10),toe=new V(7+reach*16,y-lift);
                Stroke(g,paw,3.4f,shoulder,new V(8+reach*5,y-5-lift*.4),toe);
                Pad(g,toe+new V(1,0),2.8,1.7,cream);
            }
            V head=new V(12+2*drop,-16+9*drop);
            Pad(g,head,9.6,8.4,coat);
            Pad(g,head+new V(7,3),5.7,3.7,cream);Pad(g,head+new V(11,2),2.6,2,ink);
            Pad(g,head+new V(4,-1),1.3,1.5,ink);
            Stroke(g,ear,6,head+new V(-4,-3),head+new V(-5,4));
            V mouth=head+new V(9,6);
            if(retrieve){
                if(bone&&t>1.0){double pick=Pet.Ease((t-1.53)/.29);DrawBone(g,pit+(mouth-pit)*pick);}
            }else if(t<Pet.FillStart+.45){
                double release=Pet.Ease((t-Pet.BoneDrop-.19)/.40);
                if(bone)DrawBone(g,mouth+(pit-mouth)*release);
                if(filling)Pad(g,pit+new V(0,1.6),8,3*Pet.Ease((t-Pet.FillStart)/.45),Color.FromArgb(153,124,98));
            }
            if(filling)Pad(g,pit+new V(0,1),5,1.8*Pet.Ease((t-Pet.FillStart)/.45)+.1,Color.FromArgb(153,124,98));
            g.Restore(state);
        }
    }
}
