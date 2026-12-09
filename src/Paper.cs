using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeskTrio {
    sealed class Paper:Form {
        static readonly Color[] colors={Color.FromArgb(255,240,184),Color.FromArgb(252,219,219),Color.FromArgb(204,234,223),
            Color.FromArgb(220,226,249),Color.FromArgb(251,225,199),Color.FromArgb(234,222,244)};
        static readonly Random random=new Random();
        static int lastColor=-1;
        readonly Bitmap fallback;
        readonly AlphaCanvas layer;
        Font pixelFont;
        Ink note;Panel scroll;
        readonly int minimumNoteWidth;
        Size lineSize;
        readonly TipText tip;
        GalleryImage custom;
        bool moving,wantsWindow,animating;
        int framePending;
        Point grab;
        bool travelling;
        public Rectangle TravelArea;
        Rectangle? appliedClip;
        public bool OnTrip{get{return travelling;}set{travelling=value;ClipTrip();}}
        void ClipTrip(){
            Rectangle? clip=null;
            if(travelling&&!TravelArea.IsEmpty&&!TravelArea.Contains(Bounds)){
                var cut=Rectangle.Intersect(TravelArea,Bounds);cut.Offset(-Left,-Top);clip=cut;
            }
            if(clip==appliedClip)return;appliedClip=clip;
            var old=Region;Region=clip.HasValue?new Region(clip.Value):null;if(old!=null)old.Dispose();
        }
        protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);ClipTrip();}
        public bool MovedByPet;
        public event Action<Paper> ReturnRequested;
        public bool HasPicture{get{return layer!=null;}}
        public Image Photo{get{return custom!=null?custom.Image:fallback;}}
        public bool Ready{get;private set;}
        public bool Animated{get{return HasPicture&&Photo!=null&&ImageAnimator.CanAnimate(Photo);}}
        public void Translate(){
            Text=Lang.T(HasPicture?"桌宠小画":"桌宠便签");
            if(note==null||tip==null)return;
            tip.OtherLanguage=false;string text=SingleLine(tip.Display);
            var old=pixelFont;pixelFont=NoteFont(text);note.Font=pixelFont;old.Dispose();
            note.Text=note.AccessibleName=text;FitNote();note.Invalidate();
        }
        static string SingleLine(string message){
            return (message??"").Replace("\r\n"," ").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Replace('\u2028',' ').Replace('\u2029',' ');
        }
        static Font NoteFont(string text){
            bool han=false;foreach(char c in text)if(c>=0x2e80){han=true;break;}
            return new Font(han?"Microsoft YaHei UI":"Cascadia Mono",14.5f,FontStyle.Regular,GraphicsUnit.Point);
        }
        const TextFormatFlags LineFlags=TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
        void FitNote(){
            lineSize=TextRenderer.MeasureText(note.Text,pixelFont,Size.Empty,LineFlags);
            Rectangle area=TravelArea.IsEmpty?Screen.FromControl(this).WorkingArea:TravelArea;
            int width=Math.Min(area.Width,Math.Max(minimumNoteWidth,lineSize.Width+Padding.Horizontal+4));
            bool overflow=lineSize.Width+Padding.Horizontal>width;
            int height=Math.Max(58,lineSize.Height+Padding.Vertical+6);
            if(overflow)height+=SystemInformation.HorizontalScrollBarHeight;
            scroll.AutoScrollPosition=Point.Empty;
            ClientSize=new Size(width,height);LayoutNote();
            if(!OnTrip&&Visible)Location=new Point((int)Pet.Clamp(Left,area.Left,area.Right-Width),(int)Pet.Clamp(Top,area.Top,area.Bottom-Height));
        }
        void LayoutNote(){
            int available=Math.Max(1,ClientSize.Width-Padding.Horizontal);
            int height=Math.Max(1,ClientSize.Height-Padding.Vertical);
            if(lineSize.Width>available)height=Math.Max(1,height-SystemInformation.HorizontalScrollBarHeight);
            note.Size=new Size(Math.Max(available,lineSize.Width),height);
        }
        sealed class Ink:Control {
            protected override void OnPaint(PaintEventArgs e){
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,
                    LineFlags|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
        public Paper(TipText text,Bitmap portrait,Rectangle travelArea=default(Rectangle)){
            TravelArea=travelArea;tip=text;string message=text==null?null:SingleLine(text.Display);
            fallback=portrait;if(portrait!=null)layer=new AlphaCanvas();
            StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;FormBorderStyle=FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;KeyPreview=true;Translate();
            if(HasPicture){MinimumSize=new Size(1,1);Fit(Photo);Padding=Padding.Empty;}
            else{
                DoubleBuffered=true;Ready=true;
                lastColor=(lastColor+1+random.Next(colors.Length-(lastColor<0?0:1)))%colors.Length;
                BackColor=colors[lastColor];ForeColor=Color.FromArgb(64,57,56);
                pixelFont=NoteFont(message);minimumNoteWidth=random.Next(142,182);
                Padding=new Padding(14,10,14,10);MinimumSize=new Size(118,pixelFont.Height+Padding.Vertical+SystemInformation.HorizontalScrollBarHeight);
                scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty};
                note=new Ink{Text=message,Font=pixelFont,ForeColor=ForeColor,AccessibleName=message};
                scroll.Controls.Add(note);Controls.Add(scroll);FitNote();
                EnableMove(note);EnableMove(scroll);
            }
            EnableMove(this);
        }
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;if(HasPicture)cp.ExStyle|=0x80000;return cp;}}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);ClipTrip();if(HasPicture)Present();else if(note!=null)LayoutNote();}
        void Fit(Image image){
            double scale=Math.Min(224.0/image.Width,182.0/image.Height);
            ClientSize=new Size(Math.Max(1,(int)Math.Round(image.Width*scale)),Math.Max(1,(int)Math.Round(image.Height*scale)));
        }
        void Present(){
            if(!HasPicture||!Ready||!Visible||!IsHandleCreated||ClientSize.Width<1||ClientSize.Height<1)return;
            var image=Photo;if(animating)ImageAnimator.UpdateFrames(image);
            layer.Ensure(ClientSize);var g=layer.Graphics;g.CompositingMode=CompositingMode.SourceCopy;
            using(var attrs=new ImageAttributes()){
                attrs.SetWrapMode(WrapMode.TileFlipXY);g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(image,new Rectangle(Point.Empty,ClientSize),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attrs);
            }
            g.Flush();layer.Present(Handle,Bounds);
        }
        void NewFrame(object s,EventArgs e){
            if(!IsHandleCreated||IsDisposed||Interlocked.Exchange(ref framePending,1)!=0)return;
            try{BeginInvoke((Action)(()=>{Interlocked.Exchange(ref framePending,0);if(!IsDisposed)Present();}));}
            catch(InvalidOperationException){Interlocked.Exchange(ref framePending,0);}
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);if(!HasPicture||!Ready)return;
            if(Visible){if(Animated&&!animating){ImageAnimator.Animate(Photo,NewFrame);animating=true;}Present();}
            else{StopFrames();layer.Dispose();}
        }
        void StopFrames(){if(animating){ImageAnimator.StopAnimate(Photo,NewFrame);animating=false;}}
        public void SetWindow(bool show){wantsWindow=show;if(show&&Ready){if(!Visible)Show();}else if(Visible)Hide();}
        public async void LoadGallery(Gallery gallery){
            GalleryImage choice=await Task.Run(()=>gallery.Pick());
            if(IsDisposed||Disposing){if(choice!=null)choice.Dispose();return;}
            custom=choice;Fit(Photo);Ready=true;
            if(!OnTrip){Rectangle r=Screen.FromControl(this).WorkingArea;Location=new Point((int)Pet.Clamp(Left,r.Left,r.Right-Width),(int)Pet.Clamp(Top,r.Top,r.Bottom-Height));}
            SetWindow(wantsWindow);
        }
        void EnableMove(Control c){
            c.MouseDown+=(s,e)=>{
                if(e.Button==MouseButtons.Right){c.Capture=true;return;}
                if(OnTrip||e.Button!=MouseButtons.Left)return;
                grab=PointToClient(c.PointToScreen(e.Location));moving=true;c.Capture=true;
            };
            c.MouseMove+=(s,e)=>{if(moving){Point pt=c.PointToScreen(e.Location);Location=new Point(pt.X-grab.X,pt.Y-grab.Y);}};
            c.MouseUp+=(s,e)=>{
                moving=false;c.Capture=false;
                if(e.Button==MouseButtons.Right&&ClientRectangle.Contains(PointToClient(c.PointToScreen(e.Location))))Close();
            };
            c.MouseCaptureChanged+=(s,e)=>{if(!c.Capture)moving=false;};
            c.MouseDoubleClick+=(s,e)=>{if(!OnTrip&&e.Button==MouseButtons.Left&&ReturnRequested!=null){moving=false;c.Capture=false;ReturnRequested(this);}};
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){if(key==Keys.Escape){Close();return true;}return base.ProcessCmdKey(ref msg,key);}
        [StructLayout(LayoutKind.Sequential)]struct BoundsNative{public int L,T,R,B;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x00A5){Close();return;} // Right-button release on the resize grip.
            if(m.Msg==0x24&&HasPicture){
                base.WndProc(ref m);
                // MINMAXINFO.ptMinTrackSize: borderless photos may be narrower than a captioned window.
                Marshal.WriteInt32(m.LParam,24,1);Marshal.WriteInt32(m.LParam,28,1);return;
            }
            if(m.Msg==0x214&&HasPicture&&m.WParam.ToInt32()==8){
                var r=(BoundsNative)Marshal.PtrToStructure(m.LParam,typeof(BoundsNative));r.R=r.L+Math.Max(32,r.R-r.L);
                r.B=r.T+Math.Max(1,(int)Math.Round((r.R-r.L)*(double)Photo.Height/Photo.Width));
                Marshal.StructureToPtr(r,m.LParam,false);m.Result=(IntPtr)1;return;
            }
            base.WndProc(ref m);
            if(m.Msg==0x84&&!OnTrip){int pos=unchecked((int)m.LParam.ToInt64());var at=PointToClient(new Point((short)pos,(short)(pos>>16)));
                if(at.X>=Width-9&&at.Y>=Height-9)m.Result=(IntPtr)17;}
        }
        protected override void Dispose(bool disposing){
            if(disposing){StopFrames();if(layer!=null)layer.Dispose();if(custom!=null)custom.Dispose();if(fallback!=null)fallback.Dispose();if(pixelFont!=null)pixelFont.Dispose();}
            base.Dispose(disposing);
        }
        protected override bool ShowWithoutActivation{get{return true;}}
    }
}
