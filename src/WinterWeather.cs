using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskTrio {
    // Per-pixel desktop alpha and input transparency belong to this window alone.
    // The pets and draggable objects stay on their existing interactive surface.
    sealed class WinterWeather:Form {
        readonly AlphaCanvas layer=new AlphaCanvas();
        Graphics canvas {get{return layer.Graphics;}}
        Bitmap ground;
        int level=-1;
        readonly SolidBrush snow=new SolidBrush(Color.White);
        readonly Pen rain=new Pen(Color.FromArgb(99,167,197,215));
        readonly Random random=new Random(4721);
        readonly double[,] seeds=new double[180,4];
        public WinterWeather(){
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;Text="冬季雨雪";
            for(int i=0;i<seeds.GetLength(0);i++)for(int j=0;j<4;j++)seeds[i,j]=random.NextDouble();
        }
        protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x80000|0x20|0x08000000|0x80;return c;}}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=(IntPtr)(-1);return;}base.WndProc(ref m);}
        internal static int GroundAlpha(double x,double y,int accumulation){
            double depth=Pet.Clamp((y-.19+.085*Math.Sin(x*6.8+1.2)+.037*Math.Sin(x*13.6))/.81,0,1);
            return (int)((2+114*accumulation/24.0)*Pet.Ease(depth));
        }
        void BuildGround(Size size,int accumulation){
            if(ground!=null)ground.Dispose();
            ground=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            using(var tile=new Bitmap(140,112)){
                for(int y=0;y<tile.Height;y++)for(int x=0;x<tile.Width;x++){
                    double fy=y/(double)(tile.Height-1);int alpha=GroundAlpha(x/(double)(tile.Width-1),fy,accumulation);
                    tile.SetPixel(x,y,Color.FromArgb(alpha,(int)(210+34*fy),(int)(227+22*fy),253));
                }
                using(var g=Graphics.FromImage(ground))using(var sampling=new ImageAttributes()){
                    sampling.SetWrapMode(WrapMode.TileFlipXY);g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.Bilinear;
                    g.DrawImage(tile,new Rectangle(Point.Empty,size),0,0,tile.Width,tile.Height,GraphicsUnit.Pixel,sampling);
                }
            }
            level=accumulation;
        }
        internal Bitmap Render(Size size,double seconds,List<Pet> pets,int mask,int scale){
            if(layer.Surface==null||layer.Surface.Size!=size){layer.Ensure(size);level=-1;}
            int accumulation=Math.Min(24,3+(int)(seconds*1.1));
            if(level!=accumulation)BuildGround(size,accumulation);
            canvas.CompositingMode=CompositingMode.SourceCopy;canvas.DrawImageUnscaled(ground,0,0);
            canvas.CompositingMode=CompositingMode.SourceOver;
            int count=Math.Min(seeds.GetLength(0),(int)Math.Min(180,24+(long)size.Width*size.Height/15500));
            double mix=.24+.22*Math.Cos(seconds/25);
            for(int i=0;i<count;i++){
                bool wet=seeds[i,3]<mix;
                double fall=wet?190+110*seeds[i,2]:29+32*seeds[i,2];
                double y=(seeds[i,0]*size.Height+seconds*fall)%(size.Height+10)-5;
                double x=(seeds[i,1]*size.Width+seconds*(wet?42:12)+size.Width+9*Math.Sin(seconds*.8+i))%size.Width;
                if(wet)canvas.DrawLine(rain,(float)x,(float)y,(float)x+1.5f,(float)y+6);
                else{
                    float r=(float)(1.5+seeds[i,2]*2.1);snow.Color=Color.FromArgb(100+(int)(seeds[i,2]*100),248,252,255);
                    canvas.FillEllipse(snow,(float)x,(float)y,r,r);
                }
            }
            canvas.ScaleTransform(scale,scale);
            foreach(Pet pet in pets)if((mask&(1<<(int)pet.Kind))!=0)
                foreach(Mark mark in pet.Marks)if(mark.Snow)DrawTrack(pet.Kind,mark);
            canvas.ResetTransform();canvas.Flush();
            return layer.Surface;
        }
        internal void Present(Rectangle bounds,double seconds,List<Pet> pets,int mask,int scale){
            Size size=bounds.Size;if(size.Width<1||size.Height<1)return;
            Render(size,seconds,pets,mask,scale);
            layer.Present(Handle,bounds);
        }
        void DrawTrack(PetKind kind,Mark mark){
            float opacity=(float)Pet.Clamp(mark.Life/4,0,1),r=kind==PetKind.Rat?1.15f:1.7f;
            var state=canvas.Save();canvas.TranslateTransform((float)mark.Pos.X,(float)mark.Pos.Y);
            canvas.RotateTransform((float)(Math.Atan2(Math.Sin(mark.Yaw)*Pet.K,Math.Cos(mark.Yaw))*180/Math.PI));
            snow.Color=Color.FromArgb((int)(155*opacity),244,251,255);
            canvas.FillEllipse(snow,-r,-r*.6f,2*r,1.9f*r);
            snow.Color=Color.FromArgb((int)(160*opacity),109,143,164);
            if(kind==PetKind.Crow){
                using(var toe=new Pen(snow.Color,.85f)){
                    canvas.DrawLine(toe,-1.5f,0,2.8f,0);canvas.DrawLine(toe,0,0,2,1.6f);canvas.DrawLine(toe,0,0,2,-1.6f);
                }
            }else{
                canvas.FillEllipse(snow,-r,-r*.9f,1.7f*r,1.6f*r);
                for(int i=-1;i<=1;i++)canvas.FillEllipse(snow,r*(.6f+.32f*(1-Math.Abs(i))),i*r-.45f,r*.73f,r*.72f);
            }
            canvas.Restore(state);
        }
        protected override void Dispose(bool disposing){if(disposing){layer.Dispose();if(ground!=null)ground.Dispose();snow.Dispose();rain.Dispose();}base.Dispose(disposing);}
    }
}
