using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskTrio {
    enum PetKind { Rat, Cat, Crow, Dog }
    enum Season { Winter, Spring, Summer, Autumn }
    static class Seasons {
        public static Season On(DateTime date){return date.Month==11&&date.Day>=29?Season.Winter:(Season)((date.Month%12)/3);}
        public static Season Today(){return On(DateTime.Today);}
        public static bool SnowDate(DateTime date){return On(date)==Season.Winter;}
        public static string ActionName(Season season){
            switch(season){
                case Season.Spring:return "去门外带回花瓣";
                case Season.Summer:return "去追萤火虫";
                case Season.Autumn:return "去门外踩秋叶";
                default:return "去门外踩雪";
            }
        }
    }
    enum Job { Wander, Chase, Tug, Fetch, Deliver, Mud, FindMud, SeasonalPlay, Prop, Pair, FindTwig, BringTwig, Weave, Scout, Rummage, PickPaper, Habitat, SeasonReturn, Nap, AfterPrank, Dizzy }
    enum Phase { Idle, Look, Move, AtTarget }
    struct V {
        public double X,Y;
        public V(double x,double y){ X=x; Y=y; }
        public static V operator +(V a,V b){return new V(a.X+b.X,a.Y+b.Y);}
        public static V operator -(V a,V b){return new V(a.X-b.X,a.Y-b.Y);}
        public static V operator *(V a,double s){return new V(a.X*s,a.Y*s);}
        public double Length {get{return Math.Sqrt(X*X+Y*Y);}}
        public V Unit {get{return Length<.0001?new V():this*(1/Length);}}
        public PointF Point {get{return new PointF((float)X,(float)Y);}}
    }
    sealed class Foot {
        public V Offset,Pos,Origin,Lead;
        public double Age=-1,Duration,Yaw,Lift;
        public int Coating;
        public V? LastPrint;
    }
    sealed class Mark {
        public V Pos;public double Life,Yaw,Weight=1;public bool Snow;public Season? FromOutside;public bool Accent;
        public Mark(V pos,bool snow,double yaw){Pos=pos;Snow=snow;Yaw=yaw;Life=snow?9:6;}
    }
    sealed class SeasonParticle {
        public V Pos,Velocity;
        public double Age=-1,Angle;
        public int ColorIndex;
    }
    sealed partial class Pet {
        public const double K=.70710678;
        public readonly PetKind Kind;
        public readonly List<Foot> Feet=new List<Foot>();
        public readonly List<Mark> Marks=new List<Mark>();
        public readonly List<SeasonParticle> Particles=new List<SeasonParticle>();
        readonly Func<Season> seasonNow;
        public Season CurrentSeason {get{return seasonNow();}}
        public Season PlaySeason {get;private set;}
        public V Pos,Target,Start,Focus;
        public double PlayHop,CatAlert;
        // Normalized RMS of each bundled call, sampled in 20 ms blocks.
        static readonly byte[][] callShape={
            new byte[]{1,9,9,2,0,1,7,8,7,0},
            new byte[]{2,4,7,9,7,5,9,8,8,9,8,7,7,7,7,7,6,6,5,3,3,2,0},
            new byte[]{2,5,8,9,9,8,9,8,8,9,8,6,7,7,6,1},
            new byte[]{7,7,8,9,9,6,3,1,1,0,0}
        };
        public double CallStarted=double.NegativeInfinity,CallStrength;
        public void UpdateCall(double now){
            double frame=(now-CallStarted)*50;
            byte[] shape=callShape[(int)Kind];
            CallStrength=frame>=0&&frame<shape.Length?shape[(int)frame]/9.0:0;
        }
        public V PlayReach,PlayPaw;
        public bool WatchingPlay,NoticedPlay,BraceWhileWalking;
        public double PickupAngle;
        public V ShoulderPivot {get{return Attach(-7,0,9);}}
        public V PlayMouth {
            get{
                V pivot=ShoulderPivot,delta=Tip+PlayReach+new V(0,-PlayHop)-pivot;
                double c=Math.Cos(PickupAngle),s=Math.Sin(PickupAngle);
                return pivot+new V(delta.X*c-delta.Y*s,delta.X*s+delta.Y*c);
            }
        }
        bool knowsForage,checkedLandmark,turnBack,inspectAtEnd,settlingDog;
        double glanceLeft;
        V landmark;
        V watchedPoint;
        double watchTime;
        V? paperHome,protectedPoint;
        public void StashPaperNear(V home){paperHome=home;stopsRemaining=0;}
        public void GuardPointerFrom(V home){protectedPoint=home;}
        public void Watch(V point,double seconds){watchedPoint=point;watchTime=seconds;}
        public bool Directed {get{return Job==Job.Prop||Job==Job.Pair;}}
        public double Body,Head,Lean,Time,TravelTime,IdleTime,LifeClock;
        public Phase Phase;public Job Job;
        public bool Carrying,Gripping,Picture;
        public bool MouthCarry;
        public const int NestCapacity=8;
        // The first pieces span the ground beneath the body. Later pieces lean against this base.
        static readonly V[] nestSlots={
            new V(-8,1),new V(2,3),new V(10,-1),new V(1,-6),
            new V(-12,-3),new V(12,-6),new V(-6,5),new V(8,5)
        };
        static readonly double[] nestAngles={-13,14,-21,11,-32,27,25,-34};
        public readonly List<NestIcon> Finds=new List<NestIcon>();
        public int NestSticks{get{return Finds.Count;}}
        public bool NestReady{
            get{
                int bearing=0;
                for(int i=0;i<Math.Min(3,Finds.Count);i++){
                    double reach=Finds[i]==null?12:6;
                    for(int point=0;point<3;point++)
                        if(Math.Abs((point-1)*11-NestSlot(i).X)<=reach)bearing|=1<<point;
                }
                return bearing==7;
            }
        }
        public static V NestSlot(int index){return nestSlots[index];}
        public static double NestAngle(int index){return nestAngles[index];}
        public int NestNextSlot{get{return Math.Min(NestSticks,NestCapacity-1);}}
        public V NestDrop(Size bounds){return Nest(bounds)+NestSlot(NestNextSlot);}
        public int NestVersion;
        public NestIcon Treasure;
        public bool AtIcon;
        int stopsRemaining;
        public V TwigSpot;
        bool movedPaperAsPrank;
        public void PickUpPaper(V contact,Size bounds,bool picture,bool prank=false){
            Stop();movedPaperAsPrank=prank;Picture=picture;MouthCarry=true;stopsRemaining=1+rng.Next(2);
            V approach=contact-Pos;double yaw=Math.Atan2(approach.Y/K,approach.X);
            double reach=Kind==PetKind.Crow?37:Kind==PetKind.Cat?25:Kind==PetKind.Dog?28:32;
            StartLeg(Job.PickPaper,Keep(contact-new V(reach*Math.Cos(yaw),K*(reach*Math.Sin(yaw)-18)),bounds));
        }
        public V Nest(Size bounds){return Keep(new V(bounds.Width*NestFraction.X,bounds.Height*NestFraction.Y),bounds);}
        V NextPaperSpot(Size bounds){
            if(paperHome.HasValue)return Keep(paperHome.Value+new V(30,12),bounds);
            V dest=RandomSpot(bounds),delta=dest-Pos;
            if(delta.Length<65)delta=new V(Pos.X<bounds.Width/2?110:-110,Pos.Y<bounds.Height/2?45:-45);
            return Keep(Pos+delta.Unit*Math.Min(delta.Length,150+rng.NextDouble()*110),bounds);
        }
        public bool SnowUnderfoot,OutsideSnow;
        Size trailBounds;
        Season? printMaterial;
        double dryAt;
        public int NotesDelivered,Steps;
        readonly Random rng;
        readonly Random walkingRhythm;
        double walkingPace,paceChangeAt,walkLength;
        double speed,gripStart,chaseLimit,nearPointerTime;
        V pursuitVelocity;
        double pursuitSpin;
        // Smaller animals can redirect a stride sooner. The dog carries more weight into a turn.
        double PursuitAgility {get{return Kind==PetKind.Dog?.78:Kind==PetKind.Rat?1.42:Kind==PetKind.Cat?1.16:1;}}
        bool Pursuing {get{return !Gripping&&(Job==Job.Chase||Job==Job.Tug);}}

        void PursuitStride(double dt,Size bounds,V delta,double desired,double extension){
            double agility=PursuitAgility;
            double burst=1+.52*(1-Ease((TravelTime-.10)/.28));
            double arrival=Math.Sqrt(2*690*agility*delta.Length);
            V wanted=delta.Unit*Math.Min(desired*burst,arrival);
            V change=wanted-pursuitVelocity;
            double push=(TravelTime<.19?1480:690)*agility*dt;
            pursuitVelocity+=change.Unit*Math.Min(change.Length,push);
            // A trailing foot can interrupt the stride. Keep the landing within reach.
            double cap=205*Clamp((29-extension)/11,0,1);
            if(pursuitVelocity.Length>cap)pursuitVelocity=pursuitVelocity.Unit*cap;
            V next=Pos+pursuitVelocity*dt;
            Pos=new V(Clamp(next.X,0,bounds.Width-1),Clamp(next.Y,0,bounds.Height-1));
            if(next.X!=Pos.X)pursuitVelocity.X=0;
            if(next.Y!=Pos.Y)pursuitVelocity.Y=0;
            speed=pursuitVelocity.Length;
        }
        double sinceStep;
        int photoEdge; double edgeAlong;
        bool fetchFromLeft;
        public bool StartedAntic {get;private set;}
        public V GripFrom;
        public double GripResistance;
        public Pet(PetKind kind,V pos,int seed,Func<Season> calendar=null) {
            seasonNow=calendar??Seasons.Today;
            walkingRhythm=new Random(seed^0x52554E);
            Kind=kind; Pos=pos; rng=new Random(seed);if(kind==PetKind.Crow)ChooseNestSite();Body=Head=(.45+(int)kind*.35);
            IdleTime=.6+(int)kind*.65;
            var layout=kind==PetKind.Crow?new[]{new V(0,-5.3),new V(0,5.3)}:
                kind==PetKind.Rat?new[]{new V(-12,-6.7),new V(11,6.7),new V(11,-6.7),new V(-12,6.7)}:
                new[]{new V(-9,-6.2),new V(12,6.2),new V(12,-6.2),new V(-9,6.2)};
            foreach(V v in layout) Feet.Add(new Foot{Offset=v,Pos=Attach(v.X,v.Y,0),Yaw=Body});
        }
        public static double Clamp(double v,double a,double b){return Math.Max(a,Math.Min(b,v));}
        public static double Wrap(double a){return Math.Atan2(Math.Sin(a),Math.Cos(a));}
        public static double Ease(double x){x=Clamp(x,0,1);return x*x*(3-2*x);}
        static double Turn(double a,double b,double limit){return a+Clamp(Wrap(b-a),-limit,limit);}
        public V Attach(double f,double l,double z) {return Pos+new V(f*Math.Cos(Body)-l*Math.Sin(Body),(f*Math.Sin(Body)+l*Math.Cos(Body)-z)*K);}
        public double DrawBody {get{return Math.Round(Body*16/Math.PI)*Math.PI/16;}}
        public double DrawHead {get{return DrawBody+Clamp(Math.Round(Wrap(Head-Body)/(Math.PI/9)),-4,4)*Math.PI/9;}}
        public V Tip {get {
            double f=Kind==PetKind.Crow?10:12,reach=Kind==PetKind.Crow?27:Kind==PetKind.Cat?13:Kind==PetKind.Dog?16:20;
            double h=Kind==PetKind.Crow?23:Kind==PetKind.Cat?18.5:Kind==PetKind.Dog?20:13.2;
            double lean=Lean>.5?1:0;
            return Pos+new V(Math.Cos(DrawBody)*(f+2.8*lean),K*(Math.Sin(DrawBody)*(f+2.8*lean)-h+1.45*lean))
                +new V(Math.Cos(DrawHead)*(reach+.9*lean),Math.Sin(DrawHead)*(reach+.9*lean)*K-(Gripping||Pursuing?PlayHop:0))
                +(Pursuing?PlayReach:new V());
        }}
        public static V Keep(V p,Size s){return new V(Clamp(p.X,48,Math.Max(48,s.Width-48)),Clamp(p.Y,48,Math.Max(48,s.Height-29)));}
        V RandomSpot(Size s){return Keep(new V(rng.NextDouble()*s.Width,rng.NextDouble()*s.Height),s);}
        public void ForageAt(V icon,NestIcon treasure,Size bounds){
            if(Kind!=PetKind.Crow)return;
            Stop();AtIcon=knowsForage=true;Treasure=treasure;TwigSpot=icon;
            // Stand on the accessible side of an edge icon, beak level with its centre.
            double side=icon.X<45?1:icon.X>bounds.Width-45?-1:Pos.X<icon.X?-1:1;
            V stand=new V(Clamp(icon.X+37*side,12,Math.Max(12,bounds.Width-12)),
                Clamp(icon.Y+23*K,16,Math.Max(16,bounds.Height-4)));
            StartLeg(Job.FindTwig,stand);
        }
        V BeakApproach(V contact,Size bounds){
            // A level crow beak projects 37 units forward and 16 units above its feet.
            V direction=contact+new V(0,23*K)-Pos;
            double yaw=Math.Atan2(direction.Y/K,direction.X);
            return Keep(contact-new V(37*Math.Cos(yaw),K*(37*Math.Sin(yaw)-23)),bounds);
        }
        public V EdgeTarget(Size s){
            if(Job!=Job.Fetch)return new V(fetchFromLeft?-64:s.Width+64,Keep(Pos,s).Y);
            return PaperEdge(s);
        }
        V PaperEdge(Size s){
            if(photoEdge<2)return new V(photoEdge==0?-110:s.Width+110,s.Height*edgeAlong);
            return new V(s.Width*edgeAlong,photoEdge==2?-115:s.Height+115);
        }
        V PaperDestination(Size s){
            if(paperHome.HasValue)return NextPaperSpot(s);
            double angle=(.28+rng.NextDouble()*.61)*(rng.Next(2)==0?-1:1);
            V inward=photoEdge==0?new V(1,0):photoEdge==1?new V(-1,0):photoEdge==2?new V(0,1):new V(0,-1);
            V across=new V(-inward.Y,inward.X);
            double depth=Math.Min(320,(photoEdge<2?s.Width:s.Height)*.52)+110;
            return Keep(Pos+inward*depth+across*(depth*Math.Tan(angle)),s);
        }
        public void ClearNest(){
            Stop();
            foreach(var icon in Finds)if(icon!=null)icon.Dispose();
            Finds.Clear();
        }
        public void Stop(){
            Shaken=false;
            movedPaperAsPrank=Greeting=catPaused=false;
            if(Treasure!=null){Treasure.Dispose();Treasure=null;}
            Phase=Phase.Idle;Job=Job.Wander;IdleTime=1.1+rng.NextDouble()*2.2;
            if(Kind==PetKind.Cat&&rng.Next(3)==0)IdleTime+=3+rng.NextDouble()*4;
            WatchingPlay=NoticedPlay=BraceWhileWalking=false;PickupAngle=0;
            Lean=PlayHop=glanceLeft=CatAlert=0;PlayReach=PlayPaw=new V();
            checkedLandmark=turnBack=inspectAtEnd=settlingDog=false;paperHome=protectedPoint=null;watchTime=0;
            Act=HabitatAct.None;GripResistance=0;AtIcon=false;MouthCarry=Carrying=Gripping=false;speed=0;
        }
        public void Approach(Job job,V destination,V look,Size bounds){
            WatchingPlay=NoticedPlay=BraceWhileWalking=false;PickupAngle=0;PlayReach=PlayPaw=new V();PlayHop=0;Focus=look;StartLeg(job,Keep(destination,bounds));
        }
        public void Begin(Job job,Size s,V cursor,bool requestedSeasonal=false) {
            Stop();nearPointerTime=0;Picture=job==Job.Fetch&&rng.Next(2)==0;chaseLimit=6+(cursor-Pos).Length/120;V goal=RandomSpot(s);
            if(job==Job.Nap){Job=Job.Habitat;Act=HabitatAct.Doze;Phase=Phase.AtTarget;Start=Target=Pos;Time=TravelTime=0;return;}
            if(job==Job.Habitat){BeginHabitat(s);return;}
            if(job==Job.FindTwig){
                if(Kind!=PetKind.Crow)return;
                StartLeg(Job.Scout,Pos);return;
            }
            else if(job==Job.Wander||(job==Job.Mud&&SnowUnderfoot)) {
                V diff=goal-Pos;goal=Pos+diff.Unit*Math.Min(diff.Length,90+rng.NextDouble()*180);
            } else if(job==Job.Chase||job==Job.Tug) goal=cursor;
            else if(job==Job.Fetch||job==Job.Mud){MouthCarry=job==Job.Fetch&&rng.Next(2)==0;stopsRemaining=1+rng.Next(2);fetchFromLeft=Pos.X<=s.Width*.5;photoEdge=rng.Next(4);edgeAlong=.2+.6*rng.NextDouble();StartLeg(job==Job.Mud?Job.FindMud:job,job==Job.Fetch?PaperEdge(s):new V(fetchFromLeft?-64:s.Width+64,Keep(Pos,s).Y));return;}
            else if(job==Job.SeasonalPlay){
                PlaySeason=OutsideSnow?Season.Winter:CurrentSeason;
                Particles.Clear();
                if(PlaySeason!=Season.Summer){
                    if(PlaySeason==Season.Winter&&!OutsideSnow&&!requestedSeasonal)return;
                    fetchFromLeft=Pos.X<s.Width*.5;
                    StartLeg(Job.SeasonalPlay,EdgeTarget(s));return;
                }
                for(int i=0;i<(PlaySeason==Season.Winter?6:12);i++){
                    double a=rng.NextDouble()*2*Math.PI,r=15*Math.Sqrt(rng.NextDouble());
                    var offset=new V(Math.Cos(a)*r,Math.Sin(a)*r*.65);
                    V velocity=offset*3+new V(0,-20);
                    if(PlaySeason==Season.Summer)velocity=new V(offset.X*1.5,-15-rng.NextDouble()*12);
                    if(PlaySeason==Season.Winter)velocity=new V(offset.X*.85,-13-rng.NextDouble()*7);
                    Particles.Add(new SeasonParticle{Pos=goal+offset,Angle=a,Velocity=velocity,ColorIndex=i%3});
                }
            }
            StartLeg(job,Keep(goal,s));
        }
        void StartLeg(Job job,V goal){
            Job=job;Start=Pos;Target=goal;Phase=Phase.Look;Time=TravelTime=0;speed=0;Lean=0;pursuitVelocity=new V();pursuitSpin=0;
            if(job==Job.Wander){
                walkLength=(goal-Pos).Length;
                walkingPace=.88+.24*walkingRhythm.NextDouble();
                paceChangeAt=.24+.38*walkingRhythm.NextDouble();
            }
        }
        double WalkingSpeed(double remaining){
            double progress=Clamp(1-remaining/Math.Max(1,walkLength),0,1);
            double offset=progress-paceChangeAt;
            double pace;
            switch(Kind){
                case PetKind.Dog:
                    pace=47+33*Ease(progress/.48);
                    break;
                case PetKind.Cat:
                    // A quiet approach, a short burst, then a walk again.
                    pace=55+92*Ease(offset/.13)*(1-Ease((offset-.18)/.23));
                    break;
                case PetKind.Rat:
                    pace=130-74*Ease(offset/.12)*(1-Ease((offset-.16)/.13));
                    break;
                default:
                    // Slow for a look mid-route; pick up again after passing the spot.
                    pace=91-44*Ease(offset/.17)*(1-Ease((offset-.20)/.19));
                    if(glanceLeft>0)pace=Math.Min(pace,43);
                    break;
            }
            return Math.Min(pace*walkingPace,22+remaining*2);
        }
        double prankAge,quietTime,approachDistance,approachTime,sinceApproach;
        double firstEscapeAt;
        bool cursorBiteEscape;
        const double BiteSprintPlateau=.80,BiteSprintFade=1.45;
        V? lastObservedPointer;
        int escapes,veer;
        double strideHeading,rethinkAt,lookBackUntil;
        V lastThreat;
        bool curving,dogStartles,catPaused,catUsedFeint;
        public bool Greeting {get;private set;}
        V orbitCenter,catThreat;
        double orbitAngle,orbitTravel,greetingTime;
        V RatExit(V pointer,Size area){
            V away=(Pos-pointer).Unit,best=Pos;
            double score=double.NegativeInfinity;
            for(int i=0;i<4;i++){
                bool vertical=i<2;
                V wall=vertical?new V(i==0?48:area.Width-48,Pos.Y+55*away.Y):
                    new V(Pos.X+55*away.X,i==2?48:area.Height-29);
                wall=Keep(wall,area);
                V leg=wall-Pos,dir=leg.Unit;
                if(leg.Length<18)continue;
                double value=(dir.X*away.X+dir.Y*away.Y)*94-leg.Length;
                if(value>score){best=wall;score=value;}
            }
            return Keep(Pos+(best-Pos).Unit*Math.Min(cursorBiteEscape?520:180,(best-Pos).Length),area);
        }
        static V OrbitCenter(V pointer,Size area){
            // Give a circle next to the screen border enough room for the whole dog.
            return new V(Clamp(pointer.X,Math.Min(90,area.Width*.5),Math.Max(area.Width*.5,area.Width-90)),
                Clamp(pointer.Y,Math.Min(80,area.Height*.5),Math.Max(area.Height*.5,area.Height-61)));
        }
        void GreetPointer(double dt,V pointer,Size area,bool enabled){
            greetingTime+=dt;
            if(!enabled||(pointer-Pos).Length>170||greetingTime>7.5){Stop();return;}
            V radial=Pos-orbitCenter;
            if(radial.Length>20)orbitTravel+=veer*Wrap(Math.Atan2(radial.Y/K,radial.X)-orbitAngle);
            orbitCenter+=(OrbitCenter(pointer,area)-orbitCenter)*(1-Math.Exp(-dt*3));
            radial=Pos-orbitCenter;
            double angle=radial.Length>2?Math.Atan2(radial.Y/K,radial.X):orbitAngle;
            orbitAngle=angle;
            double lead=angle+veer*.75;
            Target=Keep(orbitCenter+new V(45*Math.Cos(lead),K*45*Math.Sin(lead)),area);
            if(orbitTravel>=Math.PI*2){
                Stop();Watch(pointer,.9);
            }
        }

        public void AfterCursorBite(){AfterPrank();cursorBiteEscape=true;}
        public void AfterPrank(){
            cursorBiteEscape=false;
            Stop();Job=Job.AfterPrank;Phase=Phase.AtTarget;Time=0;Focus=Pos;
            prankAge=quietTime=approachDistance=approachTime=sinceApproach=0;
            curving=catPaused=catUsedFeint=false;lastObservedPointer=null;escapes=0;veer=rng.Next(2)==0?-1:1;
            dogStartles=Kind==PetKind.Dog&&rng.Next(7)==0;
        }
        V EscapeGoal(V pointer,Size bounds){
            V away=(Pos-pointer).Unit;
            if(away.Length<.1)away=new V(Math.Cos(Body),Math.Sin(Body)*K).Unit;
            V side=new V(-away.Y,away.X)*veer;
            double stride=Kind==PetKind.Dog?128:Kind==PetKind.Cat?188:Kind==PetKind.Rat?110:169;
            if(cursorBiteEscape)stride*=3;
            V best=Pos;double score=double.NegativeInfinity;
            // Try an open side of the pursuer when backing straight away hits an edge.
            for(int i=0;i<5;i++){
                double bend=i==0?.34:i==1?-.48:i==2?1.25:i==3?-1.25:0;
                V dir=i==4?away:(away*(i<2?1:.18)+side*bend).Unit;
                V next=Keep(Pos+dir*stride,bounds);
                double value=(next-pointer).Length+.6*(next-Pos).Length+(i==0?8:0);
                if(value>score){best=next;score=value;}
            }
            return best;
        }
        void ReadPursuit(double dt,V pointer,Size bounds,bool enabled){
            prankAge+=dt;quietTime+=dt;sinceApproach+=dt;
            if(Greeting){GreetPointer(dt,pointer,bounds,enabled);return;}
            if(catPaused){
                Focus=pointer;
                if(!enabled||(pointer-Pos).Length>(catThreat-Pos).Length+25){Stop();return;}
                if(Time>=.44){
                    catPaused=false;
                    V away=(Pos-pointer).Unit,across=new V(-away.Y,away.X)*veer;
                    V to=Keep(Pos+away*58+across*61,bounds);
                    if((to-Pos).Length<32)to=Keep(Pos+away*58-across*61,bounds);
                    StartLeg(Job.AfterPrank,to);strideHeading=Body;curving=true;
                    rethinkAt=prankAge+.65;lastThreat=pointer;
                }
                return;
            }
            if(!enabled||sinceApproach>.10){approachTime=approachDistance=0;}
            if(!enabled){lastObservedPointer=null;}
            else{
                V body=Pos+new V(0,-10);
                if(lastObservedPointer.HasValue){
                    V old=lastObservedPointer.Value,stroke=pointer-old;
                    double gain=(old-body).Length-(pointer-body).Length;
                    if((pointer-body).Length<123&&stroke.Length>.15&&stroke.Length<65&&gain>stroke.Length*.70){
                        approachTime+=Math.Min(.045,sinceApproach);
                        approachDistance+=gain;sinceApproach=0;
                    }else if(stroke.Length>.8){approachDistance=approachTime=0;}
                }
                lastObservedPointer=pointer;
                if(Phase==Phase.AtTarget)Focus=pointer;
                V aheadOfRunner=pointer-Pos;
                V path=(Target-Pos).Unit;
                bool cutOff=Phase==Phase.Move&&aheadOfRunner.Length<60&&
                    aheadOfRunner.X*path.X+aheadOfRunner.Y*path.Y>6;
                if(approachTime>(cutOff?.065:Kind==PetKind.Rat?.095:.14)&&approachDistance>(cutOff?6:Kind==PetKind.Rat?12:15)){
                    quietTime=0;
                    if(Phase==Phase.AtTarget&&Time>.30&&escapes<4){
                        if(Kind==PetKind.Dog&&!(dogStartles&&approachDistance/Math.Max(.01,approachTime)>115)){
                            Greeting=true;orbitTravel=greetingTime=0;orbitCenter=OrbitCenter(pointer,bounds);
                            orbitAngle=Math.Atan2((Pos.Y-orbitCenter.Y)/K,Pos.X-orbitCenter.X);
                            StartLeg(Job.AfterPrank,Pos);strideHeading=Body;curving=true;
                            GreetPointer(dt,pointer,bounds,enabled);return;
                        }
                        V goal=Kind==PetKind.Rat?RatExit(pointer,bounds):EscapeGoal(pointer,bounds);
                        if((goal-Pos).Length>15){
                            StartLeg(Job.AfterPrank,goal);escapes++;veer=-veer;
                            if(escapes==1)firstEscapeAt=prankAge;
                            // The eyes find the exit before the body swings onto the new course.
                            strideHeading=Body;curving=false;lastThreat=pointer;
                            rethinkAt=prankAge+.25;lookBackUntil=0;
                        }
                    }
                    else if(Phase==Phase.Move&&prankAge>=rethinkAt&&(pointer-lastThreat).Length>14){
                        V ahead=(Target-Pos).Unit,threat=(pointer-Pos).Unit;
                        double front=ahead.X*threat.X+ahead.Y*threat.Y;
                        if(front>-.28||(Target-Pos).Length<45){
                            if(Kind==PetKind.Cat&&!catUsedFeint){
                                catUsedFeint=catPaused=true;catThreat=pointer;
                                Phase=Phase.AtTarget;Time=speed=PlayHop=0;Focus=pointer;return;
                            }
                            V exit=Kind==PetKind.Rat?RatExit(pointer,bounds):EscapeGoal(pointer,bounds);
                            if((exit-Pos).Length>22){
                                Target=exit;curving=true;
                            }
                        }
                        lastThreat=pointer;rethinkAt=prankAge+.34;
                        if(front<.15)lookBackUntil=prankAge+.17;
                    }
                    approachTime=approachDistance=0;
                }
            }
            // Carry the same burst into a bend when the desk edge cuts the first leg short.
            if(cursorBiteEscape&&escapes>0&&Phase==Phase.Move&&(Target-Pos).Length<32&&
                prankAge-firstEscapeAt<BiteSprintPlateau+BiteSprintFade){
                V next=EscapeGoal(lastThreat,bounds);
                if((next-Pos).Length>60){Target=next;curving=true;}
            }
            if(prankAge>=11||Phase==Phase.AtTarget&&
                (escapes==0?prankAge>4.6:Time>.80&&quietTime>1.2))Stop();
        }
        public void Update(double dt,Size bounds,V pointer,bool allowAntic=true,bool allowFetch=true,bool canSeePointer=true) {
            StartedAntic=false;
            LifeClock+=dt;trailBounds=bounds;
            for(int i=Particles.Count-1;i>=0;i--){
                SeasonParticle particle=Particles[i];
                if(particle.Age<0){
                    if(PlaySeason==Season.Summer)particle.Angle+=dt*3;
                    if(Job==Job.SeasonalPlay&&(particle.Pos-Pos).Length>23)continue;
                    particle.Age=0;
                }
                particle.Age+=dt;
                if(PlaySeason==Season.Summer){
                    particle.Angle+=dt*5;
                    particle.Pos+=(particle.Velocity+new V(14*Math.Sin(particle.Angle),0))*dt;
                }else if(PlaySeason==Season.Spring){
                    particle.Angle+=dt*5;
                    particle.Pos+=(particle.Velocity*.55+new V(14*Math.Sin(particle.Angle),8*particle.Age))*dt;
                }else if(particle.Age<(PlaySeason==Season.Winter?.65:.85)){
                    particle.Pos+=particle.Velocity*dt;
                    particle.Velocity+=new V(0,PlaySeason==Season.Winter?90:58)*dt;particle.Angle+=dt*4;
                }
                if(particle.Age>=(PlaySeason==Season.Winter?.72:2.5))Particles.RemoveAt(i);
            }
            for(int i=Marks.Count-1;i>=0;i--){Marks[i].Life-=dt;if(Marks[i].Life<=0)Marks.RemoveAt(i);}
            if(watchTime>0&&Job==Job.Wander){
                watchTime-=dt;V watch=watchedPoint-Pos;
                Head=Turn(Head,Math.Atan2(watch.Y/K,watch.X),dt*8);
                if(Phase==Phase.Idle){SettleFeet(dt);return;}
            }
            if(Phase==Phase.Idle) {
                SettleFeet(dt);
                if((IdleTime-=dt)<=0){
                    int pick=allowAntic?rng.Next(100):0;
                    Job next=pick<60?Job.Wander:pick<70?Job.SeasonalPlay:pick<80?Job.Mud:pick<90?Job.Chase:allowFetch?Job.Fetch:Job.Wander;
                    StartedAntic=next!=Job.Wander;Begin(next,bounds,pointer);
                }
                return;
            }
            Time+=dt;
            if(Job==Job.Dizzy){Stagger(dt,bounds);return;}
            if(Job==Job.AfterPrank){
                ReadPursuit(dt,pointer,bounds,canSeePointer);
                if(Job!=Job.AfterPrank)return;
                if(Phase==Phase.AtTarget){
                    // Freeze first. Let the head lead the backward glance over planted feet.
                    V look=Focus-Pos;
                    if(Time>.13&&look.Length>2){
                        double yaw=Math.Atan2(look.Y/K,look.X);
                        Head=Turn(Head,yaw,dt*(Kind==PetKind.Dog?5:9));
                        Body=Turn(Body,yaw,dt*(escapes==0?1.25:.65));
                    }
                    double dip=Math.Sin(Math.PI*Clamp((Time-.18)/.60,0,1));
                    PickupAngle=Math.Cos(Body)*dip*(Kind==PetKind.Dog?.24:Kind==PetKind.Crow?.17:.10);
                    if(catPaused){PlayHop=-3.4*Ease(Time/.13);Head=Turn(Head,Math.Atan2(look.Y/K,look.X),dt*10);}
                    SettleFeet(dt);return;
                }
                PickupAngle=0;
            }
            if(Job==Job.Habitat&&Phase==Phase.AtTarget){WorkAtHabitat(dt,bounds);return;}
            if(Job==Job.Scout){SettleFeet(dt);return;}
            if(Job==Job.Rummage){
                V aim=TwigSpot+new V(0,23*K)-Pos;
                double angle=Math.Atan2(aim.Y/K,aim.X);
                Body=Turn(Body,angle,dt*7);
                double peck=Clamp((Time-.38)/1.16,0,1);
                double beat=(1-Math.Cos(peck*6*Math.PI))*.5;
                Head=Turn(Head,angle+.18*Math.Sin(peck*6*Math.PI),dt*10);
                Lean=beat;PlayHop=-3.5*beat;
                SettleFeet(dt);
                if(Time>=1.64){PlayHop=0;StartLeg(Job.BringTwig,BeakApproach(NestDrop(bounds),bounds));}
                return;
            }
            if(Job==Job.Weave){
                double glance=Ease((Time-.52)/.23)*(1-Ease((Time-.80)/.26));
                V material=NestDrop(bounds)-Pos+new V(0,23*K);
                double toward=Math.Atan2(material.Y/K,material.X);
                Head=Turn(Head,toward+.92*glance,dt*8);
                Lean=Time<.60?Math.Sin(Math.PI*Time/.60):Ease((Time-1.02)/.12)*(1-Ease((Time-1.25)/.18));
                PlayHop=-3*Lean;
                SettleFeet(dt);
                if(Time>=1.48){
                    PlayHop=0;
                    if(Finds.Count==NestCapacity){
                        if(Finds[NestCapacity-1]!=null)Finds[NestCapacity-1].Dispose();
                        Finds[NestCapacity-1]=Treasure;
                    }else Finds.Add(Treasure);
                    Treasure=null;NestVersion++;
                    if(NestReady)HabitatLeg(HabitatAct.NestRest,Nest(bounds));
                    else Stop();
                }
                return;
            }
            if(Job==Job.Pair&&WatchingPlay){
                V watch=Focus-Pos;
                if(NoticedPlay&&watch.Length>1)Head=Turn(Head,Math.Atan2(watch.Y/K,watch.X),dt*3.6);
                SettleFeet(dt);return;
            }
            if(Phase==Phase.AtTarget){
                if(Job==Job.Wander&&inspectAtEnd){
                    SettleFeet(dt);
                    V aim=landmark-Pos+new V(0,23*K);
                    Head=Turn(Head,Math.Atan2(aim.Y/K,aim.X),dt*9);
                    Lean=Math.Sin(Math.PI*Clamp((Time-.12)/.39,0,1));PlayHop=-3*Lean;
                    if(Time>.70)Stop();
                    return;
                }
                V toward=Focus-Pos;
                if(toward.Length>1){
                    double angle=Math.Atan2(toward.Y/K,toward.X);
                    Head=Turn(Head,angle,dt*8);Body=Turn(Body,angle,dt*3.2);
                }
                SettleFeet(dt);
                return;
            }
            bool chasing=Pursuing;
            if(chasing){
                V desiredBody=pointer-(Tip-Pos);
                Target=new V(Clamp(desiredBody.X,0,bounds.Width-1),Clamp(desiredBody.Y,0,bounds.Height-1));
            }
            V delta=Target-Pos;double dist=delta.Length;
            double course=dist>.01?Math.Atan2(delta.Y/K,delta.X):Body;
            double facing=(Carrying&&!MouthCarry)||Gripping?course+Math.PI:course;
            if(Job==Job.Pair&&BraceWhileWalking)facing=Math.Atan2((Focus.Y-Pos.Y)/K,Focus.X-Pos.X);
            V interest=chasing?pointer-Pos:delta;
            double gaze=chasing?Math.Atan2(interest.Y/K,interest.X):facing;

            if(Job==Job.Wander&&Kind==PetKind.Crow&&Phase==Phase.Move){
                if(!checkedLandmark&&knowsForage&&(TwigSpot-Pos).Length<75){
                    checkedLandmark=true;int response=rng.Next(3);
                    if(response!=0){landmark=TwigSpot;glanceLeft=.34;turnBack=response==2;}
                }
                if(glanceLeft>0){
                    V aim=landmark-Pos;gaze=Math.Atan2(aim.Y/K,aim.X);glanceLeft-=dt;
                    if(glanceLeft<=0&&turnBack){turnBack=false;inspectAtEnd=true;StartLeg(Job.Wander,BeakApproach(landmark,bounds));return;}
                }
            }
            if(Job==Job.AfterPrank&&canSeePointer&&Phase==Phase.Move&&prankAge<lookBackUntil){
                V look=pointer-Pos;gaze=Math.Atan2(look.Y/K,look.X);
            }
            if(Job==Job.AfterPrank||watchTime<=0)Head=Turn(Head,gaze,dt*8);
            if(Phase==Phase.Look){
                if(AnySwing())Step(dt,false);
                double delay=Job==Job.Wander?(Kind==PetKind.Dog?.55:Kind==PetKind.Rat?.16:Kind==PetKind.Cat?.34:.23):.45;
                if(Job==Job.Pair)delay=.15;
                if(Job==Job.AfterPrank)delay=Greeting?.26:Kind==PetKind.Rat?.035:.065;
                if(chasing)delay=.34/PursuitAgility;
                Lean=Ease(Time/delay);
                if(chasing){
                    Body=Turn(Body,facing,dt*3.4);
                    double brace=Ease((Time/delay-.16)/.60);
                    PlayHop=-4.2*brace;
                    PlayReach=new V(-Math.Cos(Body),-K*Math.Sin(Body))*(3.4*brace);
                }
                if(Job==Job.AfterPrank){
                    Body=Turn(Body,facing,dt*2.6);
                    PlayHop=-(Kind==PetKind.Rat?1:2)*Lean;
                    strideHeading=Body;
                }
                if(Time>=delay){Phase=Phase.Move;Time=0;}return;
            }
            TravelTime+=dt;
            if(chasing){
                // The head sights the cursor; the hips still follow the incoming stride.
                double travelYaw=speed>12?Math.Atan2(pursuitVelocity.Y/K,pursuitVelocity.X):facing;
                double yaw=facing+.45*Wrap(travelYaw-facing);
                double rate=PursuitAgility;
                pursuitSpin+=dt*(110*rate*rate*Wrap(yaw-Body)-12*rate*pursuitSpin);
                pursuitSpin=Clamp(pursuitSpin,-9*rate,9*rate);
                Body+=pursuitSpin*dt;
                double release=Ease(TravelTime/.12);
                PlayHop=-4.2*(1-release)+2.5*release*(1-Ease((TravelTime-.12)/.16));
                PlayReach=new V(-Math.Cos(Body),-K*Math.Sin(Body))*(3.4*(1-release));
            }else Body=Turn(Body,facing,dt*(Job==Job.AfterPrank&&!Greeting?7.8:4.8));
            Lean=1-Ease((Pos-Start).Length/24);
            if(chasing && (Tip-pointer).Length<(Job==Job.Tug?13:9)){
                pursuitVelocity=new V();pursuitSpin=speed=PlayHop=0;PlayReach=new V();
                if(Job==Job.Tug){
                    Gripping=true;GripFrom=pointer;gripStart=TravelTime;
                    speed=0;
                    V retreat=new V(-Math.Cos(Body),-K*Math.Sin(Body)).Unit;
                    if(protectedPoint.HasValue&&(Pos-protectedPoint.Value).Length>1)retreat=(Pos-protectedPoint.Value).Unit;
                    Target=Keep(Pos+retreat*425,bounds);
                    if((Target-Pos).Length<170)
                        Target=Keep(Pos+new V(Pos.X>bounds.Width/2?-216:216,Pos.Y>bounds.Height/2?-60:60),bounds);
                    return;
                }
                nearPointerTime+=dt;
                SettleFeet(dt);
                if(nearPointerTime>=1.1||TravelTime>=chaseLimit)Stop();
                return;
            }
            nearPointerTime=0;
            if(Gripping && TravelTime-gripStart>=TugResponse.HoldSeconds){Stop();return;}
            if(chasing && TravelTime>=chaseLimit){Stop();return;}
            double desired=Job==Job.Pair?128:Job==Job.Mud?135:chasing?155:Carrying?85:80;
            if(Job==Job.AfterPrank){
                double top=Kind==PetKind.Dog?416:Kind==PetKind.Cat?500:Kind==PetKind.Rat?568:464;
                double distanceRun=(Pos-Start).Length;
                // Count from the first escape. Feints and a second approach do not refill the burst.
                double fresh=cursorBiteEscape?1-Ease((prankAge-firstEscapeAt-BiteSprintPlateau)/BiteSprintFade)
                    :1-Ease((prankAge-firstEscapeAt-.19)/.81);
                double tired=Kind==PetKind.Dog?50:Kind==PetKind.Rat?78:65;
                desired=Greeting?Math.Min(106,45+dist*2):Math.Min(tired+(top-tired)*fresh,24+dist*8);
                strideHeading=Turn(strideHeading,course,dt*(Kind==PetKind.Rat?13:curving?6.8:8.4));
                PlayHop=-1.8*(1-Ease(distanceRun/14));
                if(Kind==PetKind.Crow&&distanceRun>10){
                    foreach(Foot foot in Feet)if(foot.Age>=0)PlayHop+=foot.Lift*.66;
                }
            }
            if(Gripping){
                // Plant, yield under the player's pull, then push off with the hind feet.
                double age=TravelTime-gripStart,phase=age%1.12;
                double stroke=Ease((phase-.17)/.09)*(1-Ease((phase-.84)/.13));
                double brace=(1-stroke)*GripResistance;
                Lean=.28+.70*brace;PlayHop=-3.2*brace;
                desired=100+150*stroke+GripResistance*(155*stroke-155*(1-stroke));
                if(dist<1){
                    V center=new V(bounds.Width*.5,bounds.Height*.5);
                    Target=Keep(Pos+(center-Pos).Unit*320,bounds);
                }
            }
            if(Job==Job.Wander)desired=WalkingSpeed(dist);
            // Shorten translation during a tight pivot so planted feet have time to exchange support.
            desired*=.28+.72*Math.Max(0,Math.Cos(Wrap(facing-Body)));
            double extension=0;
            foreach(Foot foot in Feet)extension=Math.Max(extension,FootGap(foot));
            desired*=Clamp((31-extension)/12,.18,1);
            if(chasing)PursuitStride(dt,bounds,delta,desired,extension);
            else speed=Math.Min(desired,speed+dt*(Gripping?1200:Job==Job.AfterPrank&&!Greeting?3200:280));
            if(!chasing&&dist>.75){
                V direction=delta.Unit;
                if(Job==Job.AfterPrank&&dist>7){
                    V heading=new V(Math.Cos(strideHeading),K*Math.Sin(strideHeading)).Unit;
                    // Push off only once the planted body can send the next step into the turn.
                    double aim=heading.X*direction.X+heading.Y*direction.Y;
                    // On a sharp cut a few pixels of momentum carry past the planted foot.
                    double carry=curving?(Kind==PetKind.Dog?.46:.28):0;
                    direction=heading*Math.Max(carry,aim);
                }
                Pos+=direction*Math.Min(dist,speed*dt);
                if(Job==Job.AfterPrank||Gripping&&speed<0)Pos=Keep(Pos,bounds);
            }
            bool launch=(Steps>0&&extension>13)||(Pos-Start).Length>=(Kind==PetKind.Crow?10.5:Kind==PetKind.Cat?8.25:9);
            if(launch || AnySwing()) Step(dt,launch);
            if(!chasing && dist<1.0){
                if(Gripping||Greeting)return;
                if(Job==Job.Wander&&inspectAtEnd){Phase=Phase.AtTarget;Time=0;return;}
                if(Job==Job.Wander&&Kind==PetKind.Dog&&!settlingDog){
                    settlingDog=true;Target=Keep(Pos+new V(Math.Cos(Body),K*Math.Sin(Body))*9,bounds);
                    if((Target-Pos).Length>1)return;
                }
                if(Job==Job.Habitat){AtHabitat(bounds);return;}
                if(Job==Job.SeasonalPlay&&PlaySeason!=Season.Summer){
                    CoatFeet(PlaySeason);
                    double inset=Math.Min(245,bounds.Width*.47);
                    StartLeg(Job.SeasonReturn,Keep(new V(fetchFromLeft?inset:bounds.Width-inset,Pos.Y+35*(rng.NextDouble()-.5)),bounds));return;
                }
                if(Job==Job.PickPaper){Carrying=true;StartLeg(Job.Deliver,NextPaperSpot(bounds));return;}
                if(Job==Job.FindTwig){
                    if(AtIcon)StartLeg(Job.Rummage,Pos);
                    else StartLeg(Job.BringTwig,BeakApproach(NestDrop(bounds),bounds));
                    return;
                }
                if(Job==Job.BringTwig){StartLeg(Job.Weave,NestDrop(bounds));return;}
                if(Job==Job.Deliver&&MouthCarry&&stopsRemaining>0){
                    stopsRemaining--;StartLeg(Job.Deliver,NextPaperSpot(bounds));return;
                }
                if(Directed||Job==Job.AfterPrank){if(Job==Job.AfterPrank)PlayHop=0;Phase=Phase.AtTarget;Time=0;speed=0;return;}
                if(Job==Job.Fetch||Job==Job.FindMud){
                    Carrying=Job==Job.Fetch;
                    double inset=Math.Min(bounds.Width*.48,300);
                    if(Carrying){StartLeg(Job.Deliver,PaperDestination(bounds));return;}
                    CoatFeet(null);
                    StartLeg(Carrying?Job.Deliver:Job.Mud,Keep(new V(fetchFromLeft?inset:bounds.Width-inset,Pos.Y+45*(rng.NextDouble()-.5)),bounds));
                } else {
                    if(Job==Job.Deliver)NotesDelivered++;
                    if(Job==Job.Deliver&&movedPaperAsPrank)AfterPrank();
                    else Stop();
                }
            }
        }
        void SettleFeet(double dt){
            bool misplaced=false;
            foreach(Foot f in Feet)if((Attach(f.Offset.X,f.Offset.Y,0)-f.Pos).Length>11){misplaced=true;break;}
            if(misplaced||AnySwing())Step(dt,misplaced);
        }
        bool AnySwing(){foreach(Foot f in Feet)if(f.Age>=0)return true;return false;}
        void CoatFeet(Season? material){
            printMaterial=material;dryAt=LifeClock+22;
            foreach(Foot foot in Feet){foot.Coating=8;foot.LastPrint=null;}
        }
        void Stamp(Foot foot){
            if(foot.Pos.X<0||foot.Pos.Y<0||foot.Pos.X>=trailBounds.Width||foot.Pos.Y>=trailBounds.Height)return;
            if((foot.Pos-foot.Origin).Length<4||foot.LastPrint.HasValue&&(foot.Pos-foot.LastPrint.Value).Length<6)return;
            if(SnowUnderfoot){printMaterial=Season.Winter;dryAt=LifeClock+22;foot.Coating=8;}
            if(foot.Coating==0||LifeClock>=dryAt)return;
            int load=foot.Coating--;
            foot.LastPrint=foot.Pos;
            Marks.Add(new Mark(foot.Pos,printMaterial==Season.Winter,foot.Yaw){
                FromOutside=printMaterial,Weight=.35+.65*load/8,Accent=load==6||load==3
            });
            if(Marks.Count>100)Marks.RemoveAt(0);
        }
        void Step(double dt,bool allowNew) {
            sinceStep+=dt;int active=0,group=-1;
            for(int i=0;i<Feet.Count;i++) {
                Foot f=Feet[i];if(f.Age<0)continue;f.Age+=dt;
            double hold=Math.Min(.025,f.Duration*.13);double t=Clamp((f.Age-hold)/(f.Duration-hold),0,1);double w=t<.5?4*t*t*t:1-4*Math.Pow(1-t,3);
                V goal=Attach(f.Offset.X,f.Offset.Y,0)+f.Lead;f.Pos=f.Origin+(goal-f.Origin)*w;
                f.Lift=(Kind==PetKind.Rat?.65:Kind==PetKind.Crow?2.45:2.75)*Math.Pow(Math.Sin(Math.PI*t),1.35);
                f.Yaw=Turn(f.Yaw,Body,dt*16);
                if(t>=1){f.Age=-1;f.Lift=0;Steps++;Stamp(f);}
                else {active++;group=i/2;}
            }
            int capacity=Kind==PetKind.Crow?1:2;
            bool sprint=Job==Job.AfterPrank&&!Greeting&&speed>190;
            if(!allowNew||active>=capacity||sinceStep<(sprint?.018:.035))return;
            double threshold=Kind==PetKind.Rat?8.3:Kind==PetKind.Crow?10:8.8;
            double best=threshold;int next=-1;
            for(int i=0;i<Feet.Count;i++){
                Foot foot=Feet[i];
                if(foot.Age>=0)continue;
                double gap=FootGap(foot);
                if(group>=0&&i/2!=group&&gap<18)continue;
                if(gap>best){best=gap;next=i;}
            }
            if(next<0)return;
            LaunchFoot(next);
            if(capacity==2&&active==0){
                int mate=next^1;
                if(FootGap(Feet[mate])>=threshold*.68)LaunchFoot(mate);
            }
            sinceStep=0;
        }
        double FootGap(Foot foot){
            V delta=Attach(foot.Offset.X,foot.Offset.Y,0)-foot.Pos;
            return Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y/(K*K));
        }
        void LaunchFoot(int index){
            Foot f=Feet[index];
            bool sprint=Job==Job.AfterPrank&&!Greeting&&speed>190;
            f.Age=0;f.Duration=Clamp(8/Math.Max(1,speed),sprint?.028:.06,Kind==PetKind.Crow?.20:.17);
            if(FootGap(f)>17)f.Duration=Math.Min(f.Duration,.085);
            f.Origin=f.Pos;f.Lead=(Attach(f.Offset.X,f.Offset.Y,0)-f.Pos).Unit*2.3;
        }
    }
}

