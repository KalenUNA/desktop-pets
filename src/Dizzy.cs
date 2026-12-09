using System;
using System.Drawing;

namespace DeskTrio {
    // Ignore jitter and one-way flings. Count substantial changes of direction while held.
    sealed class CarryShake {
        V anchor,lastDirection;
        double anchorTime,lastSample,firstTurn;
        int turns;
        public bool Triggered {get;private set;}
        public void Begin(V at,double now){
            anchor=at;anchorTime=lastSample=now;
            lastDirection=new V();turns=0;Triggered=false;
        }
        public void Sample(V at,double now){
            if(Triggered)return;
            if(now-lastSample>.38){Begin(at,now);return;}
            lastSample=now;
            V stroke=at-anchor;
            if(stroke.Length<17)return;
            double elapsed=Math.Max(.012,now-anchorTime);
            anchor=at;anchorTime=now;
            if(stroke.Length/elapsed<117){turns=0;lastDirection=new V();return;}
            V direction=stroke.Unit;
            if(now-firstTurn>1.25)turns=0;
            if(direction.X*lastDirection.X+direction.Y*lastDirection.Y<-.48){
                if(turns==0)firstTurn=now;
                if(++turns>=3)Triggered=true;
            }
            lastDirection=direction;
        }
    }

    sealed partial class Pet {
        public bool Shaken;
        double staggerHeading;
        public const double DizzyContact=.55;
        const double FallStart=.98;
        const double DownAt=FallStart+1.15;
        const double RiseAt=DownAt+1.60;
        const double Recovered=RiseAt+1.50;
        public void BeginDizzy(){
            Stop();Job=Job.Dizzy;Phase=Phase.Move;Time=0;
            Start=Target=Pos;staggerHeading=Math.Cos(Body)>=0?.32:Math.PI-.32;
        }
        public double FallFraction {get{return Clamp((Time-FallStart)/(DownAt-FallStart),0,1);}}
        public double RiseFraction {get{return Clamp((Time-RiseAt)/(Recovered-RiseAt),0,1);}}
        void Stagger(double dt,Size bounds){
            if(Time< FallStart){
                double stride=Math.Sin(Time*13);
                Body=Turn(Body,staggerHeading+.38*stride,dt*7);
                Head=Turn(Head,staggerHeading+.88*Math.Sin(Time*14+.6),dt*12);
                speed=(Kind==PetKind.Rat?51:42)*(1-Ease((Time-.72)/.25));
                V forward=new V(Math.Cos(staggerHeading),K*Math.Sin(staggerHeading));
                V sideways=new V(-Math.Sin(staggerHeading),K*Math.Cos(staggerHeading));
                Pos=Keep(Pos+(forward+sideways*(1.35*stride))*speed*dt,bounds);
                Step(dt,(Pos-Start).Length>8);
            }else{
                speed=0;SettleFeet(dt);
                double side=Math.Cos(staggerHeading)>0?1:-1;
                // The cheek settles sideways first. On waking the animal lifts and looks ahead.
                double rest=Ease(FallFraction/.75)*(1-Ease(RiseFraction/.45));
                double neckTurn=Kind==PetKind.Rat?.95:Kind==PetKind.Cat?.50:-.40;
                Head=Turn(Head,staggerHeading+side*neckTurn*rest,dt*2.6);
                if(Time>=Recovered)Stop();
            }
        }
    }

    sealed partial class Painter {
        // Two visible pupil centres per atlas cell, in half pixels; 255 means occluded.
        static readonly byte[] eyeMap=ReadEyeMap();
        static byte[] ReadEyeMap(){
            using(var stream=typeof(Painter).Assembly.GetManifestResourceStream("eyes.bin"))
            using(var reader=new System.IO.BinaryReader(stream)){
                if(stream.Length!=3*18*32*4)throw new System.IO.InvalidDataException("Eye map dimensions");
                return reader.ReadBytes((int)stream.Length);
            }
        }
        static int EyeIndex(PetKind kind,int column,int row){return (((int)kind*18+row)*32+column)*4;}
        sealed partial class PoseAtlas {
            static readonly Color fur=Color.FromArgb(182,189,195),feather=Color.FromArgb(53,60,70),beak=Color.FromArgb(32,38,46);
            void RestoreEyeFeathersOrFur(Bitmap frame,int column,int row){
                int start=EyeIndex(kind,column,row);
                for(int j=start;j<start+4;j+=2){
                    if(eyeMap[j]==255)continue;
                    double cx=eyeMap[j]*.5,cy=eyeMap[j+1]*.5;
                    int radius=kind==PetKind.Cat?4:3;
                    int x0=(int)cx-radius,y0=(int)cy-radius;
                    for(int y=y0;y<=y0+2*radius;y++){
                        // Extend that scanline's natural feather/beak boundary through the removed eye.
                        int left=(int)Math.Floor(cx-Math.Sqrt(Math.Max(0,(radius+.15)*(radius+.15)-(y+.5-cy)*(y+.5-cy)))-.5);
                        int right=(int)Math.Ceiling(2*cx-left-1);
                        Color fromLeft=fur,fromRight=fur;
                        if(kind==PetKind.Crow){
                            fromLeft=AdjacentCrowColor(frame,left,y,-1);
                            fromRight=AdjacentCrowColor(frame,right,y,1);
                        }
                        for(int x=x0;x<=x0+2*radius;x++){
                            double dx=x+.5-cx,dy=y+.5-cy;
                            if(dx*dx+dy*dy>(radius+.15)*(radius+.15))continue;
                            Color original=frame.GetPixel(x,y);
                            if(original.A==0)continue;
                            Color color=x-left<right-x?fromLeft:fromRight;
                            if(color.IsEmpty)color=fromLeft.IsEmpty?fromRight:fromLeft;
                            if(color.IsEmpty)color=feather;
                            if(color.ToArgb()!=original.ToArgb())frame.SetPixel(x,y,Color.FromArgb(original.A,color));
                        }
                    }
                }
            }
            static Color AdjacentCrowColor(Bitmap frame,int x,int y,int direction){
                for(int i=0;i<3;i++,x+=direction){
                    Color sample=frame.GetPixel(x,y);
                    if(sample.A==255&&sample.R==53&&sample.B==70)return feather;
                    if(sample.A==255&&sample.R==32&&sample.B==46)return beak;
                }
                return Color.Empty;
            }
        }
        readonly Pen crowSpiralEdge=new Pen(Color.FromArgb(135,146,155),2.45f);
        readonly Pen largeSpiralInk=new Pen(Color.Black,1.4f);
        void DrawAtlasEyes(Graphics g,Pet pet,int column,int row,Rectangle dst,double bend,FallPose? fall){
            PetKind kind=pet.Kind;
            int index=EyeIndex(kind,column,row);
            bool large=kind==PetKind.Cat||kind==PetKind.Crow;
            double vertical=kind==PetKind.Crow?1.58:1.44,horizontal=vertical;
            bool nearEyeOnly=false;
            if(large&&eyeMap[index+2]!=255){
                double separation=new V(eyeMap[index]-eyeMap[index+2],eyeMap[index+1]-eyeMap[index+3]).Length*.5;
                nearEyeOnly=separation<4.5; // The far pupil is only a sliver in these profiles.
                if(!nearEyeOnly)horizontal=Math.Min(horizontal,Math.Max(.60,(separation-1.4)/7.6));
            }
            for(int j=index;j<index+(nearEyeOnly?2:4);j+=2){
                if(eyeMap[j]==255)continue;
                V at=new V(dst.X+eyeMap[j]*.5,dst.Y+eyeMap[j+1]*.5);
                V eye=BendPoint(at,dst.Top,bend);
                if(fall.HasValue)eye+=fall.Value.Offset(pet,at.X);
                if(!large){Spiral(g,eye);continue;}
                for(int i=0;i<spiralPoints.Length;i++){
                    V offset=spiralOffsets[i];
                    spiralPoints[i]=(eye+new V(offset.X*horizontal,offset.Y*vertical)).Point;
                }
                if(kind==PetKind.Crow)g.DrawLines(crowSpiralEdge,spiralPoints);
                g.DrawLines(largeSpiralInk,spiralPoints);
            }
        }
        readonly PointF[] spiralPoints=new PointF[25];
        static readonly V[] spiralOffsets=SpiralOffsets();
        static V[] SpiralOffsets(){
            var points=new V[25];
            for(int i=0;i<points.Length;i++){
                double u=i/24.0,a=10*u;
                points[i]=new V(Math.Cos(a),Math.Sin(a))*(3.8*u);
            }
            return points;
        }
        void Spiral(Graphics g,V eye){
            for(int i=0;i<spiralPoints.Length;i++)spiralPoints[i]=(eye+spiralOffsets[i]).Point;
            g.DrawLines(Pens.Black,spiralPoints);
        }
    }
}
