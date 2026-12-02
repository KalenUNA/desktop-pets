using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskTrio {
    enum ItemKind { Crumbs, Cheese, Fish, Seeds, Yarn, Ball, Cap, Feather }
    enum PairGame { Tag, Tussle, Circle, Pass }

    sealed class DeskItem {
        public readonly ItemKind Kind;
        public V Pos,Velocity;
        public Pet Visitor;
        public double Age,Wait,Touch,Spin;
        public int Uses;
        public bool Food {get{return Kind<=ItemKind.Seeds;}}
        public DeskItem(ItemKind kind,V pos){Kind=kind;Pos=pos;Wait=.22;}
        public static readonly string[] Names={"面包屑","奶酪","小鱼","葵花籽","毛线球","皮球","瓶盖","羽毛"};
        // Rows follow the shelf, columns are rat, cat and crow.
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
        double hold;
        public ItemKind SharedToy {get{return A.Kind==PetKind.Crow||B.Kind==PetKind.Crow?ItemKind.Cap:ItemKind.Yarn;}}
        public V ToyPos {get;private set;}
        public double Age {get;private set;}
        public PairPlay(Pet a,Pet b,PairGame game,Size area,Pet follower=null){
            A=a;B=b;Game=game;Follower=follower;
            center=new V(Pet.Clamp((a.Pos.X+b.Pos.X)*.5,Math.Min(105,area.Width*.5),Math.Max(area.Width*.5,area.Width-105)),
                Pet.Clamp((a.Pos.Y+b.Pos.Y)*.5,Math.Min(83,area.Height*.5),Math.Max(area.Height*.5,area.Height-83)));
            axis=(b.Pos-a.Pos).Length<4?new V(1,0):(b.Pos-a.Pos).Unit;
            side=new V(-axis.Y,axis.X);ToyPos=center;Move(area);
        }
        void Move(Size area){
            V x,y;
            if(Stage==0){x=center-axis*27;y=center+axis*27;}
            else if(Stage==4){x=center-axis*49+side*18;y=center+axis*52-side*15;}
            else if(Game==PairGame.Tag){
                // One bolts, the other follows; on the second leg the leader changes.
                if(Stage==1){x=center+axis*30+side*24;y=center+axis*82+side*22;}
                else if(Stage==2){x=center-axis*74-side*17;y=center-axis*22-side*14;}
                else{x=center-axis*22+side*20;y=center+axis*25+side*15;}
            }else if(Game==PairGame.Tussle){
                // Alternate a short lunge and sidestep, then meet for a playful bump.
                if(Stage==1){x=center+axis*9;y=center+axis*37+side*13;}
                else if(Stage==2){x=center-axis*37-side*12;y=center-axis*8;}
                else{x=center-axis*16;y=center+axis*16;}
            }else if(Game==PairGame.Pass){
                x=center-axis*34+side*(Stage%2==0?-8:8);
                y=center+axis*34-side*(Stage%2==0?-8:8);
            }else{
                double angle=Stage*Math.PI*.5;
                V offset=axis*(32*Math.Cos(angle))+side*(30*Math.Sin(angle));
                x=center-offset;y=center+offset;
            }
            A.Approach(Job.Pair,x,y,area);B.Approach(Job.Pair,y,x,area);hold=0;
            if(Follower!=null){
                V next=center+side*43;
                if(Stage==1)next=center-axis*18+side*37;
                if(Stage==2)next=center-axis*85-side*42;
                if(Stage==3)next=center+axis*57+side*37;
                Follower.Approach(Job.Pair,next,Stage%2==0?x:y,area);
            }
        }
        public bool Advance(double dt,Size area){
            Age+=dt;
            A.Focus=B.Pos;B.Focus=A.Pos;
            if(Follower!=null)Follower.Focus=Stage%2==0?A.Pos:B.Pos;
            if(Game==PairGame.Pass){A.Focus=B.Focus=ToyPos;}
            if(A.Phase!=Phase.AtTarget||B.Phase!=Phase.AtTarget||(Follower!=null&&Follower.Phase!=Phase.AtTarget))return Age<24;
            hold+=dt;
            bool contact=Game==PairGame.Tussle&&Stage>0&&Stage<4;
            if(contact){
                A.PlayHop=(Stage==2?1:4)*Math.Sin(Math.Min(1,hold/.43)*Math.PI);
                B.PlayHop=(Stage==1?1:4)*Math.Sin(Math.Min(1,hold/.43)*Math.PI);
                A.Lean=B.Lean=1;
            }
            bool pass=Game==PairGame.Pass&&Stage>0&&Stage<4;
            if(pass){
                V left=center-axis*15,right=center+axis*15;
                V from=Stage==1?center:Stage==2?right:left,to=Stage==2?left:right;
                ToyPos=from+(to-from)*Pet.Ease((hold-.14)/.55);
                Pet striker=Stage==2?B:A;striker.Lean=1;
                striker.PlayHop=2*Math.Sin(Math.Min(1,hold/.32)*Math.PI);
            }
            if(hold<(Stage==0?.65:pass?.88:contact?.48:.28))return true;
            if(Stage==4)return false;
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
        double time,checkVisitors;
        public Playground(int seed){random=new Random(seed);}
        public DeskItem Add(ItemKind kind,V pos,Size area){
            if(Items.Count>=20)Remove(Items[0]);
            var item=new DeskItem(kind,Pet.Keep(pos,area));Items.Add(item);return item;
        }
        public void Release(DeskItem item){
            if(item.Visitor!=null&&item.Visitor.Job==Job.Prop)item.Visitor.Stop();
            item.Visitor=null;item.Touch=0;
        }
        public void Remove(DeskItem item){Release(item);Items.Remove(item);}
        public void ClearItems(){while(Items.Count>0)Remove(Items[Items.Count-1]);}
        public void EndPair(){if(Pair!=null){Pair.End();Pair=null;}}
        public void Cancel(Pet pet){
            if(Pair!=null&&Pair.Includes(pet))EndPair();
            foreach(DeskItem item in Items)if(item.Visitor==pet){Release(item);item.Wait=2.5;}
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
            Pet follower=null;
            if(game==PairGame.Tag){
                follower=pets.Find(p=>p!=first&&p!=second&&visible(p)&&p.Job==Job.Wander&&
                    (p.Pos-(first.Pos+second.Pos)*.5).Length<=195&&(manual||
                    (rematch[Key(first,p)]<=time&&rematch[Key(second,p)]<=time)));
                if(follower!=null){double until=time+(activity==2?35:70);
                    rematch[Key(first,follower)]=until;rematch[Key(second,follower)]=until;}
            }
            Pair=new PairPlay(first,second,game,area,follower);
            rounds[k]++;rematch[k]=time+(activity==2?35:70);return true;
        }
        void Visit(DeskItem item,List<Pet> pets,Predicate<Pet> visible,Size area){
            Pet best=null;double score=double.MinValue;
            foreach(Pet p in pets){
                if(!visible(p)||p.Job!=Job.Wander||item.Interest(p)==0)continue;
                double value=item.Interest(p)*120-(p.Pos-item.Pos).Length;
                if(value>score){score=value;best=p;}
            }
            if(best==null)return;
            V dir=(item.Pos-best.Pos).Unit;
            if(dir.Length<.5)dir=new V(1,0);
            V at=item.Pos-dir*(best.Kind==PetKind.Cat?19:26)+new V(0,8);
            item.Visitor=best;best.Approach(Job.Prop,at,item.Pos,area);
        }
        public void Tick(double dt,List<Pet> pets,Predicate<Pet> visible,Size area,DeskItem dragging){
            time+=dt;
            if(Pair!=null&&(!visible(Pair.A)||!visible(Pair.B)||Pair.A.Job!=Job.Pair||Pair.B.Job!=Job.Pair||
                (Pair.Follower!=null&&(!visible(Pair.Follower)||Pair.Follower.Job!=Job.Pair))||!Pair.Advance(dt,area)))EndPair();
            checkVisitors-=dt;bool search=checkVisitors<=0;if(search)checkVisitors=.24;
            for(int i=Items.Count-1;i>=0;i--){
                DeskItem item=Items[i];
                if(item==dragging)continue;
                item.Age+=dt;item.Wait-=dt;item.Roll(dt,area);
                if(item.Visitor==null){
                    if(item.Age>(item.Food?80:150)){Remove(item);continue;}
                    if(search&&item.Wait<=0&&item.Velocity.Length<2)Visit(item,pets,visible,area);
                    continue;
                }
                Pet visitor=item.Visitor;
                if(visitor.Job!=Job.Prop||!visible(visitor)){Release(item);continue;}
                if(visitor.Phase!=Phase.AtTarget)continue;
                item.Touch+=dt;visitor.Focus=item.Pos;
                double beat=visitor.Kind==PetKind.Crow?13:visitor.Kind==PetKind.Rat?10:7;
                visitor.Lean=.5+.5*Math.Sin(item.Touch*beat);
                visitor.PlayHop=item.Food?0:(visitor.Kind==PetKind.Cat?4:visitor.Kind==PetKind.Crow?2:1)*Math.Max(0,Math.Sin(item.Touch*beat));
                if(item.Touch<(item.Food?.58:.48))continue;
                item.Uses++;
                if(item.Food){
                    if(item.Uses>=3){Remove(item);continue;}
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
