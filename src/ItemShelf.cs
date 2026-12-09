using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskTrio {
    sealed class ItemArt:IDisposable {
        readonly Bitmap[] icons=new Bitmap[8];
        public ItemArt(){
            icons[0]=Sprite("805430 E2A653 FFDA87","............./....aa......./...abca...aa./...abba..abca/....aa....aa./..aa...aa..../.abca.aba..../..aa...a.....");
            icons[1]=Sprite("AD752E F4B84D FFDF74 D39537","........aa.../......acca.../....accccca../..acccccccca./.acccdcccccca/.abbbbbbbbbba/.abddbbbbdbba/.abbabbbbbbaa/.aaaaaaaaaa..");
            icons[2]=Sprite("41545D 85B8BD C5DECD 26383E",".......aaa...../...aaaabbbba..a/..abcccccbbbaa/.abbcdbbbbbbbba/..abbbbbbbbaaba/...aaabbbba..aa/......aaaa.....");
            icons[3]=Sprite("534337 97806A E7CA8C",".....aa....../....abca..aa./...abcca.abca/...abcca.abca/....aba..aba./..aa.a....a../.abca......../..aa.........");
            icons[4]=Sprite("774956 C86D80 F3A3AD","....aaaa...../..aabbcbaa.../.abccbbccba../.acbbccbbca../.abcbbcbbca../.abccbbcbaa../..abcccbaa.../...aaaaa..a../.......aaa.a.");
            icons[5]=Sprite("425967 67B4A6 F8C969 EAE3D4","....aaaa..../..aacccdaa../.abcccddcca./.abbddcccca./.abdddbbbba./.adddbbbbba./..adbbbbaa../....aaaa....");
            icons[6]=Sprite("625044 A57450 E1B777 F6DE9C","...a.a.a..../..abcccbaa../.abccddccba./.abccccccba./.abbcccbbaa./..abbbbbaa../...a.aa.a...");
            icons[7]=Sprite("61576D A293BB DED5E8",".........aaa/.......aacca/......abcca./....aabcca../...abbbcca../...abbcca.../..abcca...../..abca....../..aa......../.a..........");
        }
        static Bitmap Sprite(string colors,string pixels){
            string[] rows=pixels.Split('/'),hex=colors.Split(' ');Color[] palette=Array.ConvertAll(hex,c=>ColorTranslator.FromHtml("#"+c));
            int w=0;foreach(string row in rows)w=Math.Max(w,row.Length);
            Bitmap b=new Bitmap(w,rows.Length);
            for(int y=0;y<rows.Length;y++)for(int x=0;x<rows[y].Length;x++)if(rows[y][x]!='.')b.SetPixel(x,y,palette[rows[y][x]-'a']);
            return b;
        }
        public void Draw(Graphics g,ItemKind kind,float x,float y,float scale,float rotation){
            var state=g.Save();g.TranslateTransform(x,y);if(rotation!=0)g.RotateTransform(rotation);
            Bitmap b=icons[(int)kind];g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(b,new RectangleF(-b.Width*scale/2,-b.Height*scale/2,b.Width*scale,b.Height*scale));g.Restore(state);
        }
        public void DrawRope(Graphics g,V left,V right,double slack){
            V mid=(left+right)*.5+new V(0,slack);
            using(var cord=new Pen(Color.FromArgb(155,64,70),3))
            using(var twist=new Pen(Color.FromArgb(248,177,117),1.6f)){
                g.DrawLine(cord,left.Point,mid.Point);g.DrawLine(cord,mid.Point,right.Point);
                // The pale twists make it possible to follow the pull on a dark desktop.
                foreach(V end in new[]{left,right}){
                    V half=end-mid;
                    int n=Math.Max(1,(int)(half.Length/6));
                    for(int i=0;i<n;i++){
                        V at=mid+half*((i+.4)/n);g.DrawLine(twist,at.Point,(at+new V(1.4,-1.8)).Point);
                    }
                }
                g.DrawLine(cord,mid.Point,(mid+new V(2,6)).Point);
                g.FillRectangle(Brushes.IndianRed,(float)mid.X-2,(float)mid.Y-2,5,4);
            }
        }
        public void Dispose(){foreach(var b in icons)b.Dispose();}
    }

    // Capture the mouse on the shelf itself so dropping over a transparent desktop pixel works.
    sealed class ItemShelf:Form {
        readonly ItemArt art;
        public Action<ItemKind,Point> Dragging,Released;
        public Action Cancelled,Hidden;
        ItemKind? pressed;
        public ItemShelf(ItemArt icons){
            art=icons;Text="食物与玩具";FormBorderStyle=FormBorderStyle.SizableToolWindow;TopMost=true;
            StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(264,168);BackColor=Color.FromArgb(249,247,241);Font=new Font("Microsoft YaHei UI",9);
            MinimumSize=SizeFromClientSize(new Size(212,145));ResizeRedraw=true;
            Translate();
        }
        public void Translate(){Text=Lang.T("食物与玩具");AccessibleName=Lang.T("食物与玩具，按住物品拖到桌面");Invalidate();}
        internal Rectangle Cell(int i){
            int row=ClientSize.Height/2,col=(ClientSize.Width-16)/4;
            return new Rectangle(8+(i%4)*col,22+(i/4)*row,col-3,row-26);
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);Graphics g=e.Graphics;
            TextRenderer.DrawText(g,Lang.T("食物"),Font,new Point(9,2),Color.DimGray);
            TextRenderer.DrawText(g,Lang.T("按住物品拖到桌面"),Font,new Rectangle(48,2,ClientSize.Width-57,20),Color.DimGray,TextFormatFlags.Right);
            TextRenderer.DrawText(g,Lang.T("玩具"),Font,new Point(9,ClientSize.Height/2+2),Color.DimGray);
            for(int i=0;i<8;i++){var r=Cell(i);
                using(var b=new SolidBrush(pressed==(ItemKind)i?Color.FromArgb(226,235,222):Color.FromArgb(239,236,227)))g.FillRectangle(b,r);
                int iconHeight=r.Height-21;
                float scale=Math.Max(1,Math.Min(6,Math.Min(r.Width/17f,iconHeight/13f)));
                art.Draw(g,(ItemKind)i,r.X+r.Width/2,r.Y+iconHeight/2,scale,0);
                TextRenderer.DrawText(g,Lang.T(DeskItem.Names[i]),Font,new Rectangle(r.X,r.Bottom-21,r.Width,20),Color.FromArgb(56,52,47),TextFormatFlags.HorizontalCenter);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
            for(int i=0;i<8;i++)if(Cell(i).Contains(e.Location)){pressed=(ItemKind)i;Capture=true;Cursor=Cursors.Hand;Invalidate();break;}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);if(pressed.HasValue&&Dragging!=null)Dragging(pressed.Value,PointToScreen(e.Location));
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);if(!pressed.HasValue||e.Button!=MouseButtons.Left)return;
            ItemKind kind=pressed.Value;Point pt=PointToScreen(e.Location);pressed=null;Capture=false;Cursor=Cursors.Default;Invalidate();
            if(Released!=null)Released(kind,pt);
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            base.OnMouseCaptureChanged(e);if(!Capture&&pressed.HasValue){pressed=null;Cursor=Cursors.Default;Invalidate();if(Cancelled!=null)Cancelled();}
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();if(Hidden!=null)Hidden();}
            base.OnFormClosing(e);
        }
    }
}
