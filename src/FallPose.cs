using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskTrio {
    // Feet touch first. The moving shoulders pass over them before the hindquarters settle.
    struct FallPose {
        public readonly double Chest,Hips,Head,Tail,Forepaw,Hindpaw,Wing;
        readonly double tip,reach,tuck;
        static double Beat(double t,double start,double end){return Pet.Ease((t-start)/(end-start));}
        public FallPose(Pet p){
            double f=p.FallFraction,r=p.RiseFraction;
            bool bird=p.Kind==PetKind.Crow;
            // The muzzle dips while the rump is still high. Only the crow braces with a wing.
            Chest=Beat(f,bird?.04:.10,bird?.70:.63)*(1-Beat(r,.18,.72));
            Hips=Beat(f,bird?.34:.43,bird?.96:.98)*(1-Beat(r,.49,.99));
            Head=Beat(f,bird?.35:.13,bird?1:.69)*(1-Beat(r,0,.38));
            tip=bird?0:Beat(f,.10,.64)*(1-Beat(r,.22,.91));
            reach=Beat(f,0,.14)*(1-Beat(f,.19,.40));
            tuck=Beat(f,.24,.71)*(1-Beat(r,.08,.63));
            Tail=Beat(f,.48,1)*(1-Beat(r,.58,1));
            Forepaw=Beat(f,.01,.4)*(1-Beat(r,.08,.55));
            Hindpaw=Beat(f,.33,.84)*(1-Beat(r,.50,.92));
            Wing=bird?Beat(f,.02,.40)*(1-.37*Beat(f,.64,1)+.28*Beat(r,0,.22))*(1-Beat(r,.30,.82)):0;
        }
        public double FrontFootTarget(Pet p,Foot foot){
            double pullback=p.Kind==PetKind.Rat?3:p.Kind==PetKind.Dog?5:6;
            return foot.Offset.X+1.8*reach-pullback*tuck;
        }
        // Offset the hip, chest, muzzle and tail separately along the facing direction.
        public V Offset(Pet p,double x){
            double facing=Math.Cos(p.Body)>=0?1:-1;
            double along=(x-p.Pos.X)*facing;
            double joint=Beat(along,-12,9),neck=Beat(along,8,22),tail=1-Beat(along,-28,-12);
            double hipDrop=p.Kind==PetKind.Crow?9:p.Kind==PetKind.Dog?6:5;
            double chestDrop=p.Kind==PetKind.Crow?10:p.Kind==PetKind.Dog?7:6;
            double height=hipDrop*Hips*(1-joint)+chestDrop*Chest*joint;
            height+=5*neck*Head;
            height+=tail*((p.Kind==PetKind.Cat?17:4)*Tail-3*(Hips-Tail));
            double slide=(p.Kind==PetKind.Dog?1:3)*Chest+neck*(2*Head-3*(Chest-Head));
            if(p.Kind==PetKind.Rat){
                slide+=tail*7*Tail-neck*3*Head;
                height+=tail*(7*Tail-4*(Hips-Tail));
            }
            double pitch=Chest-Hips;
            height+=tip*((3.0*joint-2.8*(1-joint))*pitch+1.2*neck);
            V momentum=new V(Math.Cos(p.Body),Pet.K*Math.Sin(p.Body))*((p.Kind==PetKind.Rat?5:7.5)*tip);
            return momentum+new V(facing*slide,height);
        }
    }

    sealed partial class Painter {
        readonly PointF[] fallStrip=new PointF[3];
        void DrawFallingFrame(Graphics g,Pet p,Bitmap frame,Rectangle dst,FallPose pose){
            for(int i=0;i<dst.Width;i+=8){
                V a=new V(dst.Left+i,dst.Top)+pose.Offset(p,dst.Left+i);
                V b=new V(dst.Left+i+8,dst.Top)+pose.Offset(p,dst.Left+i+8);
                fallStrip[0]=a.Point;fallStrip[1]=b.Point;fallStrip[2]=(a+new V(0,dst.Height)).Point;
                g.DrawImage(frame,fallStrip,new Rectangle(i,0,8,dst.Height),GraphicsUnit.Pixel);
            }
        }

        void DrawRestingLeg(Graphics g,Pet p,Foot f,FallPose pose,bool foreground){
            bool bird=p.Kind==PetKind.Crow,rat=p.Kind==PetKind.Rat,dog=p.Kind==PetKind.Dog;
            bool front=f.Offset.X>0,near=f.Offset.Y*Math.Cos(p.Body)>0;
            double fold=bird?(near?pose.Hindpaw:pose.Forepaw):front?pose.Forepaw:pose.Hindpaw;
            if(foreground&&((!near&&!bird)||fold<=0))return;
            V root=p.Attach(f.Offset.X,f.Offset.Y*.83,bird?11:11.5);
            root+=pose.Offset(p,root.X);
            double side=Math.Sign(f.Offset.Y);
            V baseFoot=FootTip(f,rat?0:-1,0,bird?1.1:rat?0:1);
            // Keep the front contact near its original footprint as the shoulder pitches forwards.
            double forward=bird?(near?7:-6):front?pose.FrontFootTarget(p,f):f.Offset.X+(dog?-1:1);
            double across=bird?(near?10:13):Math.Abs(f.Offset.Y)+1;
            V onGround=p.Attach(forward,side*across,0);
            if(!front&&!bird){
                // Once the haunch comes down the hind feet gather beneath it.
                V hipShift=pose.Offset(p,p.Attach(f.Offset.X,0,0).X);
                onGround+=new V(hipShift.X*.85,hipShift.Y*.72)*pose.Hips;
            }
            if(bird){
                // After the wing catches the fall the breast rolls onto one side.
                // Each ankle tucks separately, then its toes point up beyond the feathers.
                double tuck=Pet.Ease((p.FallFraction-(near?.44:.57))/.40)*
                    (1-Pet.Ease((p.RiseFraction-(near?.16:.02))/.38));
                onGround+=new V(Math.Cos(p.Body)*(near?1:-3)*tuck,-(near?20:18)*tuck);
            }
            V end=baseFoot+(onGround-baseFoot)*fold;
            Color coat=Paw(p,bird?(near?Color.FromArgb(48,52,59):Color.FromArgb(65,69,75)):
                rat?Color.FromArgb(228,166,162):dog?(near?PetOptions.Defaults[10]:Color.FromArgb(133,86,61)):
                (near?Color.FromArgb(182,189,195):Color.FromArgb(162,171,179)));
            V knee=(root+end)*.5;
            if(!bird&&!front)knee=p.Attach(f.Offset.X+3.6,f.Offset.Y,7.2)+pose.Offset(p,root.X)*.5;
            knee+=new V(Math.Cos(p.Body)*(bird?-6:front?-5:4)*fold,(bird?3:2)*fold);
            if(foreground){
                // Reveal the paw past the silhouette first, then the bent lower leg.
                double show=Pet.Ease(fold);
                if(!rat){
                    if(bird||!front)Stroke(g,coat,bird?2:3.2f,end+(knee-end)*show,end);
                }
            }else if(!rat){
                Stroke(g,coat,bird?2:4,root,knee,end);
            }
            if(bird){
                for(int toe=-1;toe<=1;toe++){
                    V flat=FootTip(f,toe==0?4.5:3.8,toe*1.8,0)-baseFoot;
                    V curled=new V(Math.Cos(p.Body)*(toe==0?4:2)+side*toe*2,-4+Math.Abs(toe));
                    Stroke(g,coat,1.4f,end,end+flat*(1-fold)+curled*fold);
                }
            }else{
                if(!rat&&front){
                    V toes=end+new V(Math.Cos(p.Body)*1.2*fold,Math.Sin(p.Body)*Pet.K*1.2*fold);
                    Stroke(g,coat,3,end,toes);end=toes;
                }
                Pad(g,end,rat?2.8:2.65,rat?2.6:1.7,coat);
            }
        }
        void DrawBracingWing(Graphics g,Pet p,FallPose pose){
            double spread=pose.Wing;if(spread<=.003)return;
            double side=Math.Cos(p.Body)>0?1:-1;
            V shoulder=p.Attach(3,side*4,13);shoulder+=pose.Offset(p,shoulder.X);
            V elbow=shoulder+new V(-side*(6+4*spread),2+4*spread);
            V tip=shoulder+new V(-side*(8+15*spread),2+11*spread);
            Color coat=(palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults)[6];
            Color wing=Shift(Color.FromArgb(39,46,56),PetOptions.Defaults[6],coat);
            Feather(g,wing,shoulder,elbow+new V(side*3,spread*3),tip);
            Feather(g,wing,shoulder,tip,elbow-new V(0,3*spread));
        }
        void DrawDizzy(Graphics g,Pet p){
            if(p.FallFraction<=0||p.RiseFraction>=1){DrawAnimal(g,p);return;}
            g.SmoothingMode=SmoothingMode.None;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            var pose=new FallPose(p);
            drawFeet.Clear();drawFeet.AddRange(p.Feet);drawFeet.Sort((a,b)=>a.Pos.Y.CompareTo(b.Pos.Y));
            foreach(var foot in drawFeet)DrawRestingLeg(g,p,foot,pose,false);
            DrawTorso(g,p,0,pose);
            if(p.Kind==PetKind.Crow)DrawBracingWing(g,p,pose);
            foreach(var foot in drawFeet)DrawRestingLeg(g,p,foot,pose,true);
        }
    }
}
