using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace DeskTrio {
    sealed partial class Desktop {
        Form controls;
        Pet selectedPet,pressedPet,placing;
        Point pressAt;
        bool panelBusy,ignoreMouseUp;
        V pointerOffset;
        Pet landingPet;
        readonly CarryShake carryShake=new CarryShake();
        double placementStarted,placementSway,placementVelocity,landingStarted,landingLift;
        const double LiftSeconds=.18;
        string screenId="";
        static string L(string zh,string en){return Lang.English?en:zh;}
        Screen HomeScreen(){
            foreach(var screen in Screen.AllScreens)if(screen.DeviceName==screenId)return screen;
            return screenId.Length==0?Screen.FromPoint(Cursor.Position):Screen.PrimaryScreen;
        }
        void SetHome(Screen screen){
            screenId=screen.DeviceName;if(!smoke)Registry.SetValue(Preferences,"PetDisplay",screenId);
            ApplyArea(screen.WorkingArea);
        }
        static double LandingSeconds(Pet p){return p.Job==Job.Dizzy?.21:p.Kind==PetKind.Dog||p.Kind==PetKind.Rat?.32:.40;}
        Rectangle PlacementBox(Pet pet){return Rectangle.Union(LocalBox(pet),ScaledBox(pet.Pos,-100,-106,200,172));}
        void AdvancePlacementSway(double dt){
            if(placing.Kind==PetKind.Dog){
                placementSway*=Math.Exp(-14*dt);
                return;
            }
            // Integrate the damped swing in short steps even when a frame is delayed.
            while(dt>0){
                double step=Math.Min(dt,.012);
                placementVelocity+=(-235*placementSway-10*placementVelocity)*step;
                placementSway=Pet.Clamp(placementSway+placementVelocity*step,-22,22);
                dt-=step;
            }
        }
        void MovePet(Pet pet,V point){
            V next=Pet.Keep(point,WorldSize),shift=next-pet.Pos;
            if(shift.Length<.001)return;
            if(placing==pet){
                carryShake.Sample(next,clock.Elapsed.TotalSeconds);pet.Shaken=carryShake.Triggered;
                if(pet.Kind==PetKind.Dog)placementSway=Pet.Clamp(placementSway-shift.X*.36,-7,7);
                else placementVelocity=Pet.Clamp(placementVelocity-7*shift.X,-445,445);
            }
            DirtyMarks(pet);Invalidate(placing==pet?PlacementBox(pet):LocalBox(pet));
            pet.Pos=next;pet.Target=pet.Start=next;
            foreach(var foot in pet.Feet){foot.Pos+=shift;foot.Origin=foot.Pos;foot.Age=-1;foot.Lift=0;}
            Invalidate(placing==pet?PlacementBox(pet):LocalBox(pet));
        }
        void BeginPlacement(Pet pet){
            yard.Cancel(pet);CancelTug();DropPaperOnScreen(pet);DirtyMarks(pet);pet.Stop();commanded.Remove(pet);
            if(landingPet!=null){Invalidate(PlacementBox(landingPet));landingPet=null;}
            placing=pet;pressedPet=null;ignoreMouseUp=true;
            placementStarted=clock.Elapsed.TotalSeconds;
            carryShake.Begin(pet.Pos,placementStarted);
            placementSway=placementVelocity=0;Invalidate(PlacementBox(pet));
        }
        bool PetPointerActive {get{return pressedPet!=null||placing!=null;}}
        void TrackPetPointer(Point screen){
            Point at=PointToClient(screen);
            if(pressedPet!=null){
                Size threshold=SystemInformation.DragSize;
                var clickArea=new Rectangle(pressAt.X-threshold.Width/2,pressAt.Y-threshold.Height/2,
                    threshold.Width,threshold.Height);
                if(clickArea.Contains(screen))return;
                if(!options.AllowPetDrag){ignoreMouseUp=true;EndPlacement();return;}
                BeginPlacement(pressedPet);
            }
            if(placing!=null)MovePet(placing,ToWorld(new V(at.X,at.Y))+pointerOffset);
        }
        bool FinishPetPointer(Point screen){
            if(!PetPointerActive)return false;
            TrackPetPointer(screen);
            var released=placing;
            var click=pressedPet;
            bool mayClick=click!=null&&!ignoreMouseUp&&!paused;
            if(released!=null){
                landingPet=released;
                landingStarted=clock.Elapsed.TotalSeconds;
                landingLift=Pet.Ease(Pet.Clamp((landingStarted-placementStarted)/LiftSeconds,0,1));
            }
            bool dizzy=released!=null&&released.Shaken;
            EndPlacement();
            if(dizzy)released.BeginDizzy();
            if(released!=null&&!smoke&&!paused&&!editing)TryPetCall(released,landingStarted);
            ignoreMouseUp=true;
            Point at=PointToClient(screen);
            if(mayClick&&click.Job==Job.Dizzy)return true;
            if(mayClick&&click.Job==Job.AfterPrank){
                if(options.AllowPetDrag)click.Stop();
                return true;
            }
            if(mayClick&&!IsSpeaking(click)&&!WaitingToSpeak(click)&&click.Job!=Job.Tug&&options.AllowGrab&&Closest(ToWorld(new V(at.X,at.Y)))==click)
                Command(click,Job.Tug);
            return true;
        }
        void PollPetPointer(Point screen,bool leftDown){
            if(!PetPointerActive)return;
            if(leftDown)TrackPetPointer(screen);
            else FinishPetPointer(screen);
        }
        void EndPlacement(){
            if(pressedPet==null&&placing==null)return;
            Pet pet=placing;
            pressedPet=placing=null;
            Capture=false;
            if(pet!=null){pet.Shaken=false;Invalidate(PlacementBox(pet));}
            nextNotice=playTime+2;
        }
        static readonly Color PaperColor=Color.FromArgb(250,250,248),InkColor=Color.FromArgb(42,42,42),RuleColor=Color.FromArgb(211,211,208);
        sealed class ControlWindow:Form {
            [DllImport("user32.dll")]static extern bool ReleaseCapture();
            [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
            [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int bytes);
            [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
            [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int capacity);
            public void FinishTrayOpen(){
                IntPtr active=GetForegroundWindow();if(active==Handle)return;
                var name=new System.Text.StringBuilder(80);
                GetClassName(active,name,name.Capacity);
                string owner=name.ToString();
                if(owner=="Shell_TrayWnd"||owner=="Shell_SecondaryTrayWnd"||owner=="NotifyIconOverflowWindow"||owner=="TopLevelWindowForOverflowXamlIsland")Present();
            }
            public void Present(){
                if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
                bool opening=!Visible;
                if(opening)Show();
                TopMost=true;BringToFront();SetForegroundWindow(Handle);Activate();
                if(!ContainsFocus)TopMost=false;
                if(opening){Invalidate(true);Update();}
            }
            protected override void OnDeactivate(EventArgs e){base.OnDeactivate(e);if(TopMost)TopMost=false;}
            protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible&&TopMost)TopMost=false;}
            public void DragCaption(){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}
            protected override CreateParams CreateParams{get{var p=base.CreateParams;p.Style=(p.Style&~0x00C00000)|0x000C0000;p.ExStyle|=0x02000000;return p;}}
            protected override void OnHandleCreated(EventArgs e){
                base.OnHandleCreated(e);int square=1;DwmSetWindowAttribute(Handle,33,ref square,4);
            }
            protected override void WndProc(ref Message m){
                if(m.Msg==0x83){m.Result=IntPtr.Zero;return;} // Paint the frame while retaining native resizing and system commands.
                base.WndProc(ref m);
                if(m.Msg!=0x84)return;
                int pos=unchecked((int)m.LParam.ToInt64());
                Point at=PointToClient(new Point((short)pos,(short)(pos>>16)));
                bool left=at.X<4,right=at.X>=ClientSize.Width-4,top=at.Y<4,bottom=at.Y>=ClientSize.Height-4;
                m.Result=(IntPtr)(top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:1);
            }
            protected override void OnPaint(PaintEventArgs e){
                base.OnPaint(e);Rectangle edge=ClientRectangle;edge.Width--;edge.Height--;
                e.Graphics.DrawRectangle(Pens.DimGray,edge);
                edge.Inflate(-1,-1);ControlPaint.DrawBorder3D(e.Graphics,edge,Border3DStyle.RaisedInner);
            }
        }
        sealed class CloseGlyph:Button {
            protected override void OnPaint(PaintEventArgs e){
                bool hover=ClientRectangle.Contains(PointToClient(Cursor.Position));
                e.Graphics.Clear(hover?Color.Silver:BackColor);
                int unit=Math.Max(1,(int)Math.Round(e.Graphics.DpiX/96f));
                int x=(Width-9*unit)/2,y=(Height-9*unit)/2;
                for(int i=0;i<9;i++){
                    e.Graphics.FillRectangle(Brushes.Black,x+i*unit,y+i*unit,unit,unit);
                    e.Graphics.FillRectangle(Brushes.Black,x+(8-i)*unit,y+i*unit,unit,unit);
                }
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-3,-3));
            }
        }
        CloseGlyph closePanel;
        Font headingFont;
        bool PointerOnPanel{get{return ControlsOpen&&controls.Bounds.Contains(Cursor.Position);}}
        int rosterMask=-1;
        Pet rosterSelected;
        bool chromeEnglish;
        bool ControlsOpen {get{return controls!=null&&controls.Visible;}}
        TableLayoutPanel roster,nav,footer;
        Panel commandBody;
        int page,actionState;
        double nextActionCheck;
        int CurrentActionState(){
            int state=visibleMask;
            foreach(var pet in pets){
                if(!VisiblePet(pet))continue;
                var season=(int)(pet.OutsideSnow?Season.Winter:pet.CurrentSeason);
                int flags=(RoomForPaper(pet,5)?1:0)|(pet.HasBurial?2:0)|(season<<2)|(AllowsSpecial(pet)?16:0);
                state|=flags<<(4+5*(int)pet.Kind);
            }
            return state;
        }
        void RefreshActionState(double now){
            if(!ControlsOpen||page!=0||panelBusy||Control.MouseButtons!=MouseButtons.None||now<nextActionCheck)return;
            nextActionCheck=now+.4;
            if(CurrentActionState()!=actionState)BuildControls();
        }
        readonly Bitmap[] portraits=new Bitmap[4];
        string portraitPalette;
        readonly PetKind[] rosterOrder={PetKind.Crow,PetKind.Dog,PetKind.Cat,PetKind.Rat};
        readonly int[] pageScroll=new int[4];
        Control activeSupply;
        bool trayOpenPending;
        ToolTip rosterHelp;

        void SelectPortrait(Pet pet){
            bool show=!VisiblePet(pet);SetVisible(pet,show);
            if(show)selectedPet=pet;
            page=0;pageScroll[0]=0;
        }
        void ShowControls(Pet pet,Point where){
            CancelTug();EndPlacement();
            if(pet!=null&&VisiblePet(pet)){selectedPet=pet;page=0;pageScroll[0]=0;}
            bool first=controls==null||controls.IsDisposed;
            if(first)CreateControlWindow();
            if(controls.WindowState==FormWindowState.Minimized)controls.WindowState=FormWindowState.Normal;
            Rectangle area=Screen.FromPoint(where).WorkingArea;
            Point origin=controls.Location;
            if(!first&&Array.Exists(Screen.AllScreens,screen=>screen.WorkingArea.IntersectsWith(controls.Bounds)))
                area=Screen.FromRectangle(controls.Bounds).WorkingArea;
            else origin=new Point(where.X-controls.Width+20,where.Y-controls.Height-5);
            int width=Math.Min(area.Width,controls.Width),height=Math.Min(area.Height,controls.Height);
            int x=Math.Max(area.Left,Math.Min(origin.X,area.Right-width));
            int y=Math.Max(area.Top,Math.Min(origin.Y,area.Bottom-height));
            controls.SetBounds(x,y,width,height);
            if(first||!controls.Visible||pet!=null)BuildControls();
            ((ControlWindow)controls).Present();
        }
        void CreateControlWindow(){
            controls=new ControlWindow{Text="Desktop Pets",Padding=new Padding(6),FormBorderStyle=FormBorderStyle.Sizable,MinimizeBox=false,MaximizeBox=false,
                StartPosition=FormStartPosition.Manual,ShowInTaskbar=true,TopMost=false,MinimumSize=new Size(352,345),
                ClientSize=new Size(356,646),BackColor=PaperColor,ForeColor=InkColor,Font=new Font("Microsoft YaHei UI",11.5f),Icon=crowIcon,KeyPreview=true};
            int tabWidth=TextRenderer.MeasureText("Settings",controls.Font).Width+14;
            int panelWidth=Math.Max(controls.MinimumSize.Width,4*tabWidth+controls.Padding.Horizontal+8);
            controls.MinimumSize=new Size(panelWidth,controls.MinimumSize.Height);
            controls.Width=Math.Max(controls.Width,panelWidth);
            controls.KeyDown+=(s,e)=>{
                int index=(int)e.KeyCode-(int)Keys.D1;
                if(e.Modifiers==Keys.None&&index>=0&&index<4){SelectPortrait(pets.Find(p=>p.Kind==rosterOrder[index]));BuildControls();e.SuppressKeyPress=true;}
            };
            controls.FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;controls.Hide();}};
            
            headingFont=new Font(controls.Font,FontStyle.Bold);
            var captionFont=new Font(controls.Font,FontStyle.Bold);
            rosterHelp=new ToolTip();
            controls.Disposed+=(s,e)=>{
                if(!ReferenceEquals(s,controls))return;
                controls=null;
                rosterHelp.Dispose();rosterHelp=null;captionFont.Dispose();headingFont.Dispose();
                for(int i=0;i<portraits.Length;i++){if(portraits[i]!=null)portraits[i].Dispose();portraits[i]=null;}
                portraitPalette=null;rosterMask=-1;rosterSelected=null;
            };
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(0,0,0,2)};
            foreach(int height in new[]{Math.Max(28,captionFont.Height+6),Math.Max(84,42+controls.Font.Height+20),Math.Max(35,controls.Font.Height+12)})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,Math.Max(36,controls.Font.Height+12)));
            controls.Controls.Add(layout);
            var caption=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Color.FromArgb(226,226,224),AccessibleName="Desktop Pets"};
            caption.Paint+=(s,e)=>{
                e.Graphics.DrawIcon(crowIcon,new Rectangle(6,6,16,16));
                e.Graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                e.Graphics.DrawString("Desktop Pets",captionFont,Brushes.Black,26,3);
                e.Graphics.DrawLine(Pens.Silver,0,caption.Height-1,caption.Width,caption.Height-1);
            };
            caption.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left)((ControlWindow)controls).DragCaption();};
            closePanel=new CloseGlyph{Name="closeWindow",Dock=DockStyle.Right,Width=32,BackColor=caption.BackColor,
                FlatStyle=FlatStyle.Flat,AccessibleRole=AccessibleRole.PushButton};
            closePanel.Click+=(s,e)=>controls.Close();caption.Controls.Add(closePanel);layout.Controls.Add(caption,0,0);
            roster=EvenColumns(4);nav=EvenColumns(4);footer=EvenColumns(2);
            footer.ColumnStyles[0].Width=40;footer.ColumnStyles[1].Width=60;
            commandBody=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty};
            layout.Controls.Add(roster,0,1);layout.Controls.Add(nav,0,2);layout.Controls.Add(commandBody,0,3);layout.Controls.Add(footer,0,4);
        }
        static TableLayoutPanel EvenColumns(int count){
            var row=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=count,RowCount=1,Margin=Padding.Empty,Padding=Padding.Empty};
            for(int i=0;i<count;i++)row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/count));
            row.RowStyles.Add(new RowStyle(SizeType.Percent,100));return row;
        }
        static void ClearControls(Control parent){while(parent.Controls.Count>0)parent.Controls[0].Dispose();}
        Button TextButton(string text,string id,Action action){
            var b=new Button{Text=text,Name=id,AccessibleName=text,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=PaperColor,ForeColor=InkColor,Margin=Padding.Empty,Padding=new Padding(5,0,5,0),Dock=DockStyle.Fill,
                AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(237,237,235);b.FlatAppearance.MouseDownBackColor=Color.Gainsboro;b.Cursor=Cursors.Hand;
            b.Click+=(s,e)=>{if(id=="page"+page)return;RunPanelAction(action);};return b;
        }
        void RunPanelAction(Action action){
            pageScroll[page]=-commandBody.AutoScrollPosition.Y;
            panelBusy=true;try{action();}finally{panelBusy=false;}
            if(controls!=null&&!controls.IsDisposed&&controls.Visible)BuildControls();
        }
        void PreparePortraits(){
            string key=options.UseColors?string.Join(",",Array.ConvertAll(options.Colors,c=>c.ToArgb().ToString())):"default";
            if(key==portraitPalette)return;
            using(var artist=new Painter()){
                artist.SetPalette(options);
                foreach(PetKind kind in rosterOrder){
                    int i=(int)kind;if(portraits[i]!=null)portraits[i].Dispose();
                    var bitmap=new Bitmap(80,42);
                    using(var g=Graphics.FromImage(bitmap)){
                        var model=new Pet(kind,new V(38,31),21);
                        model.Head=model.Body=.30;foreach(var foot in model.Feet){foot.Pos=model.Attach(foot.Offset.X,foot.Offset.Y,0);foot.Yaw=model.Body;}
                        artist.Draw(g,model);
                    }portraits[i]=bitmap;
                }
            }portraitPalette=key;
        }
        void BuildRoster(){
            PreparePortraits();
            for(int i=0;i<rosterOrder.Length;i++){
                var pet=pets.Find(p=>p.Kind==rosterOrder[i]);string name=Lang.T(NameOf(pet));
                var b=TextButton(name,"select"+pet.Kind,()=>SelectPortrait(pet));
                b.Image=portraits[(int)pet.Kind];b.TextImageRelation=TextImageRelation.ImageAboveText;
                b.TextAlign=b.ImageAlign=ContentAlignment.MiddleCenter;b.Padding=Padding.Empty;b.Margin=new Padding(1,0,1,3);
                if(VisiblePet(pet))b.Paint+=(s,e)=>e.Graphics.DrawLine(SystemPens.ControlText,b.Width/3,b.Height-1,b.Width*2/3,b.Height-1);
                b.AccessibleDescription=L("单击显示或收起","Click to show or hide");
                b.AutoEllipsis=false;b.AccessibleDescription+=" · "+(i+1);
                roster.Controls.Add(b,i,0);
                rosterHelp.SetToolTip(b,name+" · "+(i+1)+"\n"+L("单击显示或收起","Click to show or hide"));
            }
        }
        void BuildNavigation(){
            for(int i=0;i<4;i++)nav.ColumnStyles[i].Width=Lang.English?25:i==3?37:21;
            string[] titles={L("动作","Actions"),L("桌面","Desktop"),Lang.T("设置"),L("食物与玩具","Supplies")};
            for(int i=0;i<titles.Length;i++){
                int index=i;
                var b=TextButton(titles[i],"page"+i,()=>page=index);
                b.TextAlign=ContentAlignment.MiddleCenter;b.Padding=Padding.Empty;
                b.Paint+=(s,e)=>{using(var pen=new Pen(page==index?InkColor:RuleColor,page==index?2:1))
                    e.Graphics.DrawLine(pen,0,b.Height-2,b.Width,b.Height-2);};
                nav.Controls.Add(b,i,0);
            }
        }
        TableLayoutPanel CommandGrid(){
            var grid=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                ColumnCount=1,Padding=new Padding(8,5,3,5),Margin=Padding.Empty};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            return grid;
        }
        void Divider(TableLayoutPanel grid){
            int row=grid.RowStyles.Count;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var line=new Panel{BackColor=RuleColor,Height=1,Dock=DockStyle.Top,Margin=new Padding(0,8,6,0)};
            grid.Controls.Add(line,0,row);
        }
        void Heading(TableLayoutPanel grid,string title,string name=""){
            if(grid.RowStyles.Count>0)Divider(grid);
            int row=grid.RowStyles.Count;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var heading=new Label{Name=name,Text=title,ForeColor=Color.Black,Font=headingFont,AutoSize=true,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0,6,0,4)};
            grid.Controls.Add(heading,0,row);
        }
        void AddCommand(TableLayoutPanel grid,Control button){
            int row=grid.RowStyles.Count;
            button.MinimumSize=new Size(0,Math.Max(37,controls.Font.Height+18));
            if(button is Button){button.Padding=new Padding(0,1,30,2);((Button)button).TextAlign=ContentAlignment.MiddleLeft;}
            button.BackColor=PaperColor;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(button,0,row);
        }
        void MemorySettings(TableLayoutPanel grid){
            Heading(grid,L("退出后保留的进度","Keep progress after quitting"));
            foreach(var kind in rosterOrder){
                var p=pets.Find(member=>member.Kind==kind);
                string label=kind==PetKind.Crow?L("乌鸦 · 鸟窝与筑巢","Crow · nest and building"):
                    kind==PetKind.Dog?L("小狗 · 藏骨头","Dog · buried bone"):
                    kind==PetKind.Cat?L("猫 · 睡觉的位置","Cat · sleeping spot"):L("老鼠 · 洞口进度","Rat · burrow progress");
                SettingCheck(grid,"remember"+kind,label,Remembers(p),L("取消勾选，下次启动从头开始","Uncheck to start fresh next time"),keep=>SetRemember(p,keep));
            }
            Heading(grid,L("允许专属动作","Allow special actions"));
            foreach(var kind in rosterOrder){
                var pet=pets.Find(member=>member.Kind==kind);
                string label=kind==PetKind.Crow?L("乌鸦 · 搜集材料筑巢","Crow · collect and build a nest"):
                    kind==PetKind.Dog?L("小狗 · 埋骨头、挖骨头","Dog · bury and dig up bones"):
                    kind==PetKind.Cat?L("小猫 · 藏在图标下睡觉","Cat · nap under icons"):L("老鼠 · 洞口与穿行","Rat · burrows and tunnel travel");
                string hint=kind==PetKind.Rat?L("关闭时隐藏两个洞口并停止穿行","Turn off to hide both holes and stop tunnel travel"):
                    kind==PetKind.Crow?L("关闭时隐藏鸟窝并停止筑巢","Turn off to hide the nest and stop nest building"):
                    L("允许自动或手动触发","Allow automatic and manual actions");
                SettingCheck(grid,"allow"+kind,label,AllowsSpecial(pet),hint,enabled=>{
                    SetSpecialAllowed(pet,enabled);
                    if(kind==PetKind.Crow)RefreshNestSiteCommand();
                });
            }
        }
        CheckBox SettingCheck(TableLayoutPanel grid,string name,string label,bool value,string hint,Action<bool> changed){
            var check=new CheckBox{FlatStyle=FlatStyle.Flat,CheckAlign=ContentAlignment.MiddleRight,Text=label,Name=name,Checked=value,Dock=DockStyle.Fill,
                Padding=new Padding(2,0,13,0),Margin=Padding.Empty,AccessibleName=label,AccessibleDescription=hint};
            check.CheckedChanged+=(s,e)=>changed(check.Checked);AddCommand(grid,check);return check;
        }
        void CheckBurrowSwitch(){
            int oldMask=visibleMask,oldAllowed=allowedMask,oldRemember=rememberMask,oldPage=page;
            int index=pets.FindIndex(member=>member.Kind==PetKind.Rat);
            Pet previous=pets[index];
            var rat=new Pet(PetKind.Rat,new V(WorldSize.Width*.45,WorldSize.Height*.5),129);
            pets[index]=rat;visibleMask=1<<(int)PetKind.Rat;
            try{
                ShowControls(null,Bounds.Location);
                page=2;BuildControls();
                var allow=(CheckBox)controls.Controls.Find("allowRat",true)[0];
                var remember=(CheckBox)controls.Controls.Find("rememberRat",true)[0];
                var crowAllowed=AllowsSpecial(residentCrow);
                allow.Checked=true;
                Command(rat,Job.Habitat);
                for(int n=0;n<5000&&rat.Act!=HabitatAct.RestInside;n++)
                    rat.Update(.01,WorldSize,rat.Pos,false,false);
                if(!rat.HasHole||!rat.HasTunnelExit||rat.BurrowScale!=0)
                    throw new InvalidOperationException("Rat test needs two burrows and an active tunnel trip");
                var left=Point.Round(ToPixel(rat.Hole(WorldSize,false)).Point);
                var right=Point.Round(ToPixel(rat.Hole(WorldSize,true)).Point);
                int mouth=Color.FromArgb(62,57,56).ToArgb();
                using(var frame=new Bitmap(Width,Height)){
                    DrawToBitmap(frame,ClientRectangle);
                    if(frame.GetPixel(left.X,left.Y).ToArgb()!=mouth||frame.GetPixel(right.X,right.Y).ToArgb()!=mouth)
                        throw new InvalidOperationException("Both tunnel openings should be visible together");
                    allow.Checked=false;
                    Command(rat,Job.Habitat);
                    DrawToBitmap(frame,ClientRectangle);
                    if(rat.PerformingSpecial||AllowsSpecial(rat)||AllowsSpecial(residentCrow)!=crowAllowed||
                        frame.GetPixel(left.X,left.Y).ToArgb()==mouth||frame.GetPixel(right.X,right.Y).ToArgb()==mouth)
                        throw new InvalidOperationException("The rat switch must hide both holes and stop travel independently of the crow");
                    allow.Checked=true;
                    DrawToBitmap(frame,ClientRectangle);
                    if(!AllowsSpecial(rat)||!rat.HasHole||!rat.HasTunnelExit||
                        frame.GetPixel(left.X,left.Y).ToArgb()!=mouth||frame.GetPixel(right.X,right.Y).ToArgb()!=mouth)
                        throw new InvalidOperationException("Turning on rat specials restores the existing hole pair");
                }

                remember.Checked=true;
                activityMemory.Finish(rat,WorldSize,Remembers(rat));
                var restored=new Pet(PetKind.Rat,rat.Pos,193);
                activityMemory.Restore(restored,WorldSize);
                if(!restored.HasHole||!restored.HasTunnelExit)
                    throw new InvalidOperationException("Remembering the rat saves both holes");
                remember.Checked=false;
                activityMemory.Finish(rat,WorldSize,Remembers(rat));
                var fresh=new Pet(PetKind.Rat,rat.Pos,193);
                activityMemory.Restore(fresh,WorldSize);
                if(fresh.HasHole||fresh.HasTunnelExit)
                    throw new InvalidOperationException("Turning off rat memory clears both holes on quit");
            }finally{
                activityMemory.Finish(rat,WorldSize,false);
                commanded.Remove(rat);pets[index]=previous;
                visibleMask=oldMask;allowedMask=oldAllowed;rememberMask=oldRemember;page=oldPage;controls.Hide();
            }
        }


        void RefreshNestSiteCommand(){
            bool enabled=AllowsSpecial(residentCrow)&&VisiblePet(residentCrow);
            foreach(var item in menu.Items.Find("nestSite",true))item.Enabled=enabled;
            foreach(var button in commandBody.Controls.Find("nestSite",true))button.Enabled=enabled;
        }
        void SupplyList(TableLayoutPanel grid){
            for(int i=0;i<DeskItem.Names.Length;i++){
                if(i==0||i==4)Heading(grid,Lang.T(i==0?"食物":"玩具"));
                ItemKind kind=(ItemKind)i;string name=Lang.T(DeskItem.Names[i]);
                var row=new Label{Text=name,Name="supply"+i,AccessibleName=name,AccessibleDescription=Lang.T("按住物品拖到桌面"),
                    Dock=DockStyle.Fill,Margin=Padding.Empty,Height=33,MinimumSize=new Size(0,33),Padding=new Padding(3,0,40,0),
                    TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand};
                row.Paint+=(s,e)=>itemArt.Draw(e.Graphics,kind,row.Width-21,row.Height/2,1.65f,0);
                row.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left){activeSupply=row;row.Capture=true;}};
                row.MouseMove+=(s,e)=>{if(activeSupply==row&&row.Capture)PreviewShelfItem(kind,row.PointToScreen(e.Location));};
                row.MouseUp+=(s,e)=>{if(e.Button==MouseButtons.Left&&activeSupply==row){Point at=row.PointToScreen(e.Location);activeSupply=null;row.Capture=false;DropShelfItem(kind,at);}};
                row.MouseCaptureChanged+=(s,e)=>{if(!row.Capture&&activeSupply==row){activeSupply=null;ClearGhost();}};
                AddCommand(grid,row);
            }
        }
        static void MarkSelected(Button button){
            button.AccessibleDescription=L("已选中","Selected");
            button.Paint+=(s,e)=>{
                int x=button.Width-20,y=button.Height/2;
                using(var pen=new Pen(button.ForeColor,1.5f)){
                    e.Graphics.DrawLines(pen,new[]{new Point(x-4,y),new Point(x-1,y+3),new Point(x+5,y-4)});
                }
            };
        }
        Button Entry(ToolStripMenuItem item){
            var b=TextButton(item.Text,item.Name??"",()=>item.PerformClick());
            if(item.Checked)MarkSelected(b);
            b.Enabled=item.Enabled;b.Height=29;b.MinimumSize=new Size(0,29);b.AccessibleName=item.Text;
            return b;
        }
        void MenuSection(TableLayoutPanel grid,ToolStripItemCollection items){
            foreach(ToolStripItem item in items){
                var entry=item as ToolStripMenuItem;if(entry==null||entry.HasDropDownItems)continue;
                if(entry.Name=="weatherStatus"){
                    var status=new Label{Name=entry.Name,Text=entry.Text,AutoSize=true,Dock=DockStyle.Fill,
                        Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleLeft};
                    AddCommand(grid,status);
                }else AddCommand(grid,Entry(entry));
            }
            foreach(ToolStripItem item in items){
                var entry=item as ToolStripMenuItem;if(entry==null||!entry.HasDropDownItems)continue;
                Heading(grid,entry.Text);MenuSection(grid,entry.DropDownItems);
            }
        }
        void AnimalCallSettings(TableLayoutPanel grid){
            Heading(grid,L("动物叫声","Animal calls"));
            foreach(var pet in rosterOrder){
                var kind=pet;
                string label=kind==PetKind.Crow?L("乌鸦","Crow"):kind==PetKind.Dog?L("小狗","Dog"):
                    kind==PetKind.Cat?L("小猫","Cat"):L("老鼠","Mouse");
                SettingCheck(grid,"animalCall"+kind,label,options.CallsEnabled(kind),
                    L("控制这只宠物的叫声","Toggles this pet's calls"),enabled=>{
                        options.SetCalls(kind,enabled);
                        if(!enabled){
                            Pet animal=ChatPet(kind);animal.CallStarted=double.NegativeInfinity;
                            animal.CallStrength=0;Invalidate(PlacementBox(animal));
                        }
                        if(!smoke)options.Save(Preferences);
                    });
            }
        }
        void BuildControls(){
            if(controls==null||controls.IsDisposed)return;
            if(selectedPet==null||!VisiblePet(selectedPet))selectedPet=pets.Find(VisiblePet);
            var focus=controls.ActiveControl;
            string focusId=focus!=null?focus.Name:"";
            controls.SuspendLayout();roster.SuspendLayout();nav.SuspendLayout();commandBody.SuspendLayout();footer.SuspendLayout();
            try{
                bool languageChanged=nav.Controls.Count==0||chromeEnglish!=Lang.English;
                string oldPalette=portraitPalette;PreparePortraits();
                if(languageChanged||rosterMask!=visibleMask||rosterSelected!=selectedPet||oldPalette!=portraitPalette){
                    rosterHelp.RemoveAll();ClearControls(roster);BuildRoster();rosterMask=visibleMask;rosterSelected=selectedPet;
                }
                if(languageChanged){closePanel.AccessibleName=L("关闭窗口","Close window");ClearControls(nav);ClearControls(footer);BuildNavigation();chromeEnglish=Lang.English;}
                nav.Invalidate(true);PopulateMenu(selectedPet,page==0);
                var grid=CommandGrid();var actions=(ToolStripMenuItem)menu.Items["actions"];
                if(page==0){
                    actionState=CurrentActionState();
                    if(actions.DropDownItems.Count==0)Heading(grid,L("点头像让宠物出现","Click a pet above to show it"));
                    foreach(ToolStripMenuItem group in actions.DropDownItems){
                        Heading(grid,group.Text+L("的动作"," actions"),group.Name);
                        foreach(ToolStripMenuItem entry in group.DropDownItems)AddCommand(grid,Entry(entry));
                    }
                }
                if(page==2){
                    Heading(grid,L("鼠标互动","Mouse interaction"));
                    SettingCheck(grid,"allowPetDrag",L("允许用鼠标拖动桌宠","Drag pets with the mouse"),options.AllowPetDrag,
                        L("按住并拖动桌宠，把它拎到想放的位置再松开","Hold and drag a pet to pick it up, then release to set it down"),enabled=>{
                            options.AllowPetDrag=enabled;
                            if(!enabled&&(placing!=null||pressedPet!=null)){ignoreMouseUp=true;EndPlacement();}
                            if(!smoke)options.Save(Preferences);
                        });
                    SettingCheck(grid,"allowMouseGrab",L("允许桌宠叼住鼠标","Let pets grab the cursor"),options.AllowGrab,
                        L("对所有桌宠生效","Applies to all pets"),enabled=>{
                            options.AllowGrab=enabled;
                            if(!enabled)CancelTug();
                            if(!smoke)options.Save(Preferences);
                        });
                    AnimalCallSettings(grid);
                    ChatSettings(grid);
                    MemorySettings(grid);
                }
                if(page==3)SupplyList(grid);
                if(languageChanged){var language=TextButton(L("English","简体中文"),"language",()=>SetLanguage(!Lang.English));
                language.AccessibleDescription="切换语言 / Switch language";footer.Controls.Add(language,0,0);}
                foreach(ToolStripItem item in menu.Items){
                    var entry=item as ToolStripMenuItem;if(entry==null||entry==actions||entry.Name=="cast")continue;
                    if(entry.HasDropDownItems){
                        bool content=entry.Text==Lang.T("图片与便签");
                        if(page==(content?1:2)){Heading(grid,entry.Text);MenuSection(grid,entry.DropDownItems);}
                    }else if(entry.Name=="shelf"){
                        if(page==3){Divider(grid);AddCommand(grid,Entry(entry));}
                    }else if(entry.Text==Lang.T("退出桌宠")){
                        if(!languageChanged)continue;
                        var quit=TextButton(L("退出程序","Quit Desktop Pets"),"quit",()=>Close());
                        quit.TextAlign=ContentAlignment.MiddleRight;footer.Controls.Add(quit,1,0);
                    }else{
                        if(page==1)AddCommand(grid,Entry(entry));
                    }
                }
                if(page==2){Heading(grid,L("活动屏幕","Pet display"));int i=0;
                    foreach(Screen screen in Screen.AllScreens){string text=L("屏幕 ","Display ")+(++i)+" · "+screen.Bounds.Width+" × "+screen.Bounds.Height;
                        var b=TextButton(text,"",()=>SetHome(screen));if(screen.WorkingArea==Bounds)MarkSelected(b);b.MinimumSize=new Size(0,27);AddCommand(grid,b);}
                }
                var old=commandBody.Controls.Count==0?null:commandBody.Controls[0];
                commandBody.Controls.Add(grid);grid.BringToFront();if(old!=null)old.Dispose();
            }finally{
                footer.ResumeLayout(true);nav.ResumeLayout(true);roster.ResumeLayout(true);commandBody.ResumeLayout(true);controls.ResumeLayout(true);
                commandBody.AutoScrollPosition=new Point(0,pageScroll[page]);
            }
            if(focusId.Length>0&&controls.Visible&&focus.IsDisposed){var next=controls.Controls.Find(focusId,true);if(next.Length>0)next[0].Focus();}
        }

    }
}
