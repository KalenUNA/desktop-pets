using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Collections.Generic;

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
            public string Text,MeasuredText,VisibleText,WrappedText;
            public int[] LineStarts;
            public int MaxWidth,MaxHeight,Tail;
            public Size Size;
            public PetKind Speaker;
            public void Dispose(){if(Image!=null)Image.Dispose();Image=null;}
        }

        public PixelChat(){
            measuring=Graphics.FromImage(measuringSurface);
            measuring.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
            layout.FormatFlags&=~StringFormatFlags.NoClip;
            layout.FormatFlags|=StringFormatFlags.LineLimit|StringFormatFlags.NoWrap;
        }

        float LineWidth(string text){
            return measuring.MeasureString(text,font,new SizeF(16000,16000),layout).Width;
        }

        int[] Wrap(string text,int width){
            int[] glyphs=StringInfo.ParseCombiningCharacters(text);
            var starts=new List<int>{0};
            int row=0,whitespace=-1;
            for(int i=0;i<glyphs.Length;i++){
                int end=i+1<glyphs.Length?glyphs[i+1]:text.Length;
                int at=glyphs[i];
                if(char.IsWhiteSpace(text[at]))whitespace=i;
                if(i==row||LineWidth(text.Substring(glyphs[row],end-glyphs[row]).TrimEnd())<=width)continue;
                int next=whitespace>row?whitespace+1:i;
                if(next>=glyphs.Length)break;
                // Keep closing punctuation with at least the preceding glyph.
                while(next>row+1&&"，。！？、；：）》】〉」』…".IndexOf(text[glyphs[next]])>=0)next--;
                starts.Add(glyphs[next]);
                row=next;whitespace=-1;i=next-1;
            }
            return starts.ToArray();
        }

        public Size SizeFor(string shown,int maxWidth,int maxHeight,bool old=false,string full=null){
            var tile=old?previous:active;
            full=full??shown;
            bool rewrap=tile.WrappedText!=full||tile.MaxWidth!=maxWidth||tile.LineStarts==null;
            if(!rewrap&&tile.MeasuredText==shown&&tile.MaxHeight==maxHeight)return tile.Size;
            int usable=Math.Max(10,maxWidth/Scale-2*PadX-2);
            if(rewrap){
                tile.LineStarts=Wrap(full,usable);
                tile.WrappedText=full;
            }
            int lineHeight=(int)Math.Ceiling(font.GetHeight(measuring));
            int maxRows=Math.Max(1,(maxHeight/Scale-2*PadY-1)/lineHeight);
            var lines=new List<string>();
            for(int i=0;i<tile.LineStarts.Length;i++){
                int start=tile.LineStarts[i];
                if(start>=shown.Length)break;
                int end=i+1<tile.LineStarts.Length?tile.LineStarts[i+1]:shown.Length;
                lines.Add(shown.Substring(start,Math.Min(end,shown.Length)-start).TrimEnd());
            }
            int totalRows=lines.Count;
            if(totalRows>maxRows)lines.RemoveRange(0,totalRows-maxRows);
            string visible=string.Join("\n",lines);
            int inner=totalRows>1?usable:Math.Min(usable,Math.Max(10,(int)Math.Ceiling(LineWidth(visible))));
            tile.MeasuredText=shown;tile.VisibleText=visible;tile.MaxWidth=maxWidth;tile.MaxHeight=maxHeight;
            tile.Size=new Size((inner+2+2*PadX)*Scale,(Math.Max(1,lines.Count)*lineHeight+2*PadY+1)*Scale);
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