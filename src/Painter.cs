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
        sealed class PoseAtlas:IDisposable {
            readonly Stream source;
            readonly Bitmap sheet;
            Bitmap frame;
            int lastColumn=-1,lastRow=-1;
            readonly Dictionary<int,int> tint;
            readonly int[] rowPixels;
            readonly Color originalBody,originalInk,newBody,newInk;
            public PoseAtlas(PetKind kind,PetOptions options){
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
            public Bitmap Frame(int column,int row){
                if(column!=lastColumn||row!=lastRow){
                    Bitmap next=sheet.Clone(new Rectangle(column*96,row*72,96,72),PixelFormat.Format32bppArgb);
                    if(tint!=null){try{TintFrame(next);}catch{next.Dispose();throw;}}
                    if(frame!=null)frame.Dispose();
                    frame=next;lastColumn=column;lastRow=row;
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
                double r=Math.Min(1.9,.38+m.Life*.51);
                if(m.FromOutside==Season.Spring){
                    Pad(g,m.Pos,r*1.35,r,Color.LightPink);
                    if(m.Accent){Pad(g,m.Pos+new V(-1.5,-1),r,r,Color.MistyRose);Pad(g,m.Pos+new V(1,-1),.8,.8,Color.Khaki);}
                }else if(m.FromOutside==Season.Autumn&&m.Accent){
                    Stroke(g,Color.Peru,(float)r,m.Pos-new V(2,1),m.Pos+new V(2,0));
                }else{
                    Color ink=m.Snow?Color.WhiteSmoke:Color.SaddleBrown;
                    Pad(g,m.Pos,r,r*.74,ink);
                    if(m.Snow)Pad(g,m.Pos+new V(2*Math.Cos(m.Yaw),2*Pet.K*Math.Sin(m.Yaw)),r*.52,r*.5,Color.LightSteelBlue);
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
            double fall=Pet.Clamp(landing/(rigid?1:.55),0,1);
            double airborne=1-fall*fall;
            double catchWeight=rigid?0:lift*LandingPulse(landing,.48,.73);
            double rebound=rigid?0:lift*LandingPulse(landing,.60,1);
            double held=lift*airborne;
            double stretch=p.Kind==PetKind.Cat?.14:p.Kind==PetKind.Rat?.09:.10;
            double height=rigid?1:(1+stretch*held)/(1+.043*catchWeight);
            double idleSway=rigid?0:5*Math.Sin(elapsed*8);
            double bend=rigid?0:held*(sway*.29+5*Math.Cos(elapsed*7))+rebound*sway*.12;
            double tilt=held*(sway+idleSway)+Math.Cos(p.DrawBody)*(5.5*catchWeight-3*rebound);
            double rise=(rigid?15:p.Kind==PetKind.Cat?24:p.Kind==PetKind.Crow?21:19)*held
                -1.6*catchWeight+(p.Kind==PetKind.Rat?4:5.5)*rebound;
            var pivot=p.Pos+new V(0,-16*airborne);
            var state=g.Save();
            using(var shape=new Matrix()){
                shape.Translate((float)pivot.X,(float)(pivot.Y-rise));
                shape.Rotate((float)tilt);
                shape.Scale((float)(1/height),(float)height);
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
                V dangle=new V();
                if(held>0){
                    double phase=elapsed*11+f.Offset.X*.09+f.Offset.Y*.20;
                    double reach=p.Kind==PetKind.Cat?7:p.Kind==PetKind.Crow?5:3;
                    dangle=new V(held*(3.2*Math.Sin(phase)+bend*.18),held*(reach+2*Math.Cos(phase)));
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
            if(p.Kind==PetKind.Dog){DrawDog(g,p);return;}
            int colIndex=(((int)Math.Round(p.Body*32/(2*Math.PI))%32)+32)%32;
            int row=(int)Pet.Clamp(Math.Round(Pet.Wrap(p.Head-p.Body)/(Math.PI/9))+4,0,8)+(p.Lean>.5?9:0);
            var dst=new Rectangle((int)Math.Round(p.Pos.X)-48,(int)Math.Round(p.Pos.Y-p.PlayHop)-50,96,72);
            PoseAtlas atlas;
            if(!atlases.TryGetValue(p.Kind,out atlas))atlases[p.Kind]=atlas=new PoseAtlas(p.Kind,palette);
            DrawBentFrame(g,atlas.Frame(colIndex,row),dst,bend);
        }
        public void DrawResident(Graphics g,Pet p,Size world){
            DrawGround(g,p);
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
        static readonly Color nestBark=Color.FromArgb(95,70,51);
        static readonly Color nestFiber=Color.FromArgb(162,123,84);
        void DrawNestPiece(Graphics g,NestIcon item,V at){
            // An icon's transparent corners still sit on a small bundle of fibers.
            Stroke(g,nestBark,2.6f,at+new V(-6,2),at+new V(0,4),at+new V(6,1));
            Stroke(g,nestFiber,1.3f,at+new V(-5,0),at+new V(1,2),at+new V(5,-2));
            if(item!=null)DrawNestIcon(g,item,(int)Math.Round(at.X)-5,(int)Math.Round(at.Y)-5);
        }
        public void DrawNestPlacement(Graphics g,Pet p,Size world){
            double progress=Pet.Ease(p.Time/.6);
            int side=Math.Cos(p.Head)>=0?1:-1;
            V held=p.Tip+new V(side>0?4:-4,0);
            V at=held+(p.NestDrop(world)-held)*progress;
            if(p.Treasure!=null)DrawNestIcon(g,p.Treasure,(int)Math.Round(at.X)-5,(int)Math.Round(at.Y)-5);
            else Twig(g,at,side);
        }
        public void DrawNest(Graphics g,V center,List<NestIcon> finds){
            if(finds.Count==0)return;
            if(finds.Count>=Pet.NestRestMinimum){
                var state=g.Save();
                g.SmoothingMode=SmoothingMode.None;
                Pad(g,center,23,13,nestBark);
                Pad(g,center+new V(0,1),21,10,nestFiber);
                Pad(g,center+new V(0,-1),17,8,Color.FromArgb(114,83,60));
                Stroke(g,nestBark,1.4f,center+new V(-17,1),center+new V(-9,6),
                    center+new V(1,8),center+new V(12,6),center+new V(18,1));
                Stroke(g,nestFiber,1.4f,center+new V(-16,5),center+new V(-8,9),
                    center+new V(2,10),center+new V(12,8),center+new V(19,3));
                g.Restore(state);
            }
            for(int i=0;i<finds.Count;i++)DrawNestPiece(g,finds[i],center+Pet.NestSlot(i));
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
        void DrawDog(Graphics g,Pet p){
            var colors=palette!=null&&palette.UseColors?palette.Colors:PetOptions.Defaults;
            Color coat=colors[9],ear=Shift(Color.FromArgb(129,78,53),PetOptions.Defaults[9],coat),ink=colors[11];
            Color cream=Color.FromArgb(247,224,188);
            V up=new V(0,-p.PlayHop),hip=p.Attach(-8,0,13)+up,chest=p.Attach(8,0,14)+up;
            double wag=Math.Sin(p.LifeClock*(p.Phase==Phase.Move?10:5));
            V tail=p.Attach(-17,0,14)+up,tip=p.Attach(-24,5*wag,23)+up;
            Stroke(g,coat,6,tail,p.Attach(-21,3*wag,17)+up,tip);Pad(g,tip,2.6,2.9,cream);
            Stroke(g,coat,18,hip,chest);
            V head=p.Attach(12+2*p.Lean,0,21-p.Lean)+up;
            double c=Math.Cos(p.Head),s=Math.Sin(p.Head);
            Func<double,double,double,V> at=(f,l,z)=>head+new V(c*f-s*l,Pet.K*(s*f+c*l-z));
            double near=c>=0?1:-1;
            Pad(g,at(-3,-near*7,1),4.4,6.5,ear);
            Pad(g,head,10.3,9.1,coat);
            if(s>-.87){
                Pad(g,at(9,0,-2),6.3,4.6,cream);
                Pad(g,at(14,0,.4),3,2.3,ink);
                foreach(int side in new[]{-1,1}){
                    if(s*.63+side*c*.78>-.12)Pad(g,at(6,side*5.7,4),1.55,1.75,ink);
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
        public void Dispose(){if(bedCover!=null)bedCover.Dispose();if(diveGraphics!=null)diveGraphics.Dispose();if(diveSprite!=null)diveSprite.Dispose();foreach(var a in atlases.Values)a.Dispose();foreach(var b in brushes.Values)b.Dispose();}
    }
}
