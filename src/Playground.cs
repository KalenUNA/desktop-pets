using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskTrio {
    enum ItemKind { Crumbs, Cheese, Fish, Seeds, Yarn, Ball, Cap, Feather }
    enum PairGame { Tag, Tussle, Circle, Pass }

    sealed class DeskItem {
        public readonly ItemKind Kind;
        public V Pos,Velocity;
        public Pet Visitor,StoredFor,Defender;
        public bool InMouth,Uncovered,FleeingWithFood,StolenMeal;
        public double DefenceWait;
        public bool Theft {get{return StoredFor!=null&&Visitor!=null&&Visitor!=StoredFor;}}
        public V StorageSpot;
        public double Age,Wait,Touch,Spin;
        public int Uses;
        public bool Food {get{return Kind<=ItemKind.Seeds;}}
        public bool Buried {get{return StoredFor!=null&&!Uncovered&&
            (StoredFor.Kind==PetKind.Dog||StoredFor.Kind==PetKind.Rat);}}
        public bool CanMove {get{return !InMouth&&!Buried&&StoredFor==null;}}
        public double PuttingDown {get{return Visitor==null||!InMouth||Visitor.Phase!=Phase.AtTarget?0:
            Pet.Ease((Touch-(Visitor.Kind==PetKind.Dog?.58:0))/.36);}}
        public V FoodPosition {
            get{
                if(InMouth&&Visitor!=null)return Visitor.Tip+(StorageSpot-Visitor.Tip)*PuttingDown;
                if(Defender!=null){
                    V axis=(Visitor.Pos-Defender.Pos).Unit;
                    return Pos+axis*(7*Math.Sin(Touch*9))+new V(0,-Math.Abs(Math.Sin(Touch*9))*3);
                }
                return Pos;
            }
        }
        public DeskItem(ItemKind kind,V pos){Kind=kind;Pos=pos;Wait=.22;}
        public static readonly string[] Names={"面包屑","奶酪","小鱼","葵花籽","毛线球","皮球","瓶盖","羽毛"};
        // Rows follow the shelf; columns are rat, cat, crow and dog.
        static readonly int[,] interest={{2,0,3,2},{4,0,0,2},{0,4,2,3},{4,0,3,0},{1,4,0,2},{2,3,2,5},{1,1,4,0},{0,4,2,1}};
        public int Interest(Pet p){return interest[(int)Kind,(int)p.Kind];}
        public void Roll(double dt,Size area){
            if(Velocity.Length<1){Velocity=new V();return;}
            V next=Pos+Velocity*dt,kept=Pet.Keep(next,area);
            if(next.X!=kept.X)Velocity.X*=-.55;
            if(next.Y!=kept.Y)Velocity.Y*=-.55;
            Spin+=Velocity.X*dt*.08;Pos=kept;
            Velocity=Velocity*Math.Exp(-dt*(Kind==ItemKind.Feather?6:Kind==ItemKind.Yarn?3:2.4));
        }
    }

    sealed class PairPlay {
        public readonly Pet A,B,Follower;
        public readonly PairGame Game;
        public int Stage {get;private set;}
        readonly V center,axis,side;
        public readonly int Route;
        double hold;
        readonly Random chance;
        V velocity,launchDirection;
        double flight,nextLook,reaction,firstRange,missTime;
        bool rolling,missed;
        public int Kicks {get;private set;}
        public int Catches {get;private set;}
        public int Misses {get;private set;}
        public bool LooseBall {get;private set;}
        public V BallVelocity {get{return velocity;}}
        public Pet Winner {get;private set;}
        Pet Loser {get{return Winner==A?B:A;}}
        double gripA,gripB,surgeA,surgeB,partnerYield;
        V recoil;
        double celebration,setDown,looseGround;
        bool slippedA,slippedB,laidDown;
        V winningEnd;
        bool partnerResponded,stepping;

        V releaseEnd;
        V destA,destB,destFollower;
        Pet leading,watcher;
        V cueStart;
        double noticed,pickA,pickB,dropSpeed;
        public bool GripA {get;private set;}
        public bool GripB {get;private set;}
        static double NoticeBeat(Pet p){
            return p.Kind==PetKind.Dog?.72:p.Kind==PetKind.Crow?.26:p.Kind==PetKind.Rat?.43:.55;
        }
        public bool HasToy {get{return Game==PairGame.Tussle||Game==PairGame.Pass;}}
        public double Spin {get;private set;}
        static V Mouth(Pet p){return p.PlayMouth;}
        V GroundEnd(int sign){return center+axis*(sign*29)+new V(0,-2);}
        V RopeEnd(Pet pet,int sign){
            if(Stage==4&&pet==Loser)return releaseEnd;
            if(Stage==4&&laidDown)return winningEnd;
            return (pet==A?GripA:GripB)?Mouth(pet):GroundEnd(sign);
        }
        public V RopeA{get{return RopeEnd(A,-1);}}
        public V RopeB{get{return RopeEnd(B,1);}}
        public double Slack{get{
            if(Stage==0)return GripA&&GripB?3:7;
            if(Stage==4)return 6;
            return Math.Max(0,4-.55*Math.Max(A.PlayReach.Length,B.PlayReach.Length));
        }}

        public void DrawToy(Graphics g,ItemArt art){
            if(Game==PairGame.Tussle)art.DrawRope(g,RopeA,RopeB,Slack);
            if(Game==PairGame.Pass)art.Draw(g,ItemKind.Ball,(float)ToyPos.X,(float)ToyPos.Y,1.25f,(float)Spin);
        }
        public V ToyPos {get;private set;}
        public double Age {get;private set;}
        public PairPlay(Pet a,Pet b,PairGame game,Size area,Pet follower=null,int route=0):this(a,b,game,area,follower,route,1967){}
        public PairPlay(Pet a,Pet b,PairGame game,Size area,Pet follower,int route,int seed){
            chance=new Random(seed);
            A=a;B=b;Game=game;Follower=follower;
            Route=route;
            V meeting=route==1?a.Pos:route==2?b.Pos:(a.Pos+b.Pos)*.5;
            center=new V(Pet.Clamp(meeting.X,Math.Min(122,area.Width*.5),Math.Max(area.Width*.5,area.Width-122)),
                Pet.Clamp(meeting.Y,Math.Min(110,area.Height*.5),Math.Max(area.Height*.5,area.Height-110)));
            axis=(b.Pos-a.Pos).Length<4?new V(1,0):(b.Pos-a.Pos).Unit;
            if(HasToy)axis=new V(b.Pos.X>=a.Pos.X?1:-1,(route==0?.18:route==1?-.85:1.3)*(b.Pos.Y>=a.Pos.Y?1:-1)).Unit;
            side=new V(-axis.Y,axis.X)*(route==1?-1:1);ToyPos=GroundEnd(-1);
            if(game==PairGame.Pass){
                V toward=(b.Pos-a.Pos).Unit;
                ToyPos=Pet.Keep(a.Pos+toward*(42+chance.NextDouble()*24)+side*(chance.NextDouble()*32-16),area);
                a.Approach(Job.Pair,BallStance(a,ToyPos,area),ToyPos,area);
                Watch(b,a,area);
            }else{
                gripA=.82+chance.NextDouble()*.88;gripB=.82+chance.NextDouble()*.88;
                surgeA=.85+chance.NextDouble()*.45;surgeB=.85+chance.NextDouble()*.45;
                Move(area);
            }
        }
        void Move(Size area){
            V x,y;
            if(Game==PairGame.Tussle&&Stage==0){
                x=GroundEnd(-1)-new V(Math.Sign(axis.X)*MuzzleReach(A),-2);
                y=GroundEnd(1)+new V(Math.Sign(axis.X)*MuzzleReach(B),2);
            }else if(Game==PairGame.Tussle){
                hold=partnerYield=0;stepping=partnerResponded=false;return;
            }else if(Stage==0){x=center-axis*27;y=center+axis*27;}
            else if(Stage==4){x=A.Pos-axis*22+side*(Route==1?48:18);y=B.Pos+axis*(Route==2?48:23)-side*15;}
            else if(Game==PairGame.Tag){
                // One bolts, the other follows; on the second leg the leader changes.
                if(Route==1){
                    // The runner hooks around the chaser, then cuts behind it.
                    x=Stage==1?center+side*24:Stage==2?center-axis*34+side*69:center+axis*57-side*28;
                    y=Stage==1?center+side*71+axis*18:Stage==2?center+axis*32+side*42:center+axis*36+side*10;
                }else if(Route==2){
                    // A short feint followed by a long dash across the meeting place.
                    x=Stage==1?A.Pos:Stage==2?center+axis*81-side*36:center-axis*55-side*18;
                    y=Stage==1?center-axis*9+side*44:Stage==2?center+axis*45-side*20:center-axis*79-side*6;
                }else if(Stage==1){x=center+axis*30+side*24;y=center+axis*82+side*22;}
                else if(Stage==2){x=center-axis*74-side*17;y=center-axis*22-side*14;}
                else{x=center-axis*22+side*20;y=center+axis*25+side*15;}
            }else{
                // One circles the lookout; the lookout later cuts across its route.
                x=Stage==1?center+side*42-axis*11:Stage==2?A.Pos:center+axis*53+side*12;
                y=Stage==1?B.Pos:Stage==2?center-side*26-axis*32:center+axis*15-side*25;
                if(Route==1){
                    x=Stage==1?B.Pos+side*58:Stage==2?A.Pos:center-axis*49;
                    y=Stage==1?B.Pos:Stage==2?center-axis*26+side*20:B.Pos;
                }else if(Route==2){
                    x=Stage==1?center-axis*46-side*35:Stage==2?A.Pos:center+side*68;
                    y=Stage==1?B.Pos:Stage==2?center+side*40+axis*26:center-axis*34;
                }
            }
            destA=Pet.Keep(x,area);destB=Pet.Keep(y,area);hold=noticed=0;
            leading=(Game==PairGame.Tag&&Stage==1||Game!=PairGame.Tag&&Stage==2)?B:A;
            watcher=leading==A?B:A;cueStart=leading.Pos;
            leading.Approach(Job.Pair,leading==A?destA:destB,watcher.Pos,area);
            Watch(watcher,leading,area);
            if(Follower!=null){
                V next=center+side*43;
                if(Stage==1)next=center-axis*18+side*37;
                if(Stage==2)next=center-axis*85-side*42;
                if(Stage==3)next=center+axis*57+side*37;
                destFollower=next;Watch(Follower,watcher,area);
            }
        }
        static void Watch(Pet pet,Pet other,Size area){
            pet.Approach(Job.Pair,pet.Pos,other.Pos,area);
            pet.Phase=Phase.AtTarget;pet.WatchingPlay=true;
        }
        static double MuzzleReach(Pet p){
            return p.Kind==PetKind.Crow?37:p.Kind==PetKind.Cat?25:p.Kind==PetKind.Rat?32:28;
        }
        void ReleaseWatchers(double dt,Size area){
            bool firstPickup=Stage==0&&Game==PairGame.Tussle;
            bool cue=firstPickup?GripA&&pickA>.88:Stage==0&&Game==PairGame.Pass?
                leading.Phase==Phase.AtTarget:(leading.Pos-cueStart).Length>=13||leading.Phase==Phase.AtTarget;
            if(!cue)return;
            watcher.NoticedPlay=true;noticed+=dt;
            if(watcher.WatchingPlay&&noticed>=NoticeBeat(watcher)){
                V goal=watcher==A?destA:destB;
                watcher.Approach(Job.Pair,goal,leading.Pos,area);
                if((goal-watcher.Pos).Length<1)watcher.Phase=Phase.AtTarget;
            }
            if(Follower!=null&&!watcher.WatchingPlay)Follower.NoticedPlay=true;
            if(Follower!=null&&Follower.WatchingPlay&&!watcher.WatchingPlay&&
                ((watcher.Pos-watcher.Start).Length>=10||watcher.Phase==Phase.AtTarget)&&noticed>=NoticeBeat(watcher)+.38)
                Follower.Approach(Job.Pair,destFollower,watcher.Pos,area);
        }
        void PickEnd(Pet pet,int sign,ref double elapsed,double dt){
            if(pet.Phase!=Phase.AtTarget||pet.WatchingPlay)return;
            int dir=-sign*Math.Sign(axis.X);
            pet.Focus=pet.Pos+new V(dir*100,0);
            if(Math.Abs(Pet.Wrap(pet.Body-(dir>0?0:Math.PI)))>.09)return;
            elapsed+=dt;pet.Lean=0;
            V ground=GroundEnd(sign),pivot=pet.ShoulderPivot;
            V from=pet.Tip-pivot,to=ground-pivot;
            double angle=Pet.Wrap(Math.Atan2(to.Y,to.X)-Math.Atan2(from.Y,from.X));
            bool gripping=pet==A?GripA:GripB;
            double dip=gripping?1-Pet.Ease((elapsed-.64)/.45):Pet.Ease((elapsed-.12)/.40);
            pet.PickupAngle=angle*dip;
            // Move the muzzle down over planted paws. Only a closed grip may move the rope.
            double c=Math.Cos(angle),s=Math.Sin(angle);
            V correction=new V(to.X*c+to.Y*s,-to.X*s+to.Y*c)-from;
            pet.PlayReach=correction*dip;
            if(!gripping&&(Mouth(pet)-ground).Length<.25&&elapsed>=.52){
                if(pet==A)GripA=true;else GripB=true;
            }
        }
        static V BallStance(Pet pet,V ball,Size area){
            return Pet.Keep(ball-(ball-pet.Pos).Unit*14,area);
        }
        static V BallFoot(Pet pet){return pet.Attach(14,0,0);}
        static void FollowBall(Pet pet,V ball,Size area){
            V aim=BallStance(pet,ball,area);
            if((aim-pet.Pos).Length<2)return;
            if(pet.Phase==Phase.AtTarget||pet.WatchingPlay)
                pet.Approach(Job.Pair,aim,ball,area);
            else pet.Target=aim;
        }
        bool AdvanceBall(double dt,Size area){
            hold+=dt;
            if(Stage==4){
                if(LooseBall)RollBall(dt,area);
                return hold<(LooseBall?.40:1.0);
            }
            Pet kicker=Stage==2?B:A,receiver=kicker==A?B:A;
            kicker.Focus=ToyPos;receiver.Focus=ToyPos;
            if(Stage==0){
                if(kicker.Phase==Phase.AtTarget&&hold>.28){Stage=1;hold=0;}
                return true;
            }
            if(!rolling){
                V aim=receiver.Pos-ToyPos,forward=(BallFoot(kicker)-kicker.Pos).Unit;
                if((BallFoot(kicker)-ToyPos).Length>13||forward.X*aim.Unit.X+forward.Y*aim.Unit.Y<.42){
                    V stance=Pet.Keep(ToyPos-aim.Unit*16,area);
                    if((stance-kicker.Pos).Length>2&&kicker.Phase==Phase.AtTarget)
                        kicker.Approach(Job.Pair,stance,ToyPos,area);
                    if(hold>4.0)return EndBall(true);
                    return true;
                }
                if(hold<.34)return true;
                V normal=new V(-aim.Unit.Y,aim.Unit.X);
                double spread=(chance.NextDouble()-.5)*Math.Min(115,aim.Length*.90);
                launchDirection=(aim+normal*spread).Unit;
                firstRange=aim.Length;
                velocity=launchDirection*(Math.Sqrt(2*96*Math.Max(28,aim.Length))*(.85+.61*chance.NextDouble()));
                kicker.PlayPaw=launchDirection*10;kicker.PlayReach=launchDirection*3;
                reaction=.14+NoticeBeat(receiver)*.62+chance.NextDouble()*.21;
                rolling=true;missed=false;flight=nextLook=missTime=0;Kicks++;
                return true;
            }
            flight+=dt;
            V before=ToyPos;
            RollBall(dt,area);
            kicker.PlayPaw=launchDirection*(10*(1-Pet.Ease(flight/.23)));
            kicker.PlayReach=kicker.PlayPaw*.3;
            if(kicker.Kind==PetKind.Crow||kicker.Kind==PetKind.Dog)
                kicker.PickupAngle=Math.Cos(kicker.Body)*.36*(1-Pet.Ease(flight/.23));
            if(flight>=reaction){
                receiver.NoticedPlay=true;nextLook-=dt;
                if(nextLook<=0){
                    FollowBall(receiver,ToyPos,area);
                    nextLook=.12+NoticeBeat(receiver)*.18;
                }
                V foot=BallFoot(receiver),segment=ToyPos-before;
                double u=Pet.Clamp(((foot.X-before.X)*segment.X+(foot.Y-before.Y)*segment.Y)/
                    Math.Max(.0001,segment.Length*segment.Length),0,1);
                V nearest=before+segment*u;
                if((nearest-foot).Length<=10&&velocity.Length<172){
                    ToyPos=nearest;velocity=new V();Catches++;
                    receiver.Approach(Job.Pair,receiver.Pos,ToyPos,area);receiver.Phase=Phase.AtTarget;
                    receiver.PlayPaw=(ToyPos-foot)*.7;
                    kicker.PlayPaw=kicker.PlayReach=new V();
                    Watch(kicker,receiver,area);
                    if(Stage==3)return EndBall(false);
                    Stage++;rolling=false;hold=0;return true;
                }
            }
            firstRange=Math.Min(firstRange,(receiver.Pos-ToyPos).Length);
            if(!missed&&((receiver.Pos-ToyPos).Length>firstRange+18||velocity.Length<2&&(receiver.Pos-ToyPos).Length>26)){
                missed=true;Misses++;
            }
            if(missed)missTime+=dt;
            if(missTime>.65||flight>4.3)return EndBall(true);
            return true;
        }
        void RollBall(double dt,Size area){
            V next=ToyPos+velocity*dt,bounded=Pet.Keep(next,area);
            if(bounded.X!=next.X)velocity.X*=-.63;
            if(bounded.Y!=next.Y)velocity.Y*=-.63;
            Spin+=(bounded-ToyPos).Length*6;ToyPos=bounded;
            velocity=velocity.Unit*Math.Max(0,velocity.Length-96*dt);
        }
        bool EndBall(bool loose){
            Stage=4;hold=0;LooseBall=loose;
            A.PlayReach=B.PlayReach=A.PlayPaw=B.PlayPaw=new V();A.PickupAngle=B.PickupAngle=0;
            return true;
        }
        bool FinishContest(double dt,Size area){
            double waveA=.5+.5*Math.Sin(hold*surgeA*6.3);
            double waveB=.5+.5*Math.Sin(hold*surgeB*7.1-1.7);
            gripA-=dt*(.18+.55*waveB)*surgeB;gripB-=dt*(.18+.55*waveA)*surgeA;
            V toward=(B.Pos-A.Pos).Unit;
            double slipA=Pet.Ease(1-gripA/.44),slipB=Pet.Ease(1-gripB/.44);
            A.PlayReach=toward*(13*slipA-9*waveA);B.PlayReach=toward*(9*waveB-13*slipB);
            A.PlayPaw=toward*(9*slipA);B.PlayPaw=toward*(-9*slipB);
            A.PlayHop=-3*waveA;B.PlayHop=-3*waveB;
            Pet slipping=gripA<gripB?A:B;
            bool slipped=slipping==A?slippedA:slippedB;
            if(!slipped&&Math.Min(gripA,gripB)<.40){
                Pet pulling=slipping==A?B:A;
                slipping.Approach(Job.Pair,slipping.Pos+(pulling.Pos-slipping.Pos).Unit*13,pulling.Pos,area);
                slipping.BraceWhileWalking=true;
                if(slipping==A)slippedA=true;else slippedB=true;
            }
            if(Math.Min(gripA,gripB)>0)return true;
            Winner=gripA>gripB?A:B;releaseEnd=Mouth(Loser);looseGround=Loser.Pos.Y-1;
            if(Winner==A)GripB=false;else GripA=false;
            Stage=4;hold=0;stepping=false;recoil=(Loser.Pos-Winner.Pos).Unit;
            Loser.Approach(Job.Pair,Loser.Pos+recoil*25,Winner.Pos,area);
            Loser.BraceWhileWalking=true;
            return true;
        }
        bool ShowWinner(double dt,Size area){
            celebration+=dt;Winner.Focus=Loser.Pos;Loser.Focus=Winner.Pos;
            V end=laidDown?winningEnd:Mouth(Winner);
            dropSpeed+=dt*150;
            releaseEnd.Y=Math.Min(looseGround,releaseEnd.Y+dropSpeed*dt);
            V delta=end-releaseEnd;
            if(delta.Length>58)releaseEnd+=delta.Unit*(delta.Length-58);
            Loser.PlayHop=8*Math.Sin(Math.PI*Pet.Clamp(celebration/.48,0,1));
            Loser.PlayPaw=recoil*(7*(1-Pet.Ease(celebration/.56)));
            Winner.PlayReach=recoil*(-8*(1-Pet.Ease(celebration/.55)));
            if(!stepping&&celebration>.65){
                stepping=true;
                Winner.Approach(Job.Pair,Winner.Pos-recoil*45+side*16,Loser.Pos,area);
                Winner.BraceWhileWalking=true;
            }
            if(stepping&&celebration>1.65&&Winner.Phase==Phase.AtTarget){
                setDown+=dt;
                // Lower the held end into contact and leave it still as the head rises.
                V pivot=Winner.ShoulderPivot;
                V tip=Winner.Tip-pivot;
                V floor=new V(Winner.Tip.X,Winner.Pos.Y-1)-pivot;
                double angle=Pet.Wrap(Math.Atan2(floor.Y,floor.X)-Math.Atan2(tip.Y,tip.X));
                double dip=Pet.Ease(setDown/.46)*(1-Pet.Ease((setDown-.53)/.32));
                Winner.PickupAngle=angle*dip;
                double c=Math.Cos(angle),s=Math.Sin(angle);
                Winner.PlayReach=(new V(floor.X*c+floor.Y*s,-floor.X*s+floor.Y*c)-tip)*dip;
                if(!laidDown&&setDown>=.46){
                    winningEnd=Mouth(Winner);laidDown=true;
                    if(Winner==A)GripA=false;else GripB=false;
                }
            }
            return setDown<1.45&&celebration<6;
        }
        public bool Advance(double dt,Size area){
            Age+=dt;
            if(Game==PairGame.Pass)return AdvanceBall(dt,area);
            if(Stage==4&&Game==PairGame.Tussle)return ShowWinner(dt,area);
            A.Focus=B.Pos;B.Focus=A.Pos;
            if(Follower!=null)Follower.Focus=Stage%2==0?A.Pos:B.Pos;
            if(Stage==0&&Game==PairGame.Tussle){
                PickEnd(A,-1,ref pickA,dt);PickEnd(B,1,ref pickB,dt);
                ReleaseWatchers(dt,area);
                if(!GripB||pickB<1.12)return Age<24;
            }else if(Stage==0||Stage==4||!HasToy)ReleaseWatchers(dt,area);
            bool midToy=HasToy&&Stage>0&&Stage<4;
            if(!HasToy&&Stage>0&&Stage<4){
                // A chase gesture belongs to the animal that actually starts this leg.
                double traveled=(leading.Pos-cueStart).Length;
                double gesture=Math.Sin(Math.PI*Pet.Clamp(traveled/38,0,1));
                V heading=(leading.Target-cueStart).Unit;
                if(leading.Kind==PetKind.Crow)leading.PlayHop=7*gesture;
                else if(leading.Kind==PetKind.Cat){
                    leading.PlayHop=-3*gesture;
                    leading.PlayPaw=heading*(9*gesture);
                }else if(leading.Kind==PetKind.Dog)
                    leading.PickupAngle=Math.Cos(leading.Body)*.22*gesture;
                else leading.PlayReach=heading*(4*gesture);
            }
            if(!midToy&&(A.WatchingPlay||B.WatchingPlay||A.Phase!=Phase.AtTarget||B.Phase!=Phase.AtTarget||
                (Follower!=null&&(Follower.WatchingPlay||Follower.Phase!=Phase.AtTarget))))return Age<24;
            hold+=dt;
            bool contact=Game==PairGame.Tussle&&Stage>0&&Stage<4;
            if(contact){
                Pet striker=Stage==2?B:A,partner=striker==A?B:A;
                V toward=(partner.Pos-striker.Pos).Unit;
                double strength=striker==A?surgeA:surgeB;
                double windup=(Stage==2?.35:.17)/strength;
                double pull=Pet.Ease((hold-windup)*strength/(striker.Kind==PetKind.Dog?.40:.24))
                    *(1-Pet.Ease((hold-.79)/.28));
                double strain=Pet.Clamp((pull*strength-.53)/.47,0,1);
                partnerYield+=Pet.Clamp(strain-partnerYield,-dt*4,dt*3.8);
                double slip=partnerYield;
                double shake=Stage==3?Math.Sin((hold-windup)*22)*3*pull:0;
                striker.PlayReach=toward*(-10*pull)+side*shake;
                partner.PlayReach=toward*(-5*slip);partner.PlayPaw=toward*(-5*strain);
                striker.PlayHop=-2.5*pull;partner.PlayHop=4.5*Math.Sin(Math.PI*slip);
                striker.Lean=1-pull;partner.Lean=slip;
                if(Route!=0&&Stage!=3){
                    V shift=side*((Route==1?25:-21)*strength)+toward*((Stage==1?-9:7)*strength);
                    if(!stepping&&hold>windup+.12){
                        stepping=true;striker.Approach(Job.Pair,striker.Pos+shift,partner.Pos,area);
                        striker.BraceWhileWalking=true;
                    }
                    if(stepping&&!partnerResponded&&((striker.Pos-striker.Start).Length>7||
                        striker.Phase==Phase.AtTarget)&&hold>windup+.40){
                        partnerResponded=true;partner.Approach(Job.Pair,partner.Pos+shift*.83,striker.Pos,area);
                        partner.BraceWhileWalking=true;
                    }
                }
            }
            if(contact){
                // Each pull wears the other grip. A moving foot gives less purchase.
                double load=Pet.Clamp((Math.Max(A.PlayReach.Length,B.PlayReach.Length)-3)/7,0,1);
                if(Stage==1)gripB-=dt*load*surgeA*(B.BraceWhileWalking?.65:.43);
                if(Stage==2)gripA-=dt*load*surgeB*(A.BraceWhileWalking?.65:.43);
                if(Stage==3)return FinishContest(dt,area);
            }
            if(Stage==0&&!HasToy){A.Lean=hold<.26?1:0;}
            if(hold<(Stage==0?(Game==PairGame.Tussle?.25:.65):contact?1.13:.48))return true;
            if(midToy&&(A.Phase!=Phase.AtTarget||B.Phase!=Phase.AtTarget))return Age<24;
            A.BraceWhileWalking=B.BraceWhileWalking=false;
            if(Stage==4)return false;
            A.PlayReach=B.PlayReach=A.PlayPaw=B.PlayPaw=new V();A.PickupAngle=B.PickupAngle=A.PlayHop=B.PlayHop=0;
            Stage++;Move(area);return true;
        }
        public bool Includes(Pet p){return p==A||p==B||p==Follower;}
        public void End(){if(A.Job==Job.Pair)A.Stop();if(B.Job==Job.Pair)B.Stop();if(Follower!=null&&Follower.Job==Job.Pair)Follower.Stop();}
    }

    sealed class Playground {
        public readonly List<DeskItem> Items=new List<DeskItem>();
        public PairPlay Pair {get;private set;}
        readonly Random random;
        readonly double[] rematch=new double[6];
        readonly int[] rounds=new int[6];
        readonly int[,] lastRoute=new int[6,4]; // One-based so zero means a first encounter.
        double time,checkVisitors,nextTheft=12;
        public Playground(int seed){random=new Random(seed);}
        public DeskItem Add(ItemKind kind,V pos,Size area){
            if(Items.Count>=20)Remove(Items.Find(loose=>loose.StoredFor==null&&!loose.InMouth));
            var item=new DeskItem(kind,Pet.Keep(pos,area));Items.Add(item);return item;
        }
        public void Release(DeskItem item){
            if(item.Visitor!=null&&item.Visitor.Job==Job.Prop)item.Visitor.Stop();
            if(item.Defender!=null&&item.Defender.Job==Job.Prop)item.Defender.Stop();
            item.Visitor=item.Defender=null;item.Touch=item.DefenceWait=0;
            item.InMouth=item.Uncovered=item.FleeingWithFood=item.StolenMeal=false;
        }
        public void MoveByHand(DeskItem item){
            Release(item);item.StoredFor=null;item.Age=0;item.Velocity=new V();
        }
        public void Remove(DeskItem item){Release(item);Items.Remove(item);}
        public static int CacheLimit(Pet pet){return pet.Kind==PetKind.Crow||pet.Kind==PetKind.Rat?3:2;}
        public IEnumerable<DeskItem> CachedFoods(Pet pet){
            foreach(var item in Items)if(item.StoredFor==pet)yield return item;
        }
        static V CacheSlot(V anchor,int slot,Size area){
            int inward=anchor.X<area.Width/2?1:-1;
            V offset=slot==0?new V():new V(inward*(slot==1?13:5),slot==1?-3:11);
            return KeepFood(anchor+offset,area);
        }
        V NextCacheSpot(Pet pet,Size area){
            V anchor=pet.FoodCacheSpot(area);
            for(int slot=0;slot<CacheLimit(pet);slot++){
                V at=CacheSlot(anchor,slot,area);
                if(!Items.Exists(item=>item.StoredFor==pet&&(item.Pos-at).Length<8))return at;
            }
            return CacheSlot(anchor,0,area);
        }
        public void RestoreFood(Pet pet,ItemKind kind,V spot,int bitesLeft,Size area){
            var item=Add(kind,spot,area);
            item.Pos=KeepFood(spot,area);item.StoredFor=pet;item.Uses=3-bitesLeft;item.Wait=1;
        }
        public void MoveCache(Pet pet,Size area){
            V anchor=pet.FoodCacheSpot(area);
            int slot=0;
            foreach(var item in CachedFoods(pet)){
                Release(item);item.Pos=CacheSlot(anchor,slot++,area);
            }
            foreach(var moving in Items)if(moving.Visitor==pet&&moving.InMouth&&!moving.FleeingWithFood){
                moving.StorageSpot=NextCacheSpot(pet,area);
                moving.Touch=0;
                ApproachItem(moving,pet,moving.StorageSpot,area);
            }
        }
        public static V KeepFood(V point,Size area){
            return new V(Pet.Clamp(point.X,10,Math.Max(10,area.Width-10)),
                Pet.Clamp(point.Y,14,Math.Max(14,area.Height-14)));
        }
        public void ClearItems(){while(Items.Count>0)Remove(Items[Items.Count-1]);}
        public void EndPair(){if(Pair!=null){Pair.End();Pair=null;}}
        public void Cancel(Pet pet){
            if(Pair!=null&&Pair.Includes(pet))EndPair();
            foreach(DeskItem item in Items)if(item.Visitor==pet||item.Defender==pet){
                if(item.InMouth)item.Age=0;
                Release(item);item.Wait=2.5;
            }
        }
        static int Key(Pet a,Pet b){int hi=Math.Max((int)a.Kind,(int)b.Kind);return hi*(hi-1)/2+Math.Min((int)a.Kind,(int)b.Kind);}
        public bool TryPair(List<Pet> pets,Predicate<Pet> visible,Size area,int activity,bool manual){
            if(Pair!=null||(!manual&&activity==0))return false;
            Pet first=null,second=null;double best=double.MinValue;
            for(int i=0;i<pets.Count;i++)for(int j=i+1;j<pets.Count;j++){
                Pet a=pets[i],b=pets[j];
                if(!visible(a)||!visible(b)||a.Job!=Job.Wander||b.Job!=Job.Wander)continue;
                int key=Key(a,b);double dist=(a.Pos-b.Pos).Length;
                if(!manual&&(rematch[key]>time||dist>340))continue;
                double score=random.NextDouble()*35-dist*.1-rounds[key]*35;
                if(score>best){best=score;first=a;second=b;}
            }
            if(first==null)return false;
            int k=Key(first,second);
            PairGame game=(PairGame)((rounds[k]+k)%4);
            if(game==PairGame.Tussle||game==PairGame.Pass){
                if(area.Width<(game==PairGame.Pass?206:177))return false;
                if(random.Next(2)==0){Pet swap=first;first=second;second=swap;}
            }
            Pet follower=null;
            if(game==PairGame.Tag){
                follower=pets.Find(p=>p!=first&&p!=second&&visible(p)&&p.Job==Job.Wander&&
                    (p.Pos-(first.Pos+second.Pos)*.5).Length<=195&&(manual||
                    (rematch[Key(first,p)]<=time&&rematch[Key(second,p)]<=time)));
                if(follower!=null){double until=time+(activity==2?35:70);
                    rematch[Key(first,follower)]=until;rematch[Key(second,follower)]=until;}
            }
            int previous=lastRoute[k,(int)game];
            int route=previous==0?random.Next(3):(previous+random.Next(2))%3;
            lastRoute[k,(int)game]=route+1;
            Pair=new PairPlay(first,second,game,area,follower,route,random.Next());
            rounds[k]++;rematch[k]=time+(activity==2?35:70);return true;
        }
        const double ReturnHunger=60;
        static readonly double[] hungerRates={.30,.18,.27,.23};
        static readonly double[] biteSeconds={.30,.44,.27,.58};
        bool TryStore(DeskItem item,Pet pet,List<Pet> pets,Predicate<Pet> visible,Size area){
            if(item.StoredFor!=null||item.Uses>0)return false;
            int stored=0;
            foreach(var other in Items)if(other.StoredFor==pet)stored++;
            if(stored>=CacheLimit(pet))return false;
            double limit=pet.Kind==PetKind.Rat?57:pet.Kind==PetKind.Crow?48:pet.Kind==PetKind.Dog?45:0;
            if(pet.Kind==PetKind.Cat&&pets.Exists(other=>other!=pet&&visible(other)&&(other.Pos-item.Pos).Length<65))
                limit=47;
            if(pet.Hunger>=limit)return false;
            item.StorageSpot=NextCacheSpot(pet,area);
            if((item.StorageSpot-item.Pos).Length<18)return false;
            item.InMouth=true;item.Touch=0;item.Velocity=new V();
            ApproachItem(item,pet,item.StorageSpot,area);
            return true;
        }
        static void ApproachItem(DeskItem item,Pet pet,V point,Size area){
            V dir=(point-pet.Pos).Unit;
            if(dir.Length<.5)dir=new V(1,0);
            V at=item.Food?pet.FoodStance(point,area):point-dir*(pet.Kind==PetKind.Cat?19:26)+new V(0,8);
            item.Visitor=pet;pet.Approach(Job.Prop,at,point,area);
        }
        void Visit(DeskItem item,List<Pet> pets,Predicate<Pet> visible,Size area){
            if(item.StoredFor!=null)return;
            Pet best=null;double score=double.MinValue;
            foreach(Pet p in pets){
                if(!visible(p)||p.Job!=Job.Wander||item.Interest(p)==0)continue;
                double value=item.Interest(p)*120-(p.Pos-item.Pos).Length;
                if(item.Food)value+=2*p.Hunger;
                if(value>score){score=value;best=p;}
            }
            if(best==null)return;
            ApproachItem(item,best,item.Pos,area);
        }
        void LookForTheft(List<Pet> pets,Predicate<Pet> available,Predicate<Pet> shown,Size area){
            if(time<nextTheft||Items.Exists(item=>item.Theft||item.FleeingWithFood))return;
            nextTheft=time+4;
            DeskItem target=null;Pet thief=null;double best=double.MinValue;
            foreach(var item in Items){
                Pet owner=item.StoredFor;
                if(owner==null||item.Visitor!=null||item.Wait>0||!shown(owner))continue;
                foreach(var pet in pets){
                    if(pet==owner||pet.Job!=Job.Wander||!available(pet)||pet.Hunger<48||item.Interest(pet)==0)continue;
                    double distance=(pet.Pos-item.Pos).Length;
                    if(distance>330)continue;
                    double score=pet.Hunger+item.Interest(pet)*9-distance*.10;
                    if(score>best){best=score;target=item;thief=pet;}
                }
            }
            if(target==null)return;
            ApproachItem(target,thief,target.Pos,area);
            nextTheft=time+34+random.NextDouble()*16;
        }
        void Snatch(DeskItem item,Size area){
            Pet thief=item.Visitor;
            V away=(item.Pos-item.StoredFor.Pos).Unit;
            if(away.Length<.1)away=new V();
            double side=item.Pos.X<area.Width/2?1:-1;
            V escape=KeepFood(item.Pos+new V(69*side,22)+away*18,area);
            Release(item);
            item.StoredFor=null;item.Age=0;item.StorageSpot=escape;
            item.InMouth=item.FleeingWithFood=item.StolenMeal=true;
            ApproachItem(item,thief,escape,area);
        }
        void TickTheft(DeskItem item,double dt,Predicate<Pet> available,Predicate<Pet> shown,Size area){
            Pet thief=item.Visitor,owner=item.StoredFor;
            if(!shown(owner)){Release(item);item.Wait=2.5;return;}
            if(item.Defender!=null){
                if(owner.Job!=Job.Prop){
                    Release(item);item.Wait=2.5;return;
                }
                if(!available(owner))return;
                if(owner.Phase!=Phase.AtTarget){
                    item.DefenceWait+=dt;
                    if(item.DefenceWait>=3){Release(item);item.Wait=2.5;}
                    return;
                }
                item.Touch+=dt;
                owner.Focus=thief.Focus=item.Pos;
                V axis=(thief.Pos-owner.Pos).Unit;
                double pull=Math.Sin(item.Touch*9),counter=Math.Sin(Math.Max(0,item.Touch-.12)*9);
                owner.Lean=.5+.5*pull;thief.Lean=.5-.5*counter;
                owner.PlayReach=axis*(5*pull);thief.PlayReach=axis*(5*counter);
                owner.PlayHop=2*Math.Max(0,-pull);thief.PlayHop=2*Math.Max(0,counter);
                if(item.Touch<1.32)return;
                if(random.Next(100)<70){
                    Release(item);item.Wait=1.8;
                }else Snatch(item,area);
                return;
            }
            if(thief.Phase!=Phase.AtTarget)return;
            item.Touch+=dt;thief.Lean=Pet.Ease(item.Touch/.35);
            if(item.Touch<.42)return;
            if(owner.Job==Job.Wander&&available(owner)&&(owner.Pos-item.Pos).Length<=85){
                item.Defender=owner;item.Touch=0;item.Uncovered=true;
                owner.Approach(Job.Prop,owner.FoodStance(item.Pos,area,thief.Pos),item.Pos,area);
            }else Snatch(item,area);
        }
        public void Tick(double dt,List<Pet> pets,Predicate<Pet> visible,Size area,DeskItem dragging,Predicate<Pet> shown=null){
            time+=dt;
            if(shown==null)shown=visible;
            foreach(Pet pet in pets)if(shown(pet))pet.Hunger=Math.Min(100,pet.Hunger+dt*hungerRates[(int)pet.Kind]);
            if(Pair!=null){
                if(!visible(Pair.A)||!visible(Pair.B)||Pair.A.Job!=Job.Pair||Pair.B.Job!=Job.Pair||
                    (Pair.Follower!=null&&(!visible(Pair.Follower)||Pair.Follower.Job!=Job.Pair)))EndPair();
                else if(!Pair.Advance(dt,area)){
                    if(Pair.LooseBall){
                        DeskItem loose=Add(ItemKind.Ball,Pair.ToyPos,area);
                        loose.Velocity=Pair.BallVelocity;loose.Spin=Pair.Spin*Math.PI/180;loose.Wait=2;
                    }
                    EndPair();
                }
            }
            checkVisitors-=dt;bool search=checkVisitors<=0;
            if(search){
                checkVisitors=.24;
                foreach(DeskItem item in Items){
                    Pet owner=item.StoredFor;
                    if(owner!=null&&item.Visitor==null&&item.Wait<=0&&owner.Hunger>=ReturnHunger&&
                       owner.Job==Job.Wander&&visible(owner))ApproachItem(item,owner,item.Pos,area);
                }
                LookForTheft(pets,visible,shown,area);
            }
            for(int i=Items.Count-1;i>=0;i--){
                DeskItem item=Items[i];
                if(item==dragging)continue;
                item.Age+=dt;item.Wait-=dt;item.Roll(dt,area);
                if(item.Visitor==null){
                    if(item.StoredFor==null&&item.Age>(item.Food?80:150)){Remove(item);continue;}
                    if(search&&item.Wait<=0&&item.Velocity.Length<2)Visit(item,pets,visible,area);
                    continue;
                }
                Pet visitor=item.Visitor;
                if(visitor.Job!=Job.Prop||!shown(visitor)){
                    if(item.InMouth){item.Pos=KeepFood(item.Pos,area);item.Age=0;}
                    Release(item);item.Wait=2.5;continue;
                }
                if(!visible(visitor))continue;
                if(item.Theft){TickTheft(item,dt,visible,shown,area);continue;}
                if(item.InMouth){
                    visitor.Focus=item.StorageSpot;
                    if(visitor.Phase==Phase.AtTarget){
                        item.Touch+=dt;
                        visitor.Lean=Pet.Ease(item.Touch/.36);
                    }
                    item.Pos=KeepFood(item.FoodPosition,area);
                    if(item.Touch<(visitor.Kind==PetKind.Dog?1.32:.52))continue;
                    item.Pos=item.StorageSpot;
                    if(item.FleeingWithFood){
                        item.FleeingWithFood=item.InMouth=false;item.Touch=0;
                    }else{
                        Release(item);item.StoredFor=visitor;item.Wait=8;
                    }
                    continue;
                }
                if(visitor.Phase!=Phase.AtTarget)continue;
                item.Touch+=dt;visitor.Focus=item.Pos;
                if(item.Buried){
                    visitor.Lean=Pet.Ease(item.Touch/.29);
                    if(item.Touch>=(visitor.Kind==PetKind.Dog?.96:.44)){
                        item.Uncovered=true;item.Touch=0;
                    }
                    continue;
                }
                double beat=visitor.Kind==PetKind.Crow?13:visitor.Kind==PetKind.Rat?10:7;
                visitor.Lean=.5+.5*Math.Sin(item.Touch*beat);
                visitor.PlayHop=item.Food?0:(visitor.Kind==PetKind.Cat?4:visitor.Kind==PetKind.Crow?2:1)*Math.Max(0,Math.Sin(item.Touch*beat));
                if(item.Touch<(item.Food?biteSeconds[(int)visitor.Kind]:.48))continue;
                if(item.Food&&TryStore(item,visitor,pets,shown,area))continue;
                item.Uses++;
                if(item.Food){
                    visitor.Hunger=Math.Max(0,visitor.Hunger-13);
                    if(item.Uses>=3){
                        bool stolen=item.StolenMeal;
                        Remove(item);
                        if(stolen)visitor.AfterPrank();
                        continue;
                    }
                    item.Touch=0;continue;
                }
                V push=(item.Pos-visitor.Pos).Unit;
                if(push.Length<.1)push=new V(1,0);
                double shove=visitor.Kind==PetKind.Rat?.62:visitor.Kind==PetKind.Crow?.83:1;
                item.Velocity=push*(item.Kind==ItemKind.Feather?68:item.Kind==ItemKind.Yarn?96:153)*shove;
                // Give other animals a turn; after three hits let the toy rest.
                Release(item);item.Wait=item.Uses%3==0?10+random.NextDouble()*7:1.5;
            }
        }
    }
}
