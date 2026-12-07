using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace DeskTrio {
    sealed class PixelChat:IDisposable {
        public const int Scale=2;
        const int PadX=5,PadY=4;
        readonly Font font=new Font("Microsoft YaHei UI",12f,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Bitmap measuringSurface=new Bitmap(1,1);
        readonly Graphics measuring;
        readonly StringFormat layout=new StringFormat(StringFormat.GenericTypographic);
        readonly Tile active=new Tile(),previous=new Tile();
        static readonly Color[] fills={Color.FromArgb(239,247,239),Color.FromArgb(246,240,249),
            Color.FromArgb(252,247,228),Color.FromArgb(250,240,226)};
        static readonly Color[] edges={Color.FromArgb(108,136,116),Color.FromArgb(142,124,160),
            Color.FromArgb(155,137,89),Color.FromArgb(161,126,100)};
        static readonly int[] tails={1,2,2,3};
        sealed class Tile:IDisposable {
            public Bitmap Image;
            public string Text,MeasuredText,VisibleText;
            public int MaxWidth,MaxHeight,Tail;
            public Size Size;
            public PetKind Speaker;
            public void Dispose(){if(Image!=null)Image.Dispose();Image=null;}
        }

        public PixelChat(){
            measuring=Graphics.FromImage(measuringSurface);
            measuring.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
            layout.FormatFlags&=~StringFormatFlags.NoClip;
            layout.FormatFlags|=StringFormatFlags.LineLimit;
        }

        int TextHeight(string text,int innerWidth){
            SizeF ink=measuring.MeasureString(text,font,new SizeF(innerWidth,16000),layout);
            return Math.Max((int)Math.Ceiling(font.GetHeight(measuring)),(int)Math.Ceiling(ink.Height));
        }

        public Size SizeFor(string shown,int maxWidth,int maxHeight,bool old=false){
            var tile=old?previous:active;
            if(tile.MeasuredText==shown&&tile.MaxWidth==maxWidth&&tile.MaxHeight==maxHeight)return tile.Size;
            string visible=shown.TrimEnd();
            int usable=Math.Max(8,maxWidth/Scale-2*PadX);
            SizeF raw=measuring.MeasureString(visible,font,new SizeF(16000,16000),layout);
            int inner=Math.Max(10,Math.Min(usable,(int)Math.Ceiling(raw.Width)+2));
            int lineHeight=(int)Math.Ceiling(font.GetHeight(measuring));
            int capacity=Math.Max(lineHeight,maxHeight/Scale-2*PadY-1);
            int height=TextHeight(visible,inner);
            if(height>capacity){
                int[] letters=StringInfo.ParseCombiningCharacters(visible);
                int low=0,high=letters.Length;
                while(low<high){
                    int mid=(low+high)/2;
                    if(TextHeight(visible.Substring(letters[mid]),inner)>capacity)low=mid+1;
                    else high=mid;
                }
                visible=low<letters.Length?visible.Substring(letters[low]):"";
                height=TextHeight(visible,inner);
            }
            tile.MeasuredText=shown;tile.VisibleText=visible;tile.MaxWidth=maxWidth;tile.MaxHeight=maxHeight;
            tile.Size=new Size((inner+2*PadX)*Scale,(height+2*PadY+1)*Scale);
            return tile.Size;
        }

        public void Draw(Graphics g,Rectangle box,PetKind speaker,bool old,int tailOffset){
            var tile=old?previous:active;
            string shown=tile.VisibleText;
            int skin=(int)speaker,tailSize=tails[skin];
            int width=box.Width/Scale,height=box.Height/Scale;
            int tail=tailOffset==int.MinValue?-1:Math.Max(4,Math.Min(width-5,tailOffset/Scale));
            int imageHeight=height+(tail<0?0:3);
            bool resize=tile.Image==null||tile.Image.Width!=width||tile.Image.Height!=imageHeight;
            if(resize||tile.Text!=shown||tile.Tail!=tail||tile.Speaker!=speaker){
                if(resize){tile.Dispose();tile.Image=new Bitmap(width,imageHeight);}
                tile.Text=shown;tile.Tail=tail;tile.Speaker=speaker;
                using(var layer=Graphics.FromImage(tile.Image))
                using(var edge=new SolidBrush(edges[skin]))
                using(var text=new SolidBrush(Color.FromArgb(53,50,56)))
                using(var fill=new SolidBrush(fills[skin])){
                    if(!resize)layer.Clear(Color.Transparent);
                    layer.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
                    layer.FillRectangle(edge,1,0,width-2,height);
                    layer.FillRectangle(edge,0,1,width,height-2);
                    layer.FillRectangle(fill,1,1,width-2,height-2);
                    if(tail>=0){
                        layer.FillRectangle(edge,tail-tailSize,height-1,2*tailSize+1,2);
                        layer.FillRectangle(edge,tail-1,height+1,3,1);
                        layer.FillRectangle(edge,tail,height+2,1,1);
                        layer.FillRectangle(fill,tail-Math.Max(0,tailSize-1),height-1,Math.Max(1,2*tailSize-1),1);
                        layer.FillRectangle(fill,tail,height,1,1);
                    }
                    layer.DrawString(shown,font,text,new RectangleF(PadX,PadY,width-2*PadX,height-2*PadY),layout);
                }
            }
            var state=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(tile.Image,new Rectangle(box.Location,new Size(width*Scale,imageHeight*Scale)));
            g.Restore(state);
        }

        public void Dispose(){
            active.Dispose();previous.Dispose();layout.Dispose();measuring.Dispose();measuringSurface.Dispose();font.Dispose();
        }
    }
}