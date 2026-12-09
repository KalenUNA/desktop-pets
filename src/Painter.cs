using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskTrio {
    sealed partial class Painter:IDisposable {
        readonly Dictionary<PetKind,PoseAtlas> atlases=new Dictionary<PetKind,PoseAtlas>();
        readonly Dictionary<int,SolidBrush> brushes=new Dictionary<int,SolidBrush>();
        PetOptions palette;
        static Color Shift(Color src,Color from,Color to){
            return Color.FromArgb((int)Pet.Clamp(src.R+to.R-from.R,0,255),(int)Pet.Clamp(src.G+to.G-from.G,0,255),(int)Pet.Clamp(src.B+to.B-from.B,0,255));
        }
        public void SetPalette(PetOptions options){
            foreach(var atlas in atlases.Values)atlas.Dispose();
            atlases.Clear();palette=options;
        }
        public void ReleaseAtlas(PetKind kind){
            PoseAtlas atlas;
            if(atlases.TryGetValue(kind,out atlas)){atlases.Remove(kind);atlas.Dispose();}
        }
        // Keep one indexed sheet per visible species and expand only the current pose for GDI.
        sealed partial class PoseAtlas:IDisposable {
            readonly Stream source;
            readonly Bitmap sheet;
            Bitmap frame;
            int lastColumn=-1,lastRow=-1;
            readonly PetKind kind;
            bool lastBareEyes;
            readonly Dictionary<int,int> tint;
            readonly int[] rowPixels;
            readonly Color originalBody,originalInk,newBody,newInk;
            public PoseAtlas(PetKind kind,PetOptions options){
                this.kind=kind;
                source=Assembly.GetExecutingAssembly().GetManifestResourceStream(kind.ToString().ToLowerInvariant()+".png");
                try{
                    sheet=new Bitmap(source);
                    int k=(int)kind*3;
                    originalBody=PetOptions.Defaults[k];originalInk=PetOptions.Defaults[k+2];
                    if(options==null||!options.UseColors)return;
                    newBody=options.Colors[k];newInk=options.Colors[k+2];
                    if(newBody==originalBody&&newInk==originalInk)return;
                    tint=new Dictionary<int,int>();rowPixels=new int[96];
                }catch{Dispose();throw;}
            }
            void TintFrame(Bitmap bitmap){
                var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
                try{
                    for(int y=0;y<bitmap.Height;y++){
                        IntPtr address=IntPtr.Add(data.Scan0,y*data.Stride);
                        Marshal.Copy(address,rowPixels,0,rowPixels.Length);
                        for(int x=0;x<rowPixels.Length;x++){
                            int pixel=rowPixels[x],value;if((pixel>>24)==0)continue;
                            if(!tint.TryGetValue(pixel,out value)){
                                Color c=Color.FromArgb(pixel);
                                double w=Pet.Clamp((c.G-originalInk.G)/(double)(originalBody.G-originalInk.G),0,1);
                                Color dark=Shift(c,originalInk,newInk),body=Shift(c,originalBody,newBody);
                                int red=(int)(dark.R+(body.R-dark.R)*w),green=(int)(dark.G+(body.G-dark.G)*w),blue=(int)(dark.B+(body.B-dark.B)*w);
                                if(red==255&&green==0&&blue==255)blue=254;
                                tint[pixel]=value=Color.FromArgb(c.A,red,green,blue).ToArgb();
                            }
                            rowPixels[x]=value;
                        }
                        Marshal.Copy(rowPixels,0,address,rowPixels.Length);
                    }
                }finally{bitmap.UnlockBits(data);}
            }
            public Bitmap Frame(int column,int row,bool bareEyes){
                if(column!=lastColumn||row!=lastRow||bareEyes!=lastBareEyes){
                    Bitmap next=sheet.Clone(new Rectangle(column*96,row*72,96,72),PixelFormat.Format32bppArgb);
                    try{
                        if(bareEyes)RestoreEyeFeathersOrFur(next,column,row);
                        if(tint!=null)TintFrame(next);
                    }catch{next.Dispose();throw;}
                    if(frame!=null)frame.Dispose();
                    frame=next;lastColumn=column;lastRow=row;lastBareEyes=bareEyes;
                }
                return frame;
            }
            public void Dispose(){
                if(frame!=null)frame.Dispose();
                if(sheet!=null)sheet.Dispose();
                if(source!=null)source.Dispose();
            }
        }
        Color Paw(Pet p,Color original){
            if(palette==null||!palette.UseColors)return original;
            int i=(int)p.Kind*3+1;return Shift(original,PetOptions.Defaults[i],palette.Colors[i]);
        }
        SolidBrush Brush(Color c){SolidBrush b;if(!brushes.TryGetValue(c.ToArgb(),out b))brushes[c.ToArgb()]=b=new SolidBrush(c);return b;}
        void Pad(Graphics g,V p,double rx,double ry,Color c){g.FillEllipse(Brush(c),(float)(p.X-rx),(float)(p.Y-ry),(float)(2*rx),(float)(2*ry));}
        static V FootTip(Foot f,double forward,double left,double z){return f.Pos+new V(Math.Cos(f.Yaw)*forward-Math.Sin(f.Yaw)*left,Pet.K*(Math.Sin(f.Yaw)*forward+Math.Cos(f.Yaw)*left-z-f.Lift));}
        static void Stroke(Graphics g,Color c,float w,params V[] coords){using(var pen=new Pen(c,w)){pen.StartCap=pen.EndCap=LineCap.Round;for(int i=1;i<coords.Length;i++)g.DrawLine(pen,coords[i-1].Point,coords[i].Point);}}
        public void Draw(Graphics g,Pet p){DrawGround(g,p);DrawAnimal(g,p);}
        void DrawGround(Graphics g,Pet p){
            foreach(var firefly in p.Particles){
                double fade=Pet.Clamp((2.5-firefly.Age)/.7,.1,1);
                double glow=(2+.6*Math.Sin(firefly.Angle))*fade;
                Pad(g,firefly.Pos,glow,glow,Color.DarkOliveGreen);
                Pad(g,firefly.Pos,glow*.7,glow*.7,Color.Khaki);
            }
            foreach(Mark m in p.Marks){
                double r=m.Weight*Math.Min(1.75,.18+m.Life*.61);
                if(m.FromOutside==Season.Spring){
                    Pad(g,m.Pos,r*1.35,r,Color.LightPink);
                    if(m.Accent){Pad(g,m.Pos+new V(-1.5,-1),r,r,Color.MistyRose);Pad(g,m.Pos+new V(1,-1),.8,.8,Color.Khaki);}
                }else if(m.FromOutside==Season.Autumn&&m.Accent){
                    Stroke(g,Color.Peru,(float)r,m.Pos-new V(2,1),m.Pos+new V(2,0)); 
                }else{
                    Color ink=m.Snow?Color.FromArgb(216,225,229):Color.FromArgb(129,106,87);
                    V forward=new V(Math.Cos(m.Yaw),Pet.K*Math.Sin(m.Yaw));
                    V across=new V(-Math.Sin(m.Yaw),Pet.K*Math.Cos(m.Yaw));
                    if(p.Kind==PetKind.Crow&&r>.85){
                        V joint=m.Pos-forward*(.55*r);
                        using(var toe=new Pen(ink,(float)Math.Max(.7,r*.60))){
                            for(int i=-1;i<=1;i++)
                                g.DrawLine(toe,joint.Point,(m.Pos+(forward*(i==0?1.55:1.0)+across*i)*r).Point);
                        }
                    }else{
                        double scale=p.Kind==PetKind.Rat?.61:p.Kind==PetKind.Cat?.84:1;
                        Pad(g,m.Pos,r*scale,r*scale*.73,ink);
                        if(scale>=.8&&r>1.05){
                            V toes=m.Pos+forward*(1.35*r);
                            Pad(g,toes+across*(r*.70),r*.38,r*.36,ink);
                            Pad(g,toes-across*(r*.70),r*.38,r*.36,ink);
                        }
                    }
                }
            }
        }
        static double LandingPulse(double phase,double from,double to){
            if(phase<=from||phase>=to)return 0;
            return Math.Sin(Math.PI*(phase-from)/(to-from));
        }
        public void DrawLifted(Graphics g,Pet p,double lift,double elapsed,double sway,double landing=0){
            DrawGround(g,p);
            bool rigid=p.Kind==PetKind.Dog;
            double fall=Pet.Clamp(landing/(p.Job==Job.Dizzy?Pet.DizzyContact:rigid?1:.55),0,1);
            double airborne=1-fall*fall;
            double catchWeight=rigid?0:lift*LandingPulse(landing,.48,.73);
            double rebound=rigid?0:lift*LandingPulse(landing,.60,1);
            double held=lift*airborne;
            double bend=rigid?0:held*sway*.30;
            double tilt=-sway*held+Math.Cos(p.DrawBody)*(4*catchWeight-2*rebound);
            double swingX=held*sway*(rigid?.12:.33);
            double rise=(rigid?15:p.Kind==PetKind.Cat?24:p.Kind==PetKind.Crow?21:19)*held
                -1.6*catchWeight+(p.Kind==PetKind.Rat?4:5.5)*rebound;
            var pivot=p.Pos+new V(0,-26*airborne);
            var state=g.Save();
            using(var shape=new Matrix()){
                shape.Translate((float)(pivot.X+swingX),(float)(pivot.Y-rise));
                shape.Rotate((float)tilt);
                shape.Translate((float)-pivot.X,(float)-pivot.Y);
                g.MultiplyTransform(shape);
                // The body can rebound above the paws that have already caught the ground.
                bool planting=!rigid&&landing>.38&&landing<1;
                if(planting)shape.Invert();
                DrawAnimal(g,p,rigid?0:held,elapsed,bend,planting?shape:null,landing);
            }
            g.Restore(state);
        }

        readonly PointF[] plantedPoint=new PointF[1];
        readonly List<Foot> drawFeet=new List<Foot>(4);
        V PlantedDangle(Foot foot,V dangle,double top,double bend,Matrix toPose,double weight){
            if(weight<=0)return dangle;
            var anchor=FootTip(foot,0,0,0);
            plantedPoint[0]=anchor.Point;
            toPose.TransformPoints(plantedPoint);
            var planted=new V(plantedPoint[0].X,plantedPoint[0].Y)-BendPoint(anchor,top,bend);
            return dangle+(planted-dangle)*weight;
        }

        // Linearly join the bends at each strip boundary. Paws use the same map as the body.
        const int BendStrip=12;
        readonly PointF[] bentCorners=new PointF[3];
        static V BendPoint(V point,double top,double bend){
            if(bend==0)return point;
            double strip=Pet.Clamp((point.Y-top)/BendStrip,0,6);
            int start=(int)strip;
            double weight=(start*start+(2*start+1)*(strip-start))/36;
            return point+new V(bend*weight,0);
        }
        void DrawBentFrame(Graphics g,Bitmap frame,Rectangle dst,double bend){
            if(Math.Abs(bend)<.2){g.DrawImage(frame,dst,0,0,96,72,GraphicsUnit.Pixel);return;}
            for(int row=0;row<72;row+=BendStrip){
                var left=new V(dst.Left,dst.Top+row);
                bentCorners[0]=BendPoint(left,dst.Top,bend).Point;
                bentCorners[1]=BendPoint(left+new V(96,0),dst.Top,bend).Point;
                bentCorners[2]=BendPoint(left+new V(0,BendStrip),dst.Top,bend).Point;
                g.DrawImage(frame,bentCorners,new Rectangle(0,row,96,BendStrip),GraphicsUnit.Pixel);
            }
        }

        void DrawAnimal(Graphics g,Pet p,double held=0,double elapsed=0,double bend=0,Matrix toPose=null,double landing=0){
            g.SmoothingMode=SmoothingMode.None;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            drawFeet.Clear();drawFeet.AddRange(p.Feet);
            drawFeet.Sort((a,b)=>a.Pos.Y.CompareTo(b.Pos.Y));
            double topOfFrame=Math.Round(p.Pos.Y-p.PlayHop)-50;
            if(Math.Abs(bend)<.2)bend=0;
            foreach(Foot f in drawFeet){
                bool kicking=f.Offset.X>=0&&f.Offset.Y*Math.Cos(p.Body)>=0;
                V dangle=kicking?p.PlayPaw:new V();
                if(held>0){
                    double phase=elapsed*11+f.Offset.X*.09+f.Offset.Y*.20;
                    double reach=p.Kind==PetKind.Cat?(f.Offset.X<0?5:3):p.Kind==PetKind.Crow?3:2;
                    dangle=new V(held*(1.4*Math.Sin(phase)+bend*(f.Offset.X<0?.95:.55)),held*(reach+.8*Math.Cos(phase)));
                }
                if(toPose!=null){
                    bool first=p.Kind==PetKind.Crow?f.Offset.Y*Math.Cos(p.Body)>=0:f.Offset.X>0;
                    double contactAt=first?.53:.67;
                    double plant=Pet.Ease((landing-contactAt+.15)/.15);
                    dangle=PlantedDangle(f,dangle,topOfFrame,bend,toPose,plant);
                }
                if(p.Kind==PetKind.Rat){Pad(g,BendPoint(FootTip(f,0,0,0),topOfFrame,bend)+dangle,2.8,2.6,Paw(p,Color.FromArgb(228,166,162)));continue;}
                bool near=f.Offset.Y*Math.Cos(p.Body)>0;
                if(p.Kind==PetKind.Crow){
                    Color col=Paw(p,near?Color.FromArgb(48,52,59):Color.FromArgb(65,69,75));
                    V top=BendPoint(p.Attach(.8,f.Offset.Y,11),topOfFrame,bend);
                    V heel=BendPoint(FootTip(f,-1,0,1.1),topOfFrame,bend)+dangle;
                    V joint=(top+heel)*.5+new V(-Math.Cos(p.Body),-.6);
                    Stroke(g,col,2,top,joint,heel);double tuck=1-.4*Math.Min(1,f.Lift/2.45);
                    Stroke(g,col,1.5f,heel,BendPoint(FootTip(f,4.5*tuck,-1.65*tuck,0),topOfFrame,bend)+dangle);
                    Stroke(g,col,1.5f,heel,BendPoint(FootTip(f,4*tuck,1.8*tuck,0),topOfFrame,bend)+dangle);
                    Stroke(g,col,1.4f,heel,BendPoint(FootTip(f,-2.5*tuck,.3,0),topOfFrame,bend)+dangle);continue;
                }
                Color coat=Paw(p,p.Kind==PetKind.Dog?(near?PetOptions.Defaults[10]:Color.FromArgb(133,86,61)):
                    (near?Color.FromArgb(182,189,195):Color.FromArgb(162,171,179)));
                V root=BendPoint(p.Attach(f.Offset.X,f.Offset.Y*.83,11.5),topOfFrame,bend);
                V end=BendPoint(FootTip(f,-1,0,1),topOfFrame,bend)+dangle;
                if(f.Offset.X<0){V knee=BendPoint(p.Attach(f.Offset.X+3.6,f.Offset.Y,7.2),topOfFrame,bend);
                    V hock=knee+(end-knee)*.60+new V(-2.8*Math.Cos(p.Body),-1.4);
                    Stroke(g,coat,4.7f,root,knee);Stroke(g,coat,3.2f,knee,hock,end);
                } else Stroke(g,coat,3.3f,root,(root+end)*.5+new V(-.8*Math.Cos(p.Body),-.5),end);
                Pad(g,BendPoint(FootTip(f,1,0,.6),topOfFrame,bend)+dangle,2.65,1.7,coat);
            }
            if(p.PickupAngle!=0){
                var posture=g.Save();V pivot=p.ShoulderPivot;
                g.TranslateTransform((float)pivot.X,(float)pivot.Y);
                g.RotateTransform((float)(p.PickupAngle*180/Math.PI));
                g.TranslateTransform((float)-pivot.X,(float)-pivot.Y);
                DrawTorso(g,p,bend);g.Restore(posture);
            }else DrawTorso(g,p,bend);
        }
        void DrawTorso(Graphics g,Pet p,double bend,FallPose? fall=null){
            if(p.Kind==PetKind.Dog){DrawDog(g,p,fall);DrawPosedCall(g,p,fall);return;}
            int colIndex=(((int)Math.Round(p.Body*32/(2*Math.PI))%32)+32)%32;
            int row=(int)Pet.Clamp(Math.Round(Pet.Wrap(p.Head-p.Body)/(Math.PI/9))+4,0,8)+(p.Lean>.5?9:0);
            var dst=new Rectangle((int)Math.Round(p.Pos.X+p.PlayReach.X)-48,(int)Math.Round(p.Pos.Y+p.PlayReach.Y-p.PlayHop)-50,96,72);
            PoseAtlas atlas;
            if(!atlases.TryGetValue(p.Kind,out atlas))atlases[p.Kind]=atlas=new PoseAtlas(p.Kind,palette);
            bool dizzy=p.Shaken||p.Job==Job.Dizzy;
            var frame=atlas.Frame(colIndex,row,dizzy&&(p.Kind==PetKind.Cat||p.Kind==PetKind.Crow));
            if(fall.HasValue)DrawFallingFrame(g,p,frame,dst,fall.Value);
            else DrawBentFrame(g,frame,dst,bend);
            if(dizzy)DrawAtlasEyes(g,p,colIndex,row,dst,bend,fall);
            DrawPosedCall(g,p,fall);
        }
        void DrawPosedCall(Graphics g,Pet p,FallPose? fall){
            if(p.CallStrength<.09)return;
            if(!fall.HasValue){DrawCall(g,p);return;}
            var state=g.Save();
            V offset=fall.Value.Offset(p,p.Tip.X);
            g.TranslateTransform((float)offset.X,(float)offset.Y);
            DrawCall(g,p);g.Restore(state);
        }
        void DrawCall(Graphics g,Pet p){
            double voice=p.CallStrength;if(voice<.09)return;
            double yaw=p.DrawHead;V forward=new V(Math.Cos(yaw),Pet.K*Math.Sin(yaw));
            V tip=p.Tip+p.PlayReach+new V(0,-p.PlayHop);
            Color[] colors=palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults;
            Color ink=colors[3*(int)p.Kind+2];
            // From behind, the crown hides the jaw. Sound still travels forward.
            if(Math.Sin(yaw)>-.48||Math.Abs(forward.X)>.53){
                V hinge=tip-forward*(p.Kind==PetKind.Crow?15:5);
                V down=new V(0,voice*(p.Kind==PetKind.Crow?6:p.Kind==PetKind.Dog?5:p.Kind==PetKind.Cat?3:1.4));
                if(p.Kind==PetKind.Crow){
                    V jawTip=tip-forward*1.7+down;
                    V side=new V(-forward.Y,forward.X).Unit*(1.25+Math.Abs(forward.Y));
                    Feather(g,ink,hinge-side,hinge+side,jawTip);
                    if(Math.Abs(forward.X)<.48){
                        V half=new V(2.3,0);
                        Feather(g,ControlPaintDark(ink),tip-half,tip+half,jawTip);
                    }
                }else{
                    if(p.Kind!=PetKind.Rat){
                        V opening=tip-forward*2+down*.54;
                        Pad(g,opening,p.Kind==PetKind.Dog?2.8:1.7,Math.Max(.7,down.Y*.52),ink);
                    }
                    Stroke(g,ink,p.Kind==PetKind.Dog?2.8f:1.5f,hinge,hinge+forward*2+down,tip-forward+down);
                    if(p.Kind==PetKind.Rat)Pad(g,tip+forward*voice+new V(0,1),1.8,1.4,Color.FromArgb(230,173,173));
                }
            }
            V axis=forward.Unit,across=new V(-axis.Y,axis.X);
            int rays=p.Kind==PetKind.Rat?2:3;
            for(int i=0;i<rays;i++){
                double spread=i-(rays-1)*.5;
                V ray=(axis+across*(spread*.45)).Unit;
                V from=tip+ray*(5+3*voice)+across*spread*2;
                V to=from+ray*(2+voice*(p.Kind==PetKind.Rat?2:4));
                Stroke(g,Color.FromArgb(173,126,68),1.8f,from,to);
            }
        }
        public void DrawResident(Graphics g,Pet p,Size world){
            DrawGround(g,p);
            if(p.Job==Job.Dizzy){DrawDizzy(g,p);return;}
            if(p.Kind==PetKind.Cat&&p.BedMask!=null&&p.Job==Job.Habitat&&
                (p.Act==HabitatAct.SeekBed||p.Act==HabitatAct.CatNap||p.Act==HabitatAct.LeaveBed)){
                DrawCatAtIcon(g,p,world);return;
            }
            if(p.Phase==Phase.AtTarget&&(p.Act==HabitatAct.NestRest||p.Act==HabitatAct.CatNap||p.Act==HabitatAct.Doze)){
                DrawSleeping(g,p,world);return;
            }
            if(p.Phase==Phase.AtTarget&&(p.Act==HabitatAct.Bury||p.Act==HabitatAct.Unbury||p.Act==HabitatAct.Chew)){
                DrawDogAtBone(g,p);return;
            }
            if(p.Act==HabitatAct.RestInside)return;
            if(p.Act==HabitatAct.EnterHole||p.Act==HabitatAct.LeaveHole){DrawDivingRat(g,p,world);return;}
            DrawAnimal(g,p);
        }
        void SleepMark(Graphics g,V at,double time){
            V a=at+new V(0,-(int)(time*3)%5);
            Stroke(g,Color.SlateGray,1,a,a+new V(3,0),a+new V(0,2),a+new V(3,2));
            if(time%.95>.35){a+=new V(5,-3);Stroke(g,Color.SlateGray,1,a,a+new V(4,0),a+new V(0,3),a+new V(4,3));}
        }
        void DrawBurrowMouth(Graphics g,V mouth,double size){
            Pad(g,mouth,14*size+.1,8*size+.1,Color.FromArgb(109,98,88));
            Pad(g,mouth+new V(0,-.6),12*size+.1,6*size+.1,Color.FromArgb(62,57,56));
        }
        public void DrawHabitat(Graphics g,Pet p,Size world){
            if(p.Kind==PetKind.Rat){
                if(p.HasHole)DrawBurrowMouth(g,p.Hole(world,false),1);
                if(p.HasTunnelExit)DrawBurrowMouth(g,p.Hole(world,true),1);
                if(p.Act==HabitatAct.DigHole&&p.Phase==Phase.AtTarget&&
                    !(p.UsingTunnelExit?p.HasTunnelExit:p.HasHole))
                    DrawBurrowMouth(g,p.Hole(world),Pet.Ease(p.Time/1.4));
            }
            if(p.HasBurial)Pad(g,p.BuriedAt,5,1.7,Color.FromArgb(153,124,98));
            if(p.Job!=Job.Habitat)return;
            if(p.Kind!=PetKind.Dog||p.Act==HabitatAct.Doze)return;
            if(p.Phase==Phase.AtTarget&&(p.Act==HabitatAct.Bury||p.Act==HabitatAct.Unbury||p.Act==HabitatAct.Chew))return;
            if(p.Act==HabitatAct.Unbury)return;
            DrawBone(g,p.Act==HabitatAct.CarryBone||p.Act==HabitatAct.Chew?p.Tip:p.HabitatProp);
        }
        void DrawBone(Graphics g,V bone){
            V axis=new V(4,-1.5);
            Stroke(g,Color.Wheat,2.8f,bone-axis,bone+axis);
            foreach(int sign in new[]{-1,1}){V end=bone+axis*sign;Pad(g,end-new V(0,1),1.6,1.6,Color.Ivory);Pad(g,end+new V(.6,1.1),1.5,1.4,Color.Wheat);}
        }
        public void Twig(Graphics g,V center,int direction){
            V a=center+new V(-11*direction,3),b=center+new V(4*direction,-1),c=center+new V(12*direction,-4);
            Stroke(g,Color.FromArgb(100,74,57),1.6f,a,b,c);
            Stroke(g,Color.FromArgb(144,107,73),1.2f,b,b+new V(2*direction,-4));
        }
        static void DrawNestIcon(Graphics g,NestIcon item,int x,int y){
            var state=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(item.Image,new Rectangle(x,y,10,10),0,0,NestIcon.Side,NestIcon.Side,GraphicsUnit.Pixel);
            g.Restore(state);
        }
        public void DrawFind(Graphics g,NestIcon item,V at,int side){
            if(item==null){Twig(g,at,side);return;}
            const int size=10;
            // The beak holds one edge. Facing left never mirrors text or logos.
            DrawNestIcon(g,item,(int)Math.Round(at.X)+(side<0?-size+1:-1),(int)Math.Round(at.Y)-size/2);
        }
        void DrawNestPiece(Graphics g,NestIcon item,V at,double angle){
            var state=g.Save();
            g.TranslateTransform((float)Math.Round(at.X),(float)Math.Round(at.Y));
            g.RotateTransform((float)angle);
            if(item!=null)DrawNestIcon(g,item,-5,-5);
            else{
                Color bark=Color.FromArgb(114,82,56),tip=Color.FromArgb(169,126,82);
                Stroke(g,bark,2,new V(-12,2),new V(0,0),new V(11,2));
                Stroke(g,tip,1,new V(-6,1),new V(1,-1),new V(8,0));
                Stroke(g,bark,1,new V(1,0),new V(5,-4));
            }
            g.Restore(state);
        }
        public void DrawNestPlacement(Graphics g,Pet p,Size world){
            double progress=Pet.Ease(p.Time/.6);
            int side=Math.Cos(p.Head)>=0?1:-1;
            V held=p.Tip+new V(side>0?4:-4,0);
            V at=held+(p.NestDrop(world)-held)*progress;
            double crooked=progress*(1-Pet.Ease((p.Time-1.06)/.22));
            DrawNestPiece(g,p.Treasure,at+new V(3*crooked,-crooked),Pet.NestAngle(p.NestNextSlot)*progress+18*crooked);
        }
        public void DrawNest(Graphics g,V center,List<NestIcon> finds){
            for(int i=0;i<finds.Count;i++)
                DrawNestPiece(g,finds[i],center+Pet.NestSlot(i),Pet.NestAngle(i));
        }
        public void DrawFoodContest(Graphics g,V center,double time){
            for(int i=0;i<3;i++){
                double travel=(time*4.8+i/3.0)%1;
                int side=i==1?-1:1;
                V at=center+new V(side*(4+(i+2)*travel),-4-9*Math.Sin(Math.PI*travel));
                Pad(g,at,i==2?.9:1.3,1,Color.Wheat);
            }
        }
        public void HeldPaper(Graphics g,Pet p,Color color){
            V tip=p.Tip;int side=Math.Cos(p.DrawHead)>=0?1:-1;
            int flutter=(int)Math.Round(Math.Sin(p.LifeClock*9)*1.5);
            V b=tip+new V(side*15,2+flutter),c=b+new V(-side*2,12),d=tip+new V(-side,10);
            g.FillPolygon(Brush(color),new[]{tip.Point,b.Point,c.Point,d.Point});
            g.FillPolygon(Brush(ControlPaintDark(color)),new[]{c.Point,(c+new V(-side*4,-1)).Point,(c+new V(side,-4)).Point});
            Stroke(g,ControlPaintDark(color),1,tip+new V(side*3,4),tip+new V(side*10,5+flutter));
        }
        static Color ControlPaintDark(Color c){return Color.FromArgb(c.R*3/4,c.G*3/4,c.B*3/4);}
        void DrawDog(Graphics g,Pet p,FallPose? fall=null){
            var colors=palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults;
            Color coat=colors[9],ear=Shift(Color.FromArgb(129,78,53),PetOptions.Defaults[9],coat),ink=colors[11];
            Color cream=Color.FromArgb(247,224,188);
            V up=p.PlayReach+new V(0,-p.PlayHop),hip=p.Attach(-8,0,13)+up,chest=p.Attach(8,0,14)+up;
            double wag=p.Greeting?1.75*Math.Sin(p.LifeClock*16):Math.Sin(p.LifeClock*(p.Phase==Phase.Move?10:5));
            V tail=p.Attach(-17,0,14)+up,tip=p.Attach(-24,5*wag,23)+up;
            V middle=p.Attach(-21,3*wag,17)+up;
            if(fall.HasValue){
                FallPose pose=fall.Value;
                hip+=pose.Offset(p,hip.X);chest+=pose.Offset(p,chest.X);
                tail+=pose.Offset(p,tail.X);middle+=pose.Offset(p,middle.X);tip+=pose.Offset(p,tip.X);
            }
            Stroke(g,coat,6,tail,middle,tip);Pad(g,tip,2.6,2.9,cream);
            Stroke(g,coat,18,hip,chest);
            V head=p.Attach(12+2*p.Lean,0,21-p.Lean)+up;
            if(fall.HasValue)head+=fall.Value.Offset(p,head.X);
            double c=Math.Cos(p.Head),s=Math.Sin(p.Head);
            Func<double,double,double,V> at=(f,l,z)=>head+new V(c*f-s*l,Pet.K*(s*f+c*l-z));
            double near=c>=0?1:-1;
            Pad(g,at(-3,-near*7,1),4.4,6.5,ear);
            Pad(g,head,10.3,9.1,coat);
            if(s>-.87){
                Pad(g,at(9,0,-2),6.3,4.6,cream);
                Pad(g,at(14,0,.4),3,2.3,ink);
                foreach(int side in new[]{-1,1}){
                    if(s*.63+side*c*.78>-.12){
                        V eye=at(6,side*5.7,4);
                        if(p.Shaken||p.Job==Job.Dizzy)Spiral(g,eye);
                        else Pad(g,eye,1.55,1.75,ink);
                    }
                }
            }
            V root=at(-2,near*7,5),end=at(-4,near*9,-4);
            Stroke(g,ear,6.8f,root,end);Pad(g,end,3.5,3.8,ear);
        }
        public Bitmap Postcard(PetKind kind){
            using(var small=new Bitmap(90,52)){
                using(var g=Graphics.FromImage(small)){g.Clear(Color.FromArgb(174,194,190));Draw(g,new Pet(kind,new V(45,38),1));}
                var result=new Bitmap(180,104);
                using(var g=Graphics.FromImage(result)){g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(small,new Rectangle(0,0,180,104));}
                return result;
            }
        }
        public void Dispose(){crowSpiralEdge.Dispose();largeSpiralInk.Dispose();if(bedCover!=null)bedCover.Dispose();if(diveGraphics!=null)diveGraphics.Dispose();if(diveSprite!=null)diveSprite.Dispose();foreach(var a in atlases.Values)a.Dispose();foreach(var b in brushes.Values)b.Dispose();}
    }
}
