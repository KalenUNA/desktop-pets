using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DeskTrio {
    sealed class PixelChat:IDisposable {
        public const int Scale=2;
        const int Pad=5;
        const TextFormatFlags TextFlags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
        readonly Font font=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Tile active=new Tile(),previous=new Tile();
        sealed class Tile:IDisposable {
            public Bitmap Image;
            public string Text;
            public int Tail;
            public void Dispose(){if(Image!=null)Image.Dispose();Image=null;}
        }

        public Size SizeFor(string message,int maxWidth){
            Size raw=TextRenderer.MeasureText(message,font,new Size(10000,10000),TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            int width=Math.Min(Math.Max(1,maxWidth/Scale-2*Pad),raw.Width+2);
            Size wrapped=TextRenderer.MeasureText(message,font,new Size(width,10000),TextFlags);
            return new Size((width+2*Pad)*Scale,(wrapped.Height+2*Pad)*Scale);
        }

        public void Draw(Graphics g,Rectangle box,string shown,bool old,int tailOffset){
            var tile=old?previous:active;
            int width=box.Width/Scale,height=box.Height/Scale;
            int tail=tailOffset==int.MinValue?-1:Math.Max(4,Math.Min(width-5,tailOffset/Scale));
            int imageHeight=height+(tail<0?0:3);
            if(tile.Image==null||tile.Image.Width!=width||tile.Image.Height!=imageHeight||tile.Text!=shown||tile.Tail!=tail){
                tile.Dispose();
                tile.Image=new Bitmap(width,imageHeight);
                tile.Text=shown;tile.Tail=tail;
                using(var layer=Graphics.FromImage(tile.Image))
                using(var ink=new SolidBrush(Color.FromArgb(50,44,37)))
                using(var fill=new SolidBrush(old?Color.FromArgb(239,230,208):Color.FromArgb(255,248,223))){
                    layer.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
                    layer.FillRectangle(ink,2,0,width-4,height);
                    layer.FillRectangle(ink,0,2,width,height-4);
                    layer.FillRectangle(ink,1,1,width-2,height-2);
                    layer.FillRectangle(fill,2,1,width-4,height-2);
                    layer.FillRectangle(fill,1,2,width-2,height-4);
                    if(tail>=0){
                        layer.FillRectangle(ink,tail-3,height-1,7,2);
                        layer.FillRectangle(ink,tail-2,height+1,5,1);
                        layer.FillRectangle(ink,tail-1,height+2,3,1);
                        layer.FillRectangle(fill,tail-2,height-1,5,1);
                        layer.FillRectangle(fill,tail-1,height,3,1);
                        layer.FillRectangle(fill,tail,height+1,1,1);
                    }
                    TextRenderer.DrawText(layer,shown,font,new Rectangle(Pad,Pad,width-2*Pad,height-2*Pad),Color.FromArgb(50,44,37),TextFlags);
                }
            }
            var oldState=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(tile.Image,new Rectangle(box.Location,new Size(width*Scale,imageHeight*Scale)));
            g.Restore(oldState);
        }

        public void Dispose(){active.Dispose();previous.Dispose();font.Dispose();}
    }
}
