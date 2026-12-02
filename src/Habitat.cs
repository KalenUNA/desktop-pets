using System;
using System.Drawing;

namespace DeskTrio {
    enum HabitatAct { None, FindBone, CarryBone, Bury, DigHole, EnterHole, RestInside, LeaveHole, SeekBed, CatNap, NestRest, Unbury, Chew, Doze, LeaveBed }
    sealed partial class Pet {
        public HabitatAct Act;
        public V HabitatProp, BuriedAt;
        public bool HasBurial, HasHole;
        public bool BedChosen;
        public RectangleF[] BedMask;
        public double BedSize;
        public void SetBed(V center,double size,RectangleF[] mask){
            HabitatProp=center;BedSize=size;BedMask=mask;
            Target=center+new V(0,Math.Min(9,size*.23));BedChosen=true;
        }
        public int DigSide{get{return HabitatProp.X>=Pos.X?1:-1;}}
        static V DigStance(V pit,Size world){
            int side=pit.X>world.Width*.5?1:-1;
            return pit-new V(side*22,1);
        }
        public const double DiveTime=1.12,FillStart=2.60,BoneDrop=1.88,FinishBury=3.85;
        bool holeOnLeft,peekAgain;
        double holeHeight;
        public V NestFraction;
        public void ChooseNestSite(){
            // Locations are proportional so a remembered nest follows the desktop on resize.
            NestFraction=new V(.12+.76*rng.NextDouble(),.16+.68*rng.NextDouble());
        }
        public void PlaceNest(V point,Size world){
            V center=Keep(point,world);
            NestFraction=new V(center.X/world.Width,center.Y/world.Height);NestVersion++;
            if(Job==Job.BringTwig||Job==Job.Weave)StartLeg(Job.BringTwig,BeakApproach(center,world));
            else if(Act==HabitatAct.NestRest)HabitatLeg(HabitatAct.NestRest,center);
        }
        public V Hole(Size world){
            return new V(holeOnLeft?16:world.Width-16,Clamp(world.Height*holeHeight,25,Math.Max(25,world.Height-17)));
        }
        public double BurrowScale {
            get{
                if(Act==HabitatAct.RestInside)return 0;
                if(Act==HabitatAct.EnterHole)return 1-Ease(Time/DiveTime);
                if(Act==HabitatAct.LeaveHole)return Ease(Time/DiveTime);
                return 1;
            }
        }
        V StandBy(V item){
            double yaw=Math.Atan2((item.Y-Pos.Y)/K+18,item.X-Pos.X);
            double reach=Kind==PetKind.Dog?28:25;
            return item-new V(reach*Math.Cos(yaw),K*(reach*Math.Sin(yaw)-19));
        }
        void HabitatLeg(HabitatAct act,V goal){
            StartLeg(Job.Habitat,goal);Act=act;
        }
        void BeginHabitat(Size world){
            if(Kind==PetKind.Dog){
                if(HasBurial){HabitatProp=BuriedAt;HabitatLeg(HabitatAct.Unbury,DigStance(BuriedAt,world));return;}
                HabitatProp=Keep(Pos+new V(rng.Next(2)==0?-1:1,rng.NextDouble()-.5)*125,world);
                HabitatLeg(HabitatAct.FindBone,StandBy(HabitatProp));
            }else if(Kind==PetKind.Rat){
                if(!HasHole){holeOnLeft=rng.Next(2)==0;holeHeight=rng.Next(2)==0?.10:.90;}
                peekAgain=rng.Next(3)!=0;V mouth=Hole(world);
                HabitatLeg(HabitatAct.DigHole,mouth+new V(holeOnLeft?43:-43,5));
            }else if(Kind==PetKind.Cat){
                BedMask=null;BedChosen=false;if(!PreferSavedBed)HabitatProp=new V(Pos.X<world.Width*.5?10:world.Width-10,Clamp(Pos.Y,35,world.Height-18));
                HabitatLeg(HabitatAct.SeekBed,HabitatProp);
            }
        }
        void AtHabitat(Size world){
            if(Act==HabitatAct.FindBone){
                V spot=Keep(new V((rng.Next(2)==0?.10:.90)*world.Width,world.Height*(.18+.65*rng.NextDouble())),world);
                HabitatProp=spot;
                HabitatLeg(HabitatAct.CarryBone,DigStance(spot,world));return;
            }
            if(Act==HabitatAct.LeaveBed){Stop();return;}
            Phase=Phase.AtTarget;Time=0;speed=0;
            if(Act==HabitatAct.CarryBone)Act=HabitatAct.Bury;
            if(Act==HabitatAct.Bury||Act==HabitatAct.Unbury)Body=Head=DigSide>0?0:Math.PI;
            if(Act==HabitatAct.SeekBed)Act=HabitatAct.CatNap;
        }
        public double NapDuration { get {return Act==HabitatAct.NestRest?4.5:Act==HabitatAct.CatNap?8:7;} }
        void WorkAtHabitat(double dt,Size world){
            SettleFeet(dt);
            if(Act==HabitatAct.DigHole){
                double yaw=holeOnLeft?Math.PI:0;
                Head=Turn(Head,yaw,dt*9);Body=Turn(Body,yaw,dt*6);
                Lean=HasHole?0:.5-.5*Math.Cos(Time*13);
                if(Time>=(HasHole?.65:1.45)){HasHole=true;Act=HabitatAct.EnterHole;Time=0;}
            }else if(Act==HabitatAct.EnterHole&&Time>=DiveTime){
                Act=HabitatAct.RestInside;Time=0;Body=Head=holeOnLeft?0:Math.PI;
            }else if(Act==HabitatAct.RestInside&&Time>1.55){Act=HabitatAct.LeaveHole;Time=0;}
            else if(Act==HabitatAct.LeaveHole&&Time>=DiveTime+.18){
                if(peekAgain){peekAgain=false;Act=HabitatAct.DigHole;Time=0;}else Stop();
            }
            else if(Act==HabitatAct.Bury){
                if(Time>FinishBury){HasBurial=true;BuriedAt=HabitatProp;Stop();}
            }else if(Act==HabitatAct.Unbury){
                
                if(Time>2.05){HasBurial=false;HabitatLeg(HabitatAct.Chew,Keep(Pos+new V(40,20),world));}
            }else if(Act==HabitatAct.Chew){
                if(Time>3.2)Stop();
            }else if(Act==HabitatAct.CatNap||Act==HabitatAct.NestRest||Act==HabitatAct.Doze){
                if(Time>NapDuration){
                    if(Act==HabitatAct.CatNap&&BedMask!=null){
                        int side=Math.Cos(Body)>=0?-1:1;
                        HabitatLeg(HabitatAct.LeaveBed,Keep(Pos+new V(side*65,18),world));
                    }else Stop();
                }
            }
        }
    }
}
