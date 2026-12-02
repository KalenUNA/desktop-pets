using System;
using System.Drawing;
namespace DeskTrio {
    // Input is displacement since the last cursor position written by the pet, in screen pixels.
    sealed class TugResponse {
        public const double HoldSeconds=3.8;
        // Only high-speed travel builds toward a flick. Slow manual movement is a tug.
        const double FlickSpeed=860,FlickDistance=132;
        Point written;double last,burst,opposition;V stretch;
        public bool Held{get;private set;}
        public double Resistance{get;private set;}
        public void Reset(){Held=false;burst=opposition=Resistance=0;stretch=new V();}
        public void Begin(Point cursor,double now){Reset();written=cursor;last=now;Held=true;}
        public void DidWrite(Point cursor){written=cursor;}
        public bool Pull(Point cursor,Point mouth,V retreat,double now,double dpi,out Point next){
            double dt=Pet.Clamp(now-last,.001,.25);last=now;
            V move=new V(cursor.X-written.X,cursor.Y-written.Y)*(1/dpi);
            double speed=move.Length/dt;
            burst=burst*Math.Exp(-dt/.115)+Math.Max(0,move.Length-480*dt);
            next=cursor;
            if(burst>=FlickDistance&&speed>=FlickSpeed)return false;
            V away=retreat.Unit;
            double against=Math.Max(0,-(move.X*away.X+move.Y*away.Y));
            double across=Math.Abs(move.X*away.Y-move.Y*away.X);
            double counter=(against+.55*across)/dt;
            opposition+=(counter-opposition)*(1-Math.Exp(-dt/.065));
            Resistance=Pet.Clamp(opposition/320,0,1);
            stretch=(stretch+move*.50)*Math.Exp(-dt/.065);
            if(stretch.Length>10)stretch=stretch.Unit*10;
            next=new Point(mouth.X+(int)Math.Round(stretch.X*dpi),mouth.Y+(int)Math.Round(stretch.Y*dpi));
            return true;
        }
    }
}

