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
    enum Job { Wander, Chase, Tug, Fetch, Deliver, Mud, FindMud, SeasonalPlay, Prop, Pair, FindTwig, BringTwig, Weave, Scout, Rummage, PickPaper, Habitat, SeasonReturn, Nap }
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
    }
    sealed class Mark {
        public V Pos;public double Life,Yaw;public bool Snow;public Season? FromOutside;public bool Accent;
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
        public double PlayHop;
        public bool Directed {get{return Job==Job.Prop||Job==Job.Pair;}}
        public double Body,Head,Lean,Time,TravelTime,IdleTime,LifeClock;
        public Phase Phase;public Job Job;
        public bool Carrying,Gripping,Picture;
        public bool MouthCarry;
        public const int NestCapacity=8, NestRestMinimum=3;
        // Start across the near rim so the first finds stay visible under the resting crow.
        static readonly V[] nestSlots={
            new V(-10,7),new V(0,9),new V(10,7),new V(17,0),
            new V(10,-7),new V(0,-9),new V(-10,-7),new V(-17,0)
        };
        public readonly List<NestIcon> Finds=new List<NestIcon>();
        public int NestSticks{get{return Finds.Count;}}
        public bool NestReady{get{return NestSticks>=NestRestMinimum;}}
        public static V NestSlot(int index){return nestSlots[index];}
        public V NestDrop(Size bounds){return Nest(bounds)+NestSlot(Math.Min(NestSticks,NestCapacity-1));}
        public int NestVersion;
        public NestIcon Treasure;
        public bool AtIcon;
        int stopsRemaining;
        public V TwigSpot;
        public void PickUpPaper(V contact,Size bounds,bool picture){
            Stop();Picture=picture;MouthCarry=true;stopsRemaining=1+rng.Next(2);
            V approach=contact-Pos;double yaw=Math.Atan2(approach.Y/K,approach.X);
            double reach=Kind==PetKind.Crow?37:Kind==PetKind.Cat?25:Kind==PetKind.Dog?28:32;
            StartLeg(Job.PickPaper,Keep(contact-new V(reach*Math.Cos(yaw),K*(reach*Math.Sin(yaw)-18)),bounds));
        }
        public V Nest(Size bounds){return Keep(new V(bounds.Width*NestFraction.X,bounds.Height*NestFraction.Y),bounds);}
        V NextPaperSpot(Size bounds){
            V dest=RandomSpot(bounds),delta=dest-Pos;
            if(delta.Length<65)delta=new V(Pos.X<bounds.Width/2?110:-110,Pos.Y<bounds.Height/2?45:-45);
            return Keep(Pos+delta.Unit*Math.Min(delta.Length,150+rng.NextDouble()*110),bounds);
        }
        public bool SnowUnderfoot,OutsideSnow;
        int trailSteps; Size trailBounds;
        public int NotesDelivered,Steps;
        readonly Random rng;
        double speed,gripStart,chaseLimit,nearPointerTime;
        double sinceStep;
        int photoEdge; double edgeAlong;
        bool fetchFromLeft;
        public bool StartedAntic {get;private set;}
        public V GripFrom;
        public double GripResistance;
        public Pet(PetKind kind,V pos,int seed,Func<Season> calendar=null) {
            seasonNow=calendar??Seasons.Today;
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
                +new V(Math.Cos(DrawHead)*(reach+.9*lean),Math.Sin(DrawHead)*(reach+.9*lean)*K-(Gripping?PlayHop:0));
        }}
        public static V Keep(V p,Size s){return new V(Clamp(p.X,48,Math.Max(48,s.Width-48)),Clamp(p.Y,48,Math.Max(48,s.Height-29)));}
        V RandomSpot(Size s){return Keep(new V(rng.NextDouble()*s.Width,rng.NextDouble()*s.Height),s);}
        public void ForageAt(V icon,NestIcon treasure,Size bounds){
            if(Kind!=PetKind.Crow)return;
            Stop();AtIcon=true;Treasure=treasure;TwigSpot=icon;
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
        public void Stop(){if(Treasure!=null){Treasure.Dispose();Treasure=null;}Phase=Phase.Idle;Job=Job.Wander;IdleTime=1.1+rng.NextDouble()*2.2;Lean=PlayHop=0;Act=HabitatAct.None;GripResistance=0;trailSteps=0;AtIcon=false;MouthCarry=Carrying=Gripping=false;speed=0;}
        public void Approach(Job job,V destination,V look,Size bounds){
            PlayHop=0;Focus=look;StartLeg(job,Keep(destination,bounds));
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
        void StartLeg(Job job,V goal){Job=job;Start=Pos;Target=goal;Phase=Phase.Look;Time=TravelTime=0;speed=0;Lean=0;}
        public void Update(double dt,Size bounds,V pointer,bool allowAntic=true,bool allowFetch=true) {
            StartedAntic=false;
            LifeClock+=dt;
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
                Lean=Math.Sin(Math.PI*Math.Min(1,Time/.6));
                SettleFeet(dt);
                if(Time>=.6){
                    if(Finds.Count==NestCapacity){if(Finds[0]!=null)Finds[0].Dispose();Finds.RemoveAt(0);}
                    Finds.Add(Treasure);Treasure=null;NestVersion++;
                    if(NestReady)HabitatLeg(HabitatAct.NestRest,Nest(bounds));
                    else Stop();
                }
                return;
            }
            if(Phase==Phase.AtTarget){
                V toward=Focus-Pos;
                if(toward.Length>1){
                    double angle=Math.Atan2(toward.Y/K,toward.X);
                    Head=Turn(Head,angle,dt*8);Body=Turn(Body,angle,dt*3.2);
                }
                SettleFeet(dt);
                return;
            }
            bool chasing=(Job==Job.Chase||Job==Job.Tug)&&!Gripping;
            if(chasing){
                V desiredBody=pointer-(Tip-Pos);
                Target=new V(Clamp(desiredBody.X,0,bounds.Width-1),Clamp(desiredBody.Y,0,bounds.Height-1));
            }
            V delta=Target-Pos;double dist=delta.Length;
            double course=dist>.01?Math.Atan2(delta.Y/K,delta.X):Body;
            double facing=(Carrying&&!MouthCarry)||Gripping?course+Math.PI:course;
            V interest=chasing?pointer-Pos:delta;
            double gaze=chasing?Math.Atan2(interest.Y/K,interest.X):facing;
            Head=Turn(Head,gaze,dt*8);
            if(Phase==Phase.Look){if(AnySwing())Step(dt,false);Lean=Ease(Time/.32);if(Time>=.45){Phase=Phase.Move;Time=0;}return;}
            TravelTime+=dt;
            Body=Turn(Body,facing,dt*4.8);
            Lean=1-Ease((Pos-Start).Length/24);
            if(chasing && (Tip-pointer).Length<(Job==Job.Tug?13:9)){
                if(Job==Job.Tug){
                    Gripping=true;GripFrom=pointer;gripStart=TravelTime;
                    speed=0;
                    V retreat=new V(-Math.Cos(Body),-K*Math.Sin(Body)).Unit;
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
            if(Gripping){
                // Plant, yield under the player's pull, then push off with the hind feet.
                double age=TravelTime-gripStart,phase=age%.74;
                double stroke=Ease((phase-.17)/.09)*(1-Ease((phase-.46)/.13));
                double brace=(1-stroke)*GripResistance;
                Lean=.28+.70*brace;PlayHop=-3.2*brace;
                desired=100+150*stroke+GripResistance*(155*stroke-155*(1-stroke));
                if(dist<1){
                    V center=new V(bounds.Width*.5,bounds.Height*.5);
                    Target=Keep(Pos+(center-Pos).Unit*320,bounds);
                }
            }
            // Shorten translation during a tight pivot so planted feet have time to exchange support.
            desired*=.28+.72*Math.Max(0,Math.Cos(Wrap(facing-Body)));
            double extension=0;
            foreach(Foot foot in Feet)extension=Math.Max(extension,FootGap(foot));
            desired*=Clamp((31-extension)/12,.18,1);
            speed=Math.Min(desired,speed+dt*(Gripping?1200:280));
            if(dist>.75){Pos+=delta.Unit*Math.Min(dist,speed*dt);if(Gripping&&speed<0)Pos=Keep(Pos,bounds);}
            bool launch=(Steps>0&&extension>13)||(Pos-Start).Length>=(Kind==PetKind.Crow?10.5:Kind==PetKind.Cat?8.25:9);
            if(launch || AnySwing()) Step(dt,launch);
            if(!chasing && dist<1.0){
                if(Gripping)return;
                if(Job==Job.Habitat){AtHabitat(bounds);return;}
                if(Job==Job.SeasonalPlay&&PlaySeason!=Season.Summer){
                    trailSteps=14;trailBounds=bounds;
                    double inset=Math.Min(245,bounds.Width*.47);
                    StartLeg(Job.SeasonReturn,Keep(new V(fetchFromLeft?inset:bounds.Width-inset,Pos.Y+35*(rng.NextDouble()-.5)),bounds));return;
                }
                if(Job==Job.PickPaper){Carrying=true;StartLeg(Job.Deliver,NextPaperSpot(bounds));return;}
                if(Job==Job.FindTwig){
                    if(AtIcon)StartLeg(Job.Rummage,Pos);
                    else StartLeg(Job.BringTwig,BeakApproach(NestDrop(bounds),bounds));
                    return;
                }
                if(Job==Job.BringTwig){StartLeg(Job.Weave,Nest(bounds));return;}
                if(Job==Job.Deliver&&MouthCarry&&stopsRemaining>0){
                    stopsRemaining--;StartLeg(Job.Deliver,NextPaperSpot(bounds));return;
                }
                if(Directed){Phase=Phase.AtTarget;Time=0;speed=0;return;}
                if(Job==Job.Fetch||Job==Job.FindMud){
                    Carrying=Job==Job.Fetch;
                    double inset=Math.Min(bounds.Width*.48,300);
                    if(Carrying){StartLeg(Job.Deliver,PaperDestination(bounds));return;}
                    StartLeg(Carrying?Job.Deliver:Job.Mud,Keep(new V(fetchFromLeft?inset:bounds.Width-inset,Pos.Y+45*(rng.NextDouble()-.5)),bounds));
                } else {if(Job==Job.Deliver)NotesDelivered++;Stop();}
            }
        }
        void SettleFeet(double dt){
            bool misplaced=false;
            foreach(Foot f in Feet)if((Attach(f.Offset.X,f.Offset.Y,0)-f.Pos).Length>11){misplaced=true;break;}
            if(misplaced||AnySwing())Step(dt,misplaced);
        }
        bool AnySwing(){foreach(Foot f in Feet)if(f.Age>=0)return true;return false;}
        void Step(double dt,bool allowNew) {
            sinceStep+=dt;int active=0,group=-1;
            for(int i=0;i<Feet.Count;i++) {
                Foot f=Feet[i];if(f.Age<0)continue;f.Age+=dt;
                double hold=Math.Min(.025,f.Duration*.13);double t=Clamp((f.Age-hold)/(f.Duration-hold),0,1);double w=t<.5?4*t*t*t:1-4*Math.Pow(1-t,3);
                V goal=Attach(f.Offset.X,f.Offset.Y,0)+f.Lead;f.Pos=f.Origin+(goal-f.Origin)*w;
                f.Lift=(Kind==PetKind.Rat?.65:Kind==PetKind.Crow?2.45:2.75)*Math.Pow(Math.Sin(Math.PI*t),1.35);
                f.Yaw=Turn(f.Yaw,Body,dt*16);
                if(t>=1){f.Age=-1;f.Lift=0;Steps++;if(Job==Job.SeasonReturn&&trailSteps>0&&f.Pos.X>=0&&f.Pos.X<trailBounds.Width){
                        Marks.Add(new Mark(f.Pos,PlaySeason==Season.Winter,f.Yaw){FromOutside=PlaySeason,Accent=trailSteps%3==1});
                        trailSteps--;
                    }else if(SnowUnderfoot||Job==Job.Mud)Marks.Add(new Mark(f.Pos,SnowUnderfoot,f.Yaw));
                    if(Marks.Count>100)Marks.RemoveAt(0);}
                else {active++;group=i/2;}
            }
            int capacity=Kind==PetKind.Crow?1:2;
            if(!allowNew||active>=capacity||sinceStep<.035)return;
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
            f.Age=0;f.Duration=Clamp(8/Math.Max(1,speed),.06,Kind==PetKind.Crow?.20:.17);
            if(FootGap(f)>17)f.Duration=Math.Min(f.Duration,.085);
            f.Origin=f.Pos;f.Lead=(Attach(f.Offset.X,f.Offset.Y,0)-f.Pos).Unit*2.3;
        }
    }
}

