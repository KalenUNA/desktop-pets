using System;
using System.Diagnostics;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Microsoft.Win32;
using Timer=System.Windows.Forms.Timer;
namespace DeskTrio {
    sealed partial class Desktop:Form {
        readonly Color key=Color.Magenta;
        readonly Painter paint=new Painter();
        readonly PaperArt paperArt=new PaperArt();
        Pet menuPet;
        double nextTwig=27,nextAnyPetCall=12;
        readonly double[] nextPetCalls={31,22,18,26};
        Task<DesktopFind> iconScan;Task<DesktopFind> bedScan;
        Point? previousForageIcon;
        readonly NestMemory nestMemory;
        readonly ActivityMemory activityMemory;
        int rememberMask;
        bool Remembers(Pet p){return (rememberMask&(1<<(int)p.Kind))!=0;}
        void SetRemember(Pet p,bool keep){
            int bit=1<<(int)p.Kind;rememberMask=keep?rememberMask|bit:rememberMask&~bit;
            if(!smoke)Registry.SetValue(Preferences,"RememberActivities",rememberMask,RegistryValueKind.DWord);
        }
        void SaveNest(Pet crow){if(Remembers(crow))nestMemory.SaveIfChanged(crow);}
        void FinishActivities(){
            foreach(var p in pets){
                activityMemory.Finish(p,WorldSize,Remembers(p));
                activityMemory.FinishFood(p,WorldSize,Remembers(p),yard);
            }
            if(Remembers(residentCrow))SaveNest(residentCrow);else nestMemory.Forget();
        }
        readonly Pet residentCrow;
        const int AllSpecialActions=15;
        int allowedMask=AllSpecialActions;
        bool AllowsSpecial(Pet pet){return (allowedMask&(1<<(int)pet.Kind))!=0;}
        static int ReadAllowedMask(object saved,object oldNest){
            if(saved is int)return (int)saved&AllSpecialActions;
            return object.Equals(oldNest,0)?AllSpecialActions&~(1<<(int)PetKind.Crow):AllSpecialActions;
        }
        bool draggingNest;
        V nestDragCenter,nestDragOffset;
        void FinishNestDrag(){
            if(!draggingNest)return;
            draggingNest=false;
            if((residentCrow.Nest(WorldSize)-nestDragCenter).Length>.01){
                residentCrow.PlaceNest(nestDragCenter,WorldSize);
                yard.MoveCache(residentCrow,WorldSize);
                SaveNest(residentCrow);
            }
            Capture=false;Invalidate();
        }
        MouseButtons menuButtons;
        readonly List<Pet> pets=new List<Pet>();
        readonly HashSet<Pet> commanded=new HashSet<Pet>();
        bool HeldOrPressed(Pet p){return p==placing||p==pressedPet;}
        bool FreeToAct(Pet p){return VisiblePet(p)&&!HeldOrPressed(p)&&p!=landingPet&&p.Job!=Job.Dizzy&&!commanded.Contains(p);}
        bool Available(Pet p){return FreeToAct(p)&&!IsSpeaking(p)&&!WaitingToSpeak(p);}
        readonly Dictionary<Pet,Paper> attached=new Dictionary<Pet,Paper>();
        readonly List<Paper> papers=new List<Paper>();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly Icon crowIcon;
        System.Threading.Timer timer;
        int framePending;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly bool smoke;
        readonly string defaultPhotos;
        Gallery gallery;
        readonly Notes notes;
        readonly PetSounds sounds=new PetSounds();
        bool soundEnabled;
        int activity=1;
        double nextAntic,playTime;
        Pet automaticPet;
        bool waitingForPair;
        bool firstActivity=true,editing,shelfWanted=true;
        readonly PetOptions options=new PetOptions();
        readonly Playground yard=new Playground(Environment.TickCount);
        readonly ItemArt itemArt=new ItemArt();
        readonly Random choices=new Random();
        ItemShelf shelf;
        ItemKind? ghost;
        V ghostAt;
        DeskItem dragging;
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        bool paused,previousEscape;double last,escAge,acc;
        Pet tugOwner;
        readonly TugResponse grip=new TugResponse();
        double gripDeadline,tugCooldown,gripDpi=1,tugTravel;
        void FinishCursorPrank(Pet pet){
            bool displaced=tugTravel>=4;
            CancelTug();
            if(displaced)pet.AfterCursorBite();
        }
        void ReleasePointer(){
            if(tugOwner!=null)tugOwner.GripResistance=0;grip.Reset();tugTravel=0;
        }
        void CancelUnavailablePointer(){
            CancelTug();
            pointerAnchor=null;
            double retry=playTime+.8;
            tugCooldown=Math.Max(tugCooldown,retry);
            nextNotice=retry;
        }
        void PullPointer(Pet pet,double now){
            Point cursor;
            if(!GetCursorPos(out cursor)||Cursor.Clip!=SystemInformation.VirtualScreen||!Bounds.Contains(cursor)){
                CancelUnavailablePointer();return;
            }
            if(!grip.Held){
                grip.Begin(cursor,now);gripDeadline=now+TugResponse.HoldSeconds+.15;
                using(var graphics=CreateGraphics())gripDpi=Math.Max(1,graphics.DpiX/96.0);
            }
            Point mouth=GripScreenPoint(pet),next;
            if(now>=gripDeadline||!grip.Pull(cursor,mouth,pet.Target-pet.Pos,now,gripDpi,out next)){
                tugCooldown=playTime+4;nextNotice=Math.Max(nextNotice,tugCooldown);FinishCursorPrank(pet);return;
            }
            pet.GripResistance=grip.Resistance;
            next=new Point((int)Pet.Clamp(next.X,Left,Right-1),(int)Pet.Clamp(next.Y,Top,Bottom-1));
            if(!SetCursorPos(next.X,next.Y)){CancelUnavailablePointer();return;}
            tugTravel+=new V(next.X-cursor.X,next.Y-cursor.Y).Length;
            grip.DidWrite(next);
        }
        int magnification=2,visibleMask=1<<(int)PetKind.Crow;
        Size shelfSize=new Size(264,168);
        V? pointerAnchor;
        double nextNotice,watchUntil,nextPaperPrank;
        Pet watchingPointer;
        V watchedDirection;
        V? GuardedSpot(Pet pet,V pointer){
            if(!AllowsSpecial(pet))return null;
            V spot;double radius;
            if(pet.Kind==PetKind.Crow&&pet.NestSticks>0){spot=pet.Nest(WorldSize);radius=57;}
            else if(pet.Kind==PetKind.Dog&&pet.HasBurial){spot=pet.BuriedAt;radius=51;}
            else if(pet.Kind==PetKind.Rat&&pet.HasHole){
                spot=pet.Hole(WorldSize,false);radius=45;
                V exit=pet.Hole(WorldSize,true);
                if(pet.HasTunnelExit&&(pointer-exit).Length<(pointer-spot).Length)spot=exit;
            }else return null;
            return (pointer-spot).Length<radius?(V?)spot:null;
        }
        const string Preferences=@"HKEY_CURRENT_USER\Software\DesktopTrio";
        Size WorldSize {get{return new Size(Math.Max(1,ClientSize.Width/magnification),Math.Max(1,ClientSize.Height/magnification));}}
        bool VisiblePet(Pet p){return (visibleMask&(1<<(int)p.Kind))!=0;}
        V ToWorld(V pixel){return pixel*(1.0/magnification);}
        V ToPixel(V position){return position*magnification;}
        void ReadPreferences(){
            options.Load(Preferences);
            object saved=Registry.GetValue(Preferences,"RememberActivities",null);
            if(saved is int)rememberMask=(int)saved&15;
            allowedMask=ReadAllowedMask(Registry.GetValue(Preferences,"AllowedSpecialActions",null),Registry.GetValue(Preferences,"NestVisible",1));
            shelfWanted=!object.Equals(Registry.GetValue(Preferences,"ShelfVisible",1),0);
            soundEnabled=object.Equals(Registry.GetValue(Preferences,"Sound",1),1);
            object pace=Registry.GetValue(Preferences,"Activity",1);
            if(pace is int&&(int)pace>=0&&(int)pace<=2)activity=(int)pace;
            object display=Registry.GetValue(Preferences,"DisplayV3",null);
            ReadDisplay(display??Registry.GetValue(Preferences,"DisplayV2",null),Registry.GetValue(Preferences,"Display",null),display==null);
            object w=Registry.GetValue(Preferences,"ShelfWidth",264),h=Registry.GetValue(Preferences,"ShelfHeight",168);
            if(w is int&&h is int)shelfSize=new Size(Math.Max(212,(int)w),Math.Max(145,(int)h));
        }
        void ReadDisplay(object current,object legacy,bool fromOldVersion=false){
            magnification=2;visibleMask=1<<(int)PetKind.Crow;
            if(current is int){
                int bits=(int)current,scale=bits>>4;
                if(scale>=1&&scale<=3){magnification=scale;visibleMask=bits&15;
                    if(fromOldVersion&&visibleMask==(1<<(int)PetKind.Dog))visibleMask=1<<(int)PetKind.Crow;
                    return;}
            }
            if(legacy is int){
                int bits=(int)legacy,scale=bits>>3;
                if(scale>=1&&scale<=3){magnification=scale;if((bits&7)!=7)visibleMask=bits&7;}
            }
        }
        void SavePreferences(){
            if(!smoke){
                Registry.SetValue(Preferences,"DisplayV3",(magnification<<4)|visibleMask,RegistryValueKind.DWord);
                Registry.SetValue(Preferences,"Activity",activity,RegistryValueKind.DWord);
                Registry.SetValue(Preferences,"Sound",soundEnabled?1:0,RegistryValueKind.DWord);
                Registry.SetValue(Preferences,"ShelfVisible",shelfWanted?1:0,RegistryValueKind.DWord);
            }
        }
        void PutNestAway(Pet crow){
            SaveNest(crow);
            foreach(var icon in crow.Finds)if(icon!=null)icon.ReleaseImage();
        }
        void StopSpecial(Pet pet){
            if(!pet.PerformingSpecial)return;
            pet.Stop();commanded.Remove(pet);
        }
        void SetSpecialAllowed(Pet pet,bool enabled){
            if(AllowsSpecial(pet)==enabled)return;
            int bit=1<<(int)pet.Kind;allowedMask=enabled?allowedMask|bit:allowedMask&~bit;
            if(!enabled){
                if(pet==residentCrow){
                    FinishNestDrag();PutNestAway(pet);
                }
                StopSpecial(pet);
            }
            if(!smoke)Registry.SetValue(Preferences,"AllowedSpecialActions",allowedMask,RegistryValueKind.DWord);
            Invalidate();
        }
        void SetVisible(Pet p,bool show){
            if(VisiblePet(p)==show)return;
            if(!show)commanded.Remove(p);
            int bit=1<<(int)p.Kind;
            if(show)visibleMask|=bit;
            else {
                yard.Cancel(p);
                DirtyMarks(p);visibleMask&=~bit;DropPaperOnScreen(p);
                if(tugOwner==p)CancelTug();
                if(p==pressedPet||p==placing){ignoreMouseUp=true;EndPlacement();}
                if(p==landingPet){Invalidate(PlacementBox(p));landingPet=null;}
                p.Stop();p.Marks.Clear();p.Particles.Clear();
                paint.ReleaseAtlas(p.Kind);
                if(p==residentCrow)PutNestAway(p);
            }
            SavePreferences();Invalidate();
        }
        void SetMagnification(int value){
            if(value==magnification)return;
            double ratio=magnification/(double)value;magnification=value;
            yard.EndPair();
            foreach(var item in yard.Items){
                yard.Release(item);
                item.Pos=item.StoredFor==null?Pet.Keep(item.Pos*ratio,WorldSize):Playground.KeepFood(item.Pos*ratio,WorldSize);
                item.Velocity=item.Velocity*ratio;
            }
            foreach(Pet p in pets){
                if(p.Job==Job.Habitat)p.Stop();
                p.BuriedAt=Pet.Keep(p.BuriedAt*ratio,WorldSize);
                V at=Pet.Keep(p.Pos*ratio,WorldSize),shift=at-p.Pos;
                p.Pos=at;p.TwigSpot=Pet.Keep(p.TwigSpot*ratio,WorldSize);p.Start+=shift;p.Target=(p.Job==Job.Fetch||p.Job==Job.FindMud||p.Job==Job.SeasonalPlay&&p.PlaySeason!=Season.Summer)?p.EdgeTarget(WorldSize):Pet.Keep(p.Target*ratio,WorldSize);p.GripFrom=p.GripFrom*ratio;
                foreach(Foot foot in p.Feet){foot.Pos+=shift;foot.Origin+=shift;}
                foreach(Mark mark in p.Marks)mark.Pos=mark.Pos*ratio;
                foreach(SeasonParticle particle in p.Particles)particle.Pos=particle.Pos*ratio;
                if(p.Carrying&&attached.ContainsKey(p))PositionPaper(p,attached[p]);
            }
            SavePreferences();Invalidate();
        }
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")]static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")]static extern bool SetCursorPos(int x,int y);
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x08000000|0x80;return c;}}
        internal static string PhotosPath(string root){return Path.Combine(root,"photos");}
        internal static string TipsFile(string root){return Path.Combine(root,"tips","我的便签.txt");}
        public Desktop(bool selfcheck,string testFolder){
            string contentRoot=testFolder??AppDomain.CurrentDomain.BaseDirectory;
            defaultPhotos=PhotosPath(contentRoot);
            string saved=selfcheck?null:Registry.GetValue(Preferences,"PhotosFolder","") as string;
            gallery=new Gallery(string.IsNullOrWhiteSpace(saved)?defaultPhotos:saved);
            notes=new Notes(TipsFile(contentRoot));
            if(!selfcheck&&object.Equals(Registry.GetValue(Preferences,"OnlineMemeNotes",0),1))notes.Feed.SetEnabled(true);
            using(var stream=typeof(Desktop).Assembly.GetManifestResourceStream("crow-head.ico"))
            using(var small=new Icon(stream,SystemInformation.SmallIconSize))crowIcon=(Icon)small.Clone();
            Icon=crowIcon;
            smoke=selfcheck;
            if(!smoke){ReadPreferences();Lang.English=object.Equals(Registry.GetValue(Preferences,"Language","zh"),"en");
                weatherSource=Registry.GetValue(Preferences,"OutdoorSource","") as string??"";}
            nextAntic=options.First;paint.SetPalette(options);
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;
            TopMost=true;BackColor=TransparencyKey=key;DoubleBuffered=true;
            screenId=smoke?"":(Registry.GetValue(Preferences,"PetDisplay","") as string??"");
            var home=HomeScreen();if(screenId.Length==0)screenId=home.DeviceName;Bounds=home.WorkingArea;
            if(smoke){Bounds=new Rectangle(-24000,-24000,720,480);TopMost=false;}
            int seed=smoke?4321:Environment.TickCount;
            pets.Add(new Pet(PetKind.Rat,new V(WorldSize.Width*.38,WorldSize.Height*.54),seed));
            pets.Add(new Pet(PetKind.Cat,new V(WorldSize.Width*.61,WorldSize.Height*.65),seed+1));
            residentCrow=new Pet(PetKind.Crow,new V(WorldSize.Width*.63,WorldSize.Height*.35),seed+2);
            pets.Add(residentCrow);
            string nestFolder=testFolder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Desktop Pets");
            nestMemory=new NestMemory(nestFolder);activityMemory=new ActivityMemory(nestFolder);
            if(Remembers(residentCrow))nestMemory.Restore(residentCrow);
            pets.Add(new Pet(PetKind.Dog,new V(WorldSize.Width*.30,WorldSize.Height*.74),seed+3));
            foreach(var member in pets)if(Remembers(member)){
                activityMemory.Restore(member,WorldSize);
                activityMemory.RestoreFood(member,WorldSize,yard);
            }
            foreach(var member in pets)if(!AllowsSpecial(member))StopSpecial(member);
            if(residentCrow.Job==Job.Scout)StartForage(residentCrow);
            if(!smoke){
                tray.Icon=crowIcon;tray.Text=L("Desktop Pets · 点击打开控制窗","Desktop Pets · click for controls");tray.Visible=true;
                SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            }
            tray.MouseClick+=(s,e)=>{
                if(e.Button!=MouseButtons.Left&&e.Button!=MouseButtons.Right)return;
                if(trayOpenPending||Disposing||IsDisposed)return;
                trayOpenPending=true;Point at=Cursor.Position;
                // Let the shell finish its right-click callback before creating any child windows.
                BeginInvoke((Action)(()=>{
                    trayOpenPending=false;if(Disposing||IsDisposed)return;
                    ShowControls(null,at);
                    ((ControlWindow)controls).FinishTrayOpen();
                }));
            };
            menu.Opening+=(s,e)=>{CancelTug();PopulateMenu(menuPet);e.Cancel=false;};
            menu.Opened+=(s,e)=>menuButtons=Control.MouseButtons;
            menu.Closed+=(s,e)=>menuPet=null;
            MouseDown+=(s,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                ignoreMouseUp=false;
                V at=ToWorld(new V(e.X,e.Y));
                V center=residentCrow.Nest(WorldSize);
                if(AllowsSpecial(residentCrow)&&VisiblePet(residentCrow)&&residentCrow.NestSticks>0&&Math.Abs(at.X-center.X)<=23&&Math.Abs(at.Y-center.Y)<=15){
                    CancelTug();draggingNest=true;nestDragCenter=center;nestDragOffset=center-at;
                    ignoreMouseUp=true;Capture=true;return;
                }
                dragging=yard.Items.FindLast(item=>item.CanMove&&(item.Pos-at).Length<12);
                if(dragging!=null){yard.MoveByHand(dragging);Capture=true;return;}
                pressedPet=Closest(at);
                if(pressedPet!=null){pressAt=PointToScreen(e.Location);pointerOffset=pressedPet.Pos-at;Capture=true;}
            };
            MouseMove+=(s,e)=>{
                if(PetPointerActive){TrackPetPointer(PointToScreen(e.Location));return;}
                if(draggingNest){
                    Invalidate(ScaledBox(nestDragCenter,-35,-26,71,54));
                    nestDragCenter=Pet.Keep(ToWorld(new V(e.X,e.Y))+nestDragOffset,WorldSize);
                    Invalidate(ScaledBox(nestDragCenter,-35,-26,71,54));return;
                }
                if(dragging==null)return;DirtyItem(dragging.Pos);
                dragging.Pos=Pet.Keep(ToWorld(new V(e.X,e.Y)),WorldSize);DirtyItem(dragging.Pos);
            };
            MouseCaptureChanged+=(s,e)=>{if(!Capture&&draggingNest)FinishNestDrag();if(!Capture&&dragging!=null){dragging.Wait=.35;dragging=null;}};
            MouseUp+=(s,e)=>{
                if(draggingNest){FinishNestDrag();return;}
                if(e.Button==MouseButtons.Left){
                    if(FinishPetPointer(PointToScreen(e.Location)))return;
                    if(ignoreMouseUp){ignoreMouseUp=false;return;}
                }
                if(dragging!=null){dragging.Wait=.35;dragging=null;Capture=false;return;}
                // WinForms may release capture before it raises MouseUp.
                if(e.Button==MouseButtons.Left&&yard.Items.Exists(item=>item.CanMove&&(item.Pos-ToWorld(new V(e.X,e.Y))).Length<12))return;
                Pet p=Closest(ToWorld(new V(e.X,e.Y)));if(p==null)return;
                if(e.Button==MouseButtons.Right)ShowControls(p,PointToScreen(e.Location));
            };
            // A coalesced posted frame keeps animation moving during continuous mouse messages.
            timer=new System.Threading.Timer(_=>{
                if(Interlocked.Exchange(ref framePending,1)!=0)return;
                try{BeginInvoke((Action)(()=>{Interlocked.Exchange(ref framePending,0);if(!IsDisposed&&!Disposing)Tick();}));}
                catch(InvalidOperationException){Interlocked.Exchange(ref framePending,0);}
            },null,Timeout.Infinite,Timeout.Infinite);
            Shown+=(s,e)=>{last=clock.Elapsed.TotalSeconds;timer.Change(0,20);if(!smoke&&shelfWanted)ShowShelf(true);};
        }
        void DisplayChanged(object sender,EventArgs e){if(!IsDisposed&&IsHandleCreated)BeginInvoke((Action)(()=>ApplyArea(HomeScreen().WorkingArea)));}
        void ApplyArea(Rectangle area){
            if(area==Bounds)return;FinishNestDrag();var old=Bounds;EndPlacement();landingPet=null;
            CancelTug();foreach(var p in pets)DropPaperOnScreen(p);Bounds=area;yard.EndPair();
            foreach(var item in yard.Items){
                yard.Release(item);
                item.Pos=item.StoredFor==null?Pet.Keep(item.Pos,WorldSize):Playground.KeepFood(item.Pos,WorldSize);
            }
            foreach(Pet p in pets){V at=Pet.Keep(p.Pos,WorldSize),shift=at-p.Pos;p.Pos=at;foreach(Foot f in p.Feet){f.Pos+=shift;f.Age=-1;f.Lift=0;}p.Stop();}
            foreach(var sheet in papers)if(!sheet.OnTrip){
                sheet.Location=new Point((int)Pet.Clamp(area.Left+sheet.Left-old.Left,area.Left,Math.Max(area.Left,area.Right-sheet.Width)),
                    (int)Pet.Clamp(area.Top+sheet.Top-old.Top,area.Top,Math.Max(area.Top,area.Bottom-sheet.Height)));
            }
            if(shelf!=null)PlaceShelf();Invalidate();
        }
        void DirtyItem(V pos){Invalidate(ScaledBox(pos,-16,-16,33,33));}
        Rectangle lastPlayToy;
        void RefreshPlayToy(){
            Rectangle current=Rectangle.Empty;PairPlay pair=yard.Pair;
            if(pair!=null&&pair.HasToy){
                if(pair.Game==PairGame.Tussle)current=Rectangle.Union(ScaledBox(pair.RopeA,-6,-6,13,22),ScaledBox(pair.RopeB,-6,-6,13,22));
                else current=ScaledBox(pair.ToyPos,-16,-16,33,33);
            }
            if(!lastPlayToy.IsEmpty)Invalidate(lastPlayToy);
            if(!current.IsEmpty)Invalidate(current);
            lastPlayToy=current;
        }
        void ClearGhost(){if(ghost.HasValue)DirtyItem(ghostAt);ghost=null;}
        void PlaceShelf(){shelf.Location=new Point(Math.Max(Left,Right-shelf.Width-14),Math.Max(Top,Bottom-shelf.Height-14));}
        bool CanDropItem(Point screen){
            return Bounds.Contains(screen)&&(shelf==null||!shelf.Visible||!shelf.Bounds.Contains(screen))
                &&(controls==null||!controls.Visible||!controls.Bounds.Contains(screen));
        }
        void PreviewShelfItem(ItemKind kind,Point screen){
            ClearGhost();if(!CanDropItem(screen))return;
            Point local=PointToClient(screen);ghost=kind;ghostAt=ToWorld(new V(local.X,local.Y));DirtyItem(ghostAt);
        }
        void DropShelfItem(ItemKind kind,Point screen){
            ClearGhost();if(!CanDropItem(screen))return;
            Point local=PointToClient(screen);foreach(var old in yard.Items)DirtyItem(old.Pos);
            var item=yard.Add(kind,ToWorld(new V(local.X,local.Y)),WorldSize);DirtyItem(item.Pos);
        }
        void ShowShelf(bool show){
            if(shelf==null){
                shelf=new ItemShelf(itemArt);
                shelf.ClientSize=new Size(Math.Min(shelfSize.Width,Math.Max(212,Width-32)),Math.Min(shelfSize.Height,Math.Max(145,Height-65)));
                shelf.ResizeEnd+=(s,e)=>{
                    if(smoke)return;
                    Registry.SetValue(Preferences,"ShelfWidth",shelf.ClientSize.Width,RegistryValueKind.DWord);
                    Registry.SetValue(Preferences,"ShelfHeight",shelf.ClientSize.Height,RegistryValueKind.DWord);
                };
                PlaceShelf();
                shelf.Dragging=PreviewShelfItem;shelf.Released=DropShelfItem;
                shelf.Cancelled=ClearGhost;shelf.Hidden=()=>{ClearGhost();shelfWanted=false;SavePreferences();};
            }
            shelfWanted=show;if(show)shelf.Show(this);else{shelf.Hide();ClearGhost();}SavePreferences();
        }
        bool DefaultGallery {get{return string.Equals(gallery.Folder,defaultPhotos,StringComparison.OrdinalIgnoreCase);}}
        void SelectGallery(string path){
            string folder=path??defaultPhotos;
            if(!smoke)Registry.SetValue(Preferences,"PhotosFolder",path??"",RegistryValueKind.String);
            gallery=new Gallery(folder);
        }
        void ChooseGallery(){
            editing=true;
            try{
                using(var picker=new FolderBrowserDialog()){
                    picker.Description=Lang.T("选择桌宠取图的文件夹（读取这一层的 PNG、JPG 和 GIF）");
                    picker.ShowNewFolderButton=false;
                    picker.SelectedPath=Directory.Exists(gallery.Folder)?gallery.Folder:
                        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    if(picker.ShowDialog(ControlsOpen?controls:(Form)this)==DialogResult.OK)SelectGallery(picker.SelectedPath);
                }
            }finally{editing=false;}
        }
        void EditOptions(){
            editing=true;
            try{using(var d=new OptionsDialog(options)){
                if(d.ShowDialog(ControlsOpen?controls:(Form)this)!=DialogResult.OK)return;
                d.Apply(options);if(!smoke)options.Save(Preferences);paint.SetPalette(options);
                if(!options.AllowGrab)CancelTug();
                nextAntic=firstActivity?Math.Max(playTime,options.First):playTime+options.Interval(choices,activity);
                Invalidate();
            }}finally{editing=false;}
        }
        Pet Closest(V loc){Pet best=null;double dist=52;foreach(var p in pets){if(!VisiblePet(p)||p.BurrowScale<=0)continue;double gap=(p.Pos+new V(0,-12)-loc).Length;if(gap<dist){dist=gap;best=p;}}return best;}
        V LocalCursor(){Point c=PointToClient(Cursor.Position);return ToWorld(new V(c.X,c.Y));}
        string NameOf(Pet p){return p.Kind==PetKind.Rat?"老鼠":p.Kind==PetKind.Cat?"猫":p.Kind==PetKind.Crow?"乌鸦":"小狗";}
        void AddActions(ToolStripItemCollection list,Pet p){
            if(AllowsSpecial(p)&&p.Kind!=PetKind.Crow)list.Add(p.Kind==PetKind.Dog?(p.HasBurial?"去挖回骨头":"去找骨头埋起来"):p.Kind==PetKind.Rat?"从洞口穿行":"去图标下面睡觉",null,(s,e)=>Command(p,Job.Habitat));
            if(AllowsSpecial(p)&&p.Kind==PetKind.Crow)list.Add("去桌面图标翻找宝贝",null,(s,e)=>Command(p,Job.FindTwig));
            AddPaperAction(list,p,"叼着便签去散步",false,true);
            AddPaperAction(list,p,"叼着小画去散步",true,true);
            list.Add(Seasons.ActionName(p.OutsideSnow?Season.Winter:p.CurrentSeason),null,(s,e)=>Command(p,Job.SeasonalPlay));
        }
        void AddPaperAction(ToolStripItemCollection list,Pet p,string label,bool picture,bool mouth){
            var entry=list.Add(label,null,(s,e)=>{Command(p,Job.Fetch);p.Picture=picture;p.MouthCarry=mouth;});entry.Tag="paper";entry.Enabled=RoomForPaper(p,5);
        }
        void OpenMenu(Pet selected,Point where){
            menuPet=selected;menu.Show(where);
        }
        static bool MenuContains(ToolStripDropDown root,Point point){
            if(root.Bounds.Contains(point))return true;
            foreach(ToolStripItem item in root.Items){
                var sub=item as ToolStripDropDownItem;
                if(sub!=null&&sub.HasDropDownItems&&sub.DropDown.Visible&&MenuContains(sub.DropDown,point))return true;
            }
            return false;
        }
        void CheckMenuPress(Point where,MouseButtons buttons){
            if((buttons&~menuButtons)!=MouseButtons.None&&!MenuContains(menu,where))
                menu.Close(ToolStripDropDownCloseReason.AppClicked);
            menuButtons=buttons;
        }
        void SetLanguage(bool english){
            Lang.English=english;
            if(!smoke)Registry.SetValue(Preferences,"Language",english?"en":"zh");
            tray.Text=L("Desktop Pets · 点击打开控制窗","Desktop Pets · click for controls");
            if(shelf!=null)shelf.Translate();foreach(var sheet in papers)sheet.Translate();
        }
        void PopulateMenu(Pet selected,bool groupedActions=false){
            while(menu.Items.Count>0)menu.Items[0].Dispose();
            var actions=new ToolStripMenuItem("宠物动作"){Name="actions"};menu.Items.Add(actions);
            var shown=pets.FindAll(VisiblePet);
            if(!groupedActions&&(selected!=null||shown.Count==1))AddActions(actions.DropDownItems,selected??shown[0]);
            else foreach(var kind in rosterOrder){
                var actor=shown.Find(pet=>pet.Kind==kind);
                if(actor==null)continue;
                var group=new ToolStripMenuItem(Lang.T(NameOf(actor))){Name="actions"+kind};
                AddActions(group.DropDownItems,actor);
                actions.DropDownItems.Add(group);
            }
            actions.Enabled=shown.Count>0;
            var content=new ToolStripMenuItem("图片与便签");
            var settings=new ToolStripMenuItem("设置");
            var cast=new ToolStripMenuItem("出场角色"){Name="cast"};
            foreach(Pet p in pets){var entry=new ToolStripMenuItem(NameOf(p));entry.Checked=VisiblePet(p);
                entry.Click+=(s,e)=>SetVisible(p,!VisiblePet(p));cast.DropDownItems.Add(entry);}
            cast.DropDownItems.Add(new ToolStripSeparator());
            foreach(Pet pet in pets){
                if(pet.Kind!=PetKind.Crow&&pet.Kind!=PetKind.Cat)continue;
                cast.DropDownItems.Add(pet.Kind==PetKind.Crow?"只让乌鸦出场（记住选择）":"只让小猫出场（记住选择）",null,(s,e)=>{
                    foreach(Pet member in pets)SetVisible(member,member==pet);
                });
            }
            menu.Items.Add(cast);
            var sizes=new ToolStripMenuItem("桌宠大小"){Name="sizes"};
            foreach(int value in new[]{1,2,3}){var entry=new ToolStripMenuItem(value+" 倍");entry.Checked=value==magnification;
                entry.Click+=(s,e)=>SetMagnification(value);sizes.DropDownItems.Add(entry);}
            settings.DropDownItems.Add(sizes);
            var pace=new ToolStripMenuItem("捣乱频率"){Name="pace"};
            string[] modes={"安静（只散步）","日常","活泼"};
            for(int i=0;i<modes.Length;i++){
                int index=i;var entry=new ToolStripMenuItem(modes[i]);entry.Checked=activity==i;
                entry.Click+=(s,e)=>{activity=index;if(activity==0){yard.EndPair();CancelTug();}nextAntic=playTime+options.Interval(choices,activity);SavePreferences();};
                pace.DropDownItems.Add(entry);
            }
            settings.DropDownItems.Add(pace);
            var nestSite=settings.DropDownItems.Add("给乌鸦换个窝址",null,(s,e)=>{
                if(residentCrow.Job==Job.BringTwig||residentCrow.Job==Job.Weave||residentCrow.Act==HabitatAct.NestRest)residentCrow.Stop();
                residentCrow.ChooseNestSite();residentCrow.NestVersion++;
                yard.MoveCache(residentCrow,WorldSize);SaveNest(residentCrow);Invalidate();
            });nestSite.Name="nestSite";nestSite.Enabled=AllowsSpecial(residentCrow)&&VisiblePet(residentCrow);
            settings.DropDownItems.Add("行为与配色…",null,(s,e)=>EditOptions());
            menu.Items.Add(shelf!=null&&shelf.Visible?"收起食物与玩具":"展开食物与玩具",null,(s,e)=>ShowShelf(shelf==null||!shelf.Visible)).Name="shelf";
            var audio=new ToolStripMenuItem("动作音效"){Checked=soundEnabled};
            audio.Click+=(s,e)=>{soundEnabled=!soundEnabled;SavePreferences();};settings.DropDownItems.Add(audio);
            settings.DropDownItems.Add(L("系统音量与输出设备","Windows volume and output"),null,(s,e)=>Process.Start(new ProcessStartInfo("ms-settings:apps-volume"){UseShellExecute=true}));
            if(sounds.OutputError!=0)settings.DropDownItems.Add(L("音频设备错误 ","Audio device error ")+sounds.OutputError).Enabled=false;
            content.DropDownItems.Add("编辑便签（tips，每行一句）",null,(s,e)=>{
                try{
                    Directory.CreateDirectory(Path.GetDirectoryName(notes.EditPath));
                    using(File.Open(notes.EditPath,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)){}
                    Process.Start(new ProcessStartInfo(notes.EditPath){UseShellExecute=true});
                }catch(Exception error){MessageBox.Show(error.Message,Lang.T("编辑我的便签"));}
            });
            var liveNotes=new ToolStripMenuItem(L("联网更新中文口头禅 · 梗 Wiki","Online Chinese sayings · Meme Wiki")){Checked=notes.Feed.Enabled};
            liveNotes.Click+=(s,e)=>{
                notes.Feed.SetEnabled(!notes.Feed.Enabled);
                if(!smoke)Registry.SetValue(Preferences,"OnlineMemeNotes",notes.Feed.Enabled?1:0);
            };
            content.DropDownItems.Add(liveNotes);
            var source=new ToolStripMenuItem("图片来源");
            source.DropDownItems.Add("选择图片文件夹…",null,(s,e)=>ChooseGallery());
            var open=source.DropDownItems.Add("打开当前文件夹",null,(s,e)=>{
                try{
                    if(DefaultGallery)Directory.CreateDirectory(defaultPhotos);
                    if(!Directory.Exists(gallery.Folder)){MessageBox.Show(gallery.Folder,Lang.T("图片文件夹当前不可用"));return;}
                    Process.Start(new ProcessStartInfo(gallery.Folder){UseShellExecute=true});
                }catch(Exception error){MessageBox.Show(error.Message,Lang.T("打开图片文件夹"));}
            });
            open.ToolTipText=gallery.Folder;
            source.DropDownItems.Add("恢复默认 photos",null,(s,e)=>SelectGallery(null)).Enabled=!DefaultGallery;
            content.DropDownItems.Add(source);
            content.DropDownItems.Add("关闭所有便签",null,(s,e)=>{foreach(var note in papers.ToArray())if(!note.HasPicture)note.Close();}).Enabled=papers.Exists(x=>!x.HasPicture);
            menu.Items.Add(content);settings.DropDownItems.Add(WeatherMenu());
            menu.Items.Add(settings);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(paused?"继续活动":"暂停全部",null,(s,e)=>{paused=!paused;if(paused)CancelTug();});
            menu.Items.Add("退出桌宠",null,(s,e)=>Close());Lang.Menu(menu.Items);
        }
        void CancelTug(){ReleasePointer();foreach(Pet p in pets)if(p.Job==Job.Tug)p.Stop();tugOwner=null;}
        bool RoomForPaper(Pet replacing,int limit){
            int total=papers.Count;
            foreach(Pet other in pets)if(other!=replacing&&(other.Job==Job.Fetch||(other.Carrying&&!attached.ContainsKey(other))))total++;
            return total<limit;
        }
        void Command(Pet p,Job job){
            if((job==Job.Habitat||job==Job.FindTwig)&&!AllowsSpecial(p))return;
            if(job==Job.Tug&&(!options.AllowGrab||playTime<tugCooldown))return;
            yard.Cancel(p);
            DirtyMarks(p);DropPaperOnScreen(p);paused=false;if(job==Job.Tug){CancelTug();tugOwner=p;}
            if(job==Job.FindTwig)StartForage(p);
            else p.Begin(job,WorldSize,LocalCursor(),job==Job.SeasonalPlay);
            if(p.Phase!=Phase.Idle)commanded.Add(p);
            SyncPaper(p);
        }
        void StartForage(Pet crow){
            if(smoke){crow.ForageAt(new V(80,60),null,WorldSize);return;}
            if(choices.Next(4)==0){ChooseGroundMaterial(crow);return;}
            crow.Begin(Job.Scout,WorldSize,crow.Pos);
            Rectangle screen=Bounds;
            if(iconScan==null||iconScan.IsCompleted){
                int seed=choices.Next();Point? previous=previousForageIcon;
                var recent=new HashSet<string>();
                foreach(var icon in crow.Finds)if(icon!=null)recent.Add(icon.Key);
                iconScan=Task.Run(()=>DesktopFind.Choose(screen,previous,recent,seed));
            }
        }
        void ChooseForageSource(Pet crow){
            if(crow.Job!=Job.Scout)return;
            if(iconScan!=null&&!iconScan.IsCompleted&&crow.Time<6)return;
            if(iconScan!=null&&iconScan.Status==TaskStatus.RanToCompletion){
                var source=iconScan.Result;
                if(source!=null&&Bounds.Contains(source.Pixel)&&source.Uncovered()){
                    Point at=PointToClient(source.Pixel);
                    crow.ForageAt(ToWorld(new V(at.X,at.Y)),source.Material,WorldSize);
                    iconScan=null;
                    previousForageIcon=source.Pixel;return;
                }
            }
            if(iconScan!=null&&iconScan.IsFaulted){var observed=iconScan.Exception;}
            ChooseGroundMaterial(crow);
        }
        void ChooseGroundMaterial(Pet crow){
            // A loose find also has to be collected away from the nest.
            V home=crow.Nest(WorldSize);
            V spot=Pet.Keep(new V((home.X<WorldSize.Width/2?.78:.22)*WorldSize.Width,
                (.20+choices.NextDouble()*.60)*WorldSize.Height),WorldSize);
            crow.ForageAt(spot,choices.Next(2)==0?NestIcon.Pebble(choices.Next(23)):null,WorldSize);
        }
        void MoveDroppedPaper(Paper paper){
            if(paused||paper.OnTrip)return;
            Point corner=PointToClient(new Point(paper.Left+4,paper.Top+5));
            V at=ToWorld(new V(corner.X,corner.Y));
            Pet closest=null;double best=double.MaxValue;
            foreach(Pet candidate in pets){
                double distance=(candidate.Pos-at).Length;
                if(Available(candidate)&&candidate.Job==Job.Wander&&distance<best){closest=candidate;best=distance;}
            }
            if(closest==null)return;
            CarryDroppedPaper(closest,paper,at);
        }
        void CarryDroppedPaper(Pet pet,Paper paper,V at,bool prank=false){
            pet.PickUpPaper(at,WorldSize,paper.HasPicture,prank);paper.OnTrip=true;attached[pet]=paper;
        }
        bool TryPaperPrank(Pet pet,Point pointer,bool mouseBusy){
            if(playTime<nextPaperPrank||mouseBusy||
                (pet.Kind!=PetKind.Cat&&pet.Kind!=PetKind.Crow))return false;
            foreach(var paper in papers){
                if(!paper.Visible||paper.OnTrip||paper.MovedByPet||!paper.Ready||paper.Bounds.Contains(pointer))continue;
                Point corner=PointToClient(new Point(paper.Left+4,paper.Top+5));
                V at=ToWorld(new V(corner.X,corner.Y));
                if((at-pet.Pos).Length>145)continue;
                CarryDroppedPaper(pet,paper,at,true);paper.MovedByPet=true;
                if(pet.Kind==PetKind.Crow&&pet.NestSticks>0&&AllowsSpecial(pet))pet.StashPaperNear(pet.Nest(WorldSize));
                nextPaperPrank=playTime+90;return true;
            }
            return false;
        }
        void PaperClosed(Paper paper){
            papers.Remove(paper);
            Pet carrier=pets.Find(p=>attached.ContainsKey(p)&&attached[p]==paper);
            if(carrier!=null){attached.Remove(carrier);carrier.Stop();}
        }
        void SyncPaper(Pet p){
            Paper paper;
            if(p.Job==Job.PickPaper)return;
            if(!p.Carrying){attached.Remove(p);return;}
            if(!attached.TryGetValue(p,out paper)){
                paper=new Paper(p.Picture?null:notes.Next(p.Kind),p.Picture?paperArt.Next():null,Bounds);paper.OnTrip=true;papers.Add(paper);attached[p]=paper;
                Paper created=paper;
                paper.VisibleChanged+=(s,e)=>{if(created.Visible&&ControlsOpen&&controls.ContainsFocus&&!panelBusy)controls.BringToFront();};
                paper.FormClosed+=(s,e)=>PaperClosed(created);paper.ReturnRequested+=MoveDroppedPaper;
                PositionPaper(p,paper);paper.SetWindow(!p.MouthCarry);if(p.Picture)paper.LoadGallery(gallery);return;
            }if(p.MouthCarry)paper.SetWindow(false);PositionPaper(p,paper);
        }
        void PositionPaper(Pet p,Paper paper){
            paper.TravelArea=Bounds;
            V tip=ToPixel(p.Tip);
            double dx=Math.Cos(p.Head),dy=Pet.K*Math.Sin(p.Head);
            double hw=paper.Width*.5,hh=paper.Height*.5;
            double reach=Math.Min(hw/Math.Max(.0001,Math.Abs(dx)),hh/Math.Max(.0001,Math.Abs(dy)));
            paper.Location=PointToScreen(new Point((int)Math.Round(tip.X+dx*reach-hw),(int)Math.Round(tip.Y+dy*reach-hh)));
        }
        void DropPaperOnScreen(Pet p){
            Paper n;if(!attached.TryGetValue(p,out n)||n.IsDisposed)return;
            if(p.Job!=Job.PickPaper)PositionPaper(p,n);n.OnTrip=false;Rectangle r=Bounds;n.Location=new Point((int)Pet.Clamp(n.Left,r.Left,r.Right-n.Width),(int)Pet.Clamp(n.Top,r.Top,r.Bottom-n.Height));attached.Remove(p);n.SetWindow(true);
        }
        Rectangle ScaledBox(V at,int dx,int dy,int w,int h){
            return new Rectangle(((int)at.X+dx)*magnification,((int)at.Y+dy)*magnification,w*magnification,h*magnification);
        }
        Rectangle LocalBox(Pet p){
            Rectangle box=ScaledBox(p.Pos,-63,-55,126,88);
            foreach(Foot foot in p.Feet)box=Rectangle.Union(box,ScaledBox(foot.Pos,-9,-10,19,19));
            return box;
        }
        void DirtyMarks(Pet p){
            foreach(Mark m in p.Marks)Invalidate(ScaledBox(m.Pos,-6,-6,13,13));
            if(p.Job==Job.Habitat){
                DirtyItem(p.HabitatProp);
                if(p.Kind==PetKind.Rat){
                    DirtyItem(p.Hole(WorldSize,false));
                    if(p.HasTunnelExit||p.UsingTunnelExit)DirtyItem(p.Hole(WorldSize,true));
                }
            }
            if(p.HasBurial&&p.Act==HabitatAct.Bury)DirtyItem(p.BuriedAt);
            if(p.Job==Job.FindTwig||p.Job==Job.Rummage)Invalidate(ScaledBox(p.TwigSpot,-18,-12,37,25));
            if(p.Particles.Count>0&&p.PlaySeason==Season.Winter){
                Rectangle grains=Rectangle.Empty;
                foreach(SeasonParticle grain in p.Particles){
                    Rectangle dot=ScaledBox(grain.Pos,-1,-1,4,4);
                    grains=grains.IsEmpty?dot:Rectangle.Union(grains,dot);
                }
                Invalidate(grains);return;
            }
            foreach(SeasonParticle particle in p.Particles)Invalidate(ScaledBox(particle.Pos,-6,-6,13,13));
        }
        void ScheduleNext(){firstActivity=false;nextAntic=playTime+options.Interval(choices,activity);}
        void ChooseActivity(V pointer,bool esc){
            if(waitingForPair||automaticPet!=null){
                if(waitingForPair&&yard.Pair!=null)return;
                if(automaticPet!=null&&VisiblePet(automaticPet)&&automaticPet.Job!=Job.Wander)return;
                waitingForPair=false;automaticPet=null;ScheduleNext();
            }
            if(activity==0||yard.Pair!=null)return;
            if(AllowsSpecial(residentCrow)&&playTime>=nextTwig&&playTime>=options.First){
                Pet crow=pets.Find(p=>p.Kind==PetKind.Crow&&Available(p)&&p.Job==Job.Wander);
                if(crow!=null){
                    StartForage(crow);automaticPet=crow;firstActivity=false;
                    int pause=crow.NestReady?(crow.NestSticks<Pet.NestCapacity?36:120):8;
                    nextTwig=playTime+pause+choices.Next(crow.NestReady?20:6);return;
                }
            }
            if(playTime<nextAntic)return;
            if(choices.Next(100)<48&&yard.TryPair(pets,Available,WorldSize,activity,false)){waitingForPair=true;firstActivity=false;return;}
            var free=pets.FindAll(p=>Available(p)&&p.Job==Job.Wander);
            if(free.Count==0){nextAntic=playTime+1;return;}
            Pet pet=free[choices.Next(free.Count)];
            if(TryPaperPrank(pet,Cursor.Position,Control.MouseButtons!=MouseButtons.None)){automaticPet=pet;firstActivity=false;return;}
            V? guarded=GuardedSpot(pet,pointer);
            if(!esc&&playTime>=tugCooldown&&options.AllowGrab&&options.RandomGrab&&tugOwner==null&&Bounds.Contains(Cursor.Position)
                &&(pet.Pos-pointer).Length<150&&guarded.HasValue){
                Command(pet,Job.Tug);pet.GuardPointerFrom(guarded.Value);
            }else{
                int pick=choices.Next(pet.Kind==PetKind.Crow||!AllowsSpecial(pet)?4:5);
                Job job=pick==0?Job.SeasonalPlay:pick==1?Job.Nap:pick==2?Job.Chase:pick==3?Job.Fetch:Job.Habitat;
                if(job==Job.Chase&&(esc||!Bounds.Contains(Cursor.Position)||(pet.Pos-pointer).Length>145))job=Job.Wander;
                if(job==Job.Fetch&&!RoomForPaper(null,2))job=Job.SeasonalPlay;
                if(job==Job.SeasonalPlay&&pet.CurrentSeason==Season.Winter&&!pet.OutsideSnow)job=Job.Wander;
                pet.Begin(job,WorldSize,pointer);
                if(job==Job.Fetch&&!esc&&pet.Kind==PetKind.Crow&&papers.Count==0&&Bounds.Contains(Cursor.Position)&&
                    Control.MouseButtons==MouseButtons.None&&choices.Next(3)==0){
                    pet.Picture=false;pet.MouthCarry=true;
                    pet.StashPaperNear(pointer+new V(pointer.X<WorldSize.Width*.5?36:-92,21));
                }
            }
            automaticPet=pet;firstActivity=false;
        }
        void NoticePointer(V pointer,bool eligible){
            if(PointerOnPanel||!eligible||activity==0||dragging!=null||ghost.HasValue||yard.Pair!=null||tugOwner!=null){
                pointerAnchor=null;watchingPointer=null;return;
            }
            if(!pointerAnchor.HasValue){pointerAnchor=pointer;watchingPointer=null;return;}
            V movement=pointer-pointerAnchor.Value;
            if(movement.Length<5)return;
            pointerAnchor=pointer;
            if(playTime<nextNotice)return;
            Pet nearest=null;
            double radius=135;
            foreach(Pet p in pets){
                double d=(p.Pos-pointer).Length;
                if(p.Job==Job.Wander&&d<radius&&Available(p)){nearest=p;radius=d;}
            }
            if(nearest==null){watchingPointer=null;return;}
            V? guarded=GuardedSpot(nearest,pointer);
            bool teased=watchingPointer==nearest&&watchUntil>=playTime&&
                movement.Unit.X*watchedDirection.X+movement.Unit.Y*watchedDirection.Y<-.32;
            if(!guarded.HasValue&&!teased){
                if(watchingPointer!=nearest||watchUntil<playTime){
                    watchingPointer=nearest;watchedDirection=movement.Unit;watchUntil=playTime+1.35;
                }
                nearest.Watch(pointer,.55);return;
            }
            watchingPointer=null;
            bool bite=options.AllowGrab&&playTime>=tugCooldown;
            nearest.Begin(bite?Job.Tug:Job.Chase,WorldSize,pointer);
            if(bite){tugOwner=nearest;if(guarded.HasValue)nearest.GuardPointerFrom(guarded.Value);}
            nextNotice=playTime+(bite?(activity==2?10:16):(activity==2?4:7));
        }
        Point GripScreenPoint(Pet p){
            Point screen=PointToScreen(Point.Round(ToPixel(p.Tip).Point));
            return new Point((int)Pet.Clamp(screen.X,Left,Right-1),(int)Pet.Clamp(screen.Y,Top,Bottom-1));
        }
        bool TryPetCall(Pet pet,double now){
            int kind=(int)pet.Kind;
            if(!VisiblePet(pet)||!options.CallsEnabled(pet.Kind)||playTime<nextAnyPetCall||
                playTime<nextPetCalls[kind])return false;
            if(!sounds.Play(PetSounds.Voice(pet.Kind),now)){
                nextAnyPetCall=playTime+2;return false;
            }
            pet.CallStarted=now;pet.UpdateCall(now);
            nextPetCalls[kind]=playTime+48+choices.Next(29);
            nextAnyPetCall=playTime+8;
            return true;
        }
        void TickPetCalls(double now){
            if(playTime<nextAnyPetCall)return;
            foreach(var pet in pets){
                if(pet.Job==Job.Wander&&ClientRectangle.Contains(Point.Round(ToPixel(pet.Pos).Point))&&
                    TryPetCall(pet,now))return;
            }
        }
        void Tick(){
            double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.08,now-last);last=now;
            if(smoke){SmokeTick();return;}
            RefreshActionState(now);
            bool esc=(GetAsyncKeyState(0x1b)&0x8000)!=0;
            if(esc&&(pressedPet!=null||placing!=null)){ignoreMouseUp=true;EndPlacement();previousEscape=true;return;}
            if(esc&&!(ControlsOpen&&controls.ContainsFocus)){if(!previousEscape)CancelTug();escAge+=dt;if(escAge>.9){Close();return;}}else escAge=0;previousEscape=esc;
            if(menu.Visible)CheckMenuPress(Cursor.Position,Control.MouseButtons);
            sounds.Idle(now);UpdateWeather();
            foreach(Pet calling in pets){
                double before=calling.CallStrength;calling.UpdateCall(now);
                if(before!=calling.CallStrength&&VisiblePet(calling))Invalidate(PlacementBox(calling));
            }
            if(PetPointerActive)PollPetPointer(Cursor.Position,(GetAsyncKeyState(0x01)&0x8000)!=0);
            if(placing!=null){AdvancePlacementSway(dt);Invalidate(PlacementBox(placing));}
            if(landingPet!=null){
                Invalidate(PlacementBox(landingPet));
                if(now-landingStarted>=LandingSeconds(landingPet))landingPet=null;
            }
            if(!lastPlayToy.IsEmpty&&(yard.Pair==null||!yard.Pair.HasToy))RefreshPlayToy();
            AdvanceScene(now,dt,esc);
        }
        void AdvanceScene(double now,double dt,bool esc){
            if(paused||editing){ResetScreenDialogue();return;}
            acc+=dt;V pointer=LocalCursor();bool overPanel=PointerOnPanel;
            bool pointerFree=!PetPointerActive&&!menu.Visible&&!esc&&!overPanel&&Control.MouseButtons==MouseButtons.None&&
                dragging==null&&!draggingNest&&!ghost.HasValue&&Bounds.Contains(Cursor.Position);
            NoticePointer(pointer,pointerFree);

            foreach(var item in yard.Items)DirtyItem(item.Pos);
            foreach(Pet p in pets){if(VisiblePet(p)){Invalidate(LocalBox(p));DirtyMarks(p);}}
            while(acc>=.01){
                playTime+=.01;
                yard.Tick(.01,pets,Available,WorldSize,dragging,VisiblePet);
                ChooseActivity(pointer,esc||overPanel||PetPointerActive);
                Pet cat=ChatPet(PetKind.Cat),dog=ChatPet(PetKind.Dog);
                if(VisiblePet(cat)&&(cat.Act==HabitatAct.CatNap||cat.Act==HabitatAct.Doze)){
                    bool passing=VisiblePet(dog)&&dog.Phase==Phase.Move&&(dog.Pos-cat.Pos).Length<69;
                    cat.CatAlert=Pet.Clamp(cat.CatAlert+(passing?.046:-.014),0,1);
                }
                foreach(Pet p in pets){
                    bool stillFalling=p==landingPet&&(p.Job!=Job.Dizzy||now-landingStarted<Pet.DizzyContact*LandingSeconds(p));
                    if(!VisiblePet(p)||HeldOrPressed(p)||stillFalling||IsSpeaking(p)&&p.Job!=Job.Dizzy)continue;
                    if(PetPointerActive&&(p.Job==Job.Tug||p.Job==Job.Chase)){
                        if(p==tugOwner)CancelTug();else p.Stop();
                    }
                    if(overPanel&&(p.Job==Job.Tug||p.Job==Job.Chase)){
                        if(p.Gripping)CancelTug();
                        continue;
                    }
                    ChooseForageSource(p);
                    if(p.Act==HabitatAct.SeekBed&&!p.BedChosen){
                        if(bedScan==null){
                            Rectangle area=Bounds;int seed=choices.Next();
                            Point? saved=p.PreferSavedBed?(Point?)PointToScreen(Point.Round(ToPixel(p.HabitatProp).Point)):null;
                            bedScan=Task.Run(()=>DesktopFind.FindBed(area,saved,seed));
                        }
                        if(bedScan.IsCompleted){
                            var bed=bedScan.Status==TaskStatus.RanToCompletion?bedScan.Result:null;
                            if(bed!=null&&Bounds.Contains(bed.Pixel)){
                                Point pt=PointToClient(bed.Pixel);
                                p.SetBed(ToWorld(new V(pt.X,pt.Y)),(double)bed.IconPixels/magnification,bed.Silhouette);
                            }
                            p.BedChosen=true;p.PreferSavedBed=false;bedScan=null;
                        }else if((p.Target-p.Pos).Length<2)continue;
                    }
                    bool had=p.Carrying;
                    bool gripping=p.Gripping;int steps=p.Steps;bool walking=p.Phase==Phase.Move;
                    bool visitingLeaves=p.Job==Job.SeasonalPlay&&p.PlaySeason==Season.Autumn;
                    int nestVersion=p.NestVersion;
                    p.Update(.01,WorldSize,pointer,false,false,pointerFree&&tugOwner==null);
                    if(gripping&&!p.Gripping&&p==tugOwner)FinishCursorPrank(p);
                    if(p.Phase==Phase.Idle&&commanded.Remove(p))nextNotice=Math.Max(nextNotice,playTime+1.5);
                    if(nestVersion!=p.NestVersion){
                        SaveNest(p);
                        Invalidate(ScaledBox(p.Nest(WorldSize),-35,-26,71,54));
                    }
                    if(!had&&p.Carrying)TryPetCall(p,now);
                    if(soundEnabled){
                        if(!gripping&&p.Gripping)sounds.Play(Cue.Grab,now);
                        else if(visitingLeaves&&p.Job==Job.SeasonReturn)sounds.Play(Cue.Rustle,now);
                        else if(steps!=p.Steps&&walking&&ClientRectangle.Contains(Point.Round(ToPixel(p.Pos).Point)))sounds.Footfall(p,now);
                    }
                    if(had&&!p.Carrying)DropPaperOnScreen(p);
                }acc-=.01;
            }
            foreach(var item in yard.Items)DirtyItem(item.Pos);
            RefreshPlayToy();
            foreach(Pet p in pets){
                if(!VisiblePet(p))continue;SyncPaper(p);
                if(p==tugOwner&&p.Gripping&&!esc&&!overPanel&&!PetPointerActive){
                    PullPointer(p,now);
                } else if(p==tugOwner&&p.Job!=Job.Tug){ReleasePointer();tugOwner=null;}
                Invalidate(LocalBox(p));DirtyMarks(p);
            }
            TickChat(now);
            if(chat.Current==null)TickPetCalls(now);
        }
        protected override void OnPaintBackground(PaintEventArgs e){
            e.Graphics.FillRectangle(Brushes.Magenta,e.ClipRectangle);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(magnification,magnification);
            foreach(var item in yard.Items){
                if(item.InMouth||item.StoredFor!=null&&!VisiblePet(item.StoredFor))continue;
                if(item.Buried){
                    if(item.StoredFor.Kind==PetKind.Dog)
                        g.FillEllipse(Brushes.Sienna,(float)item.Pos.X-5,(float)item.Pos.Y-1,10,3);
                    continue;
                }
                float size=item.Food?(float)(1.22-item.Uses*.19):1.25f;
                V at=item.FoodPosition;
                itemArt.Draw(g,item.Kind,(float)at.X,(float)at.Y,size,(float)(item.Spin*180/Math.PI));
            }

            foreach(Pet p in pets)if(VisiblePet(p)&&p.Kind==PetKind.Crow){
                V center=draggingNest?nestDragCenter:p.Nest(WorldSize);
                if(AllowsSpecial(residentCrow)&&e.ClipRectangle.IntersectsWith(ScaledBox(center,-35,-26,71,54)))
                    paint.DrawNest(g,center,p.Finds);
            }
            foreach(Pet p in pets)if(VisiblePet(p)){
                if(AllowsSpecial(p))paint.DrawHabitat(g,p,WorldSize);
                if(p==placing){
                    double heldFor=clock.Elapsed.TotalSeconds-placementStarted;
                    paint.DrawLifted(g,p,Pet.Ease(Pet.Clamp(heldFor/LiftSeconds,0,1)),heldFor,placementSway);
                    continue;
                }
                if(p==landingPet){
                    double now=clock.Elapsed.TotalSeconds;
                    double landing=Pet.Clamp((now-landingStarted)/LandingSeconds(p),0,1);
                    paint.DrawLifted(g,p,landingLift,now-placementStarted,placementSway,landing);
                    continue;
                }
                DeskItem food=null;
                if(p.Job==Job.Prop)foreach(var item in yard.Items)
                    if(item.Food&&item.Visitor==p){food=item;break;}
                if(food!=null&&!food.Theft&&!food.FleeingWithFood&&p.Kind==PetKind.Dog&&
                   p.Phase==Phase.AtTarget&&(food.InMouth||food.Buried))
                    paint.DrawFoodDig(g,p,food);
                else paint.DrawResident(g,p,WorldSize);
                if(food!=null&&food.InMouth){
                    V at=food.FoodPosition;
                    float size=(float)(.83-.36*food.PuttingDown);
                    itemArt.Draw(g,food.Kind,(float)at.X,(float)at.Y,size,0);
                }
                if(p.Job==Job.Rummage){
                    V lift=p.TwigSpot+(p.Tip-p.TwigSpot)*Pet.Ease((p.Time-1.38)/.26);
                    paint.DrawFind(g,p.Treasure,lift,Math.Cos(p.Head)>=0?1:-1);
                }
                if(p.Job==Job.BringTwig)paint.DrawFind(g,p.Treasure,p.Tip,Math.Cos(p.Head)>=0?1:-1);
                if(p.Job==Job.Weave)paint.DrawNestPlacement(g,p,WorldSize);
                Paper paper;
                if(p.Carrying&&p.MouthCarry&&attached.TryGetValue(p,out paper)){
                    if(paper.HasPicture){
                        if(!paper.Ready)continue;
                        Image photo=paper.Photo;
                        double scale=Math.Min(22.0/photo.Width,16.0/photo.Height);
                        float w=(float)Math.Max(1,photo.Width*scale),h=(float)Math.Max(1,photo.Height*scale);
                        V tip=p.Tip;
                        g.DrawImage(photo,(float)tip.X+(Math.Cos(p.DrawHead)<0?-w:0),(float)tip.Y,w,h);
                    }else paint.HeldPaper(g,p,paper.BackColor);
                }
            }
            if(yard.Pair!=null&&yard.Pair.HasToy)yard.Pair.DrawToy(g,itemArt);
            foreach(var item in yard.Items)if(item.Defender!=null&&item.Touch>0)
                paint.DrawFoodContest(g,item.Pos,item.Touch);
            if(ghost.HasValue)itemArt.Draw(g,ghost.Value,(float)ghostAt.X,(float)ghostAt.Y,1.25f,0);
            DrawChat(g,clock.Elapsed.TotalSeconds,e.ClipRectangle);
        }
        protected override void OnFormClosed(FormClosedEventArgs e){
            CancelGeminiChat();pixelChat.Dispose();
            EndWeatherRequest();EndPlacement();FinishNestDrag();ReleasePointer();if(controls!=null)controls.Dispose();timer.Change(Timeout.Infinite,Timeout.Infinite);if(!smoke)SystemEvents.DisplaySettingsChanged-=DisplayChanged;
            foreach(Paper p in papers.ToArray())p.Close();
            if(shelf!=null)shelf.Dispose();itemArt.Dispose();
            FinishActivities();
            foreach(Pet p in pets)p.ClearNest();
            tray.Visible=false;tray.Dispose();Icon=null;crowIcon.Dispose();menu.Dispose();paint.Dispose();sounds.Dispose();timer.Dispose();base.OnFormClosed(e);
        }
        void CheckPointerAndMenu(){
            OpenMenu(null,Bounds.Location);
            var submenu=(ToolStripMenuItem)menu.Items[0];submenu.ShowDropDown();
            CheckMenuPress(new Point(submenu.DropDown.Left+5,submenu.DropDown.Top+5),MouseButtons.Left);
            if(!menu.Visible)throw new InvalidOperationException("Submenu was treated as outside");
            CheckMenuPress(Point.Empty,MouseButtons.None);
            CheckMenuPress(new Point(menu.Right+4000,menu.Bottom+4000),MouseButtons.Left);
            if(menu.Visible)throw new InvalidOperationException("One outside click failed to dismiss menu");
            var world=WorldSize;var pointer=new V(world.Width*.55,world.Height*.55);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(world.Width*.35,world.Height*.6),325);
                pet.Begin(Job.Tug,world,pointer);double travel=0;Point first=Point.Empty;
                for(int i=0;i<1300&&pet.Phase!=Phase.Idle;i++){
                    pet.Update(.01,world,pointer);
                    if(!pet.Gripping)continue;
                    // Map the same coordinates used by the live Cursor.Position setter.
                    Point raw=PointToScreen(Point.Round(ToPixel(pet.Tip).Point));
                    Point grip=GripScreenPoint(pet);
                    if(grip.X!=(int)Pet.Clamp(raw.X,Left,Right-1)||grip.Y!=(int)Pet.Clamp(raw.Y,Top,Bottom-1))
                        throw new InvalidOperationException("Cursor detached from rendered mouth");
                    if(first==Point.Empty)first=grip;
                    travel=Math.Max(travel,new V(grip.X-first.X,grip.Y-first.Y).Length);
                    pointer=pet.Tip;
                }
                if(travel<160||pet.Gripping)throw new InvalidOperationException("Weak cursor pull "+kind+" "+travel);
                pointer=new V(world.Width*.55,world.Height*.55);
            }
        }
        void CheckFootDamage(){
            var crow=new Pet(PetKind.Crow,new V(110,100),71);
            int oldScale=magnification;
            for(int scale=1;scale<=3;scale++){
                magnification=scale;
                crow.Feet[0].Pos=new V(111,165);
                Rectangle oldBox=LocalBox(crow);
                crow.Feet[0].Pos=new V(90,80);
                Rectangle damage=Rectangle.Union(oldBox,LocalBox(crow));
                using(var frame=new Bitmap(220*scale,200*scale))
                using(var expected=new Bitmap(frame.Width,frame.Height)){
                    using(var g=Graphics.FromImage(frame)){
                        g.Clear(key);g.ScaleTransform(scale,scale);
                        crow.Feet[0].Pos=new V(111,165);paint.Draw(g,crow);
                        crow.Feet[0].Pos=new V(90,80);g.ResetTransform();g.SetClip(damage);
                        OnPaintBackground(new PaintEventArgs(g,damage));g.ScaleTransform(scale,scale);paint.Draw(g,crow);
                    }
                    using(var g=Graphics.FromImage(expected)){g.Clear(key);g.ScaleTransform(scale,scale);paint.Draw(g,crow);}
                    for(int y=65*scale;y<180*scale;y++)for(int x=55*scale;x<170*scale;x++)
                        if(frame.GetPixel(x,y)!=expected.GetPixel(x,y))throw new InvalidOperationException("Foot fragment survived partial redraw");
                }
            }
            magnification=oldScale;
        }
        void CheckDisplayControls(){
            CheckFootDamage();
            ReadDisplay(null,(3<<3)|7);
            if(magnification!=3||visibleMask!=4)throw new InvalidOperationException("Old default did not migrate to crow");
            ReadDisplay(null,(1<<3)|2);
            if(magnification!=1||visibleMask!=2)throw new InvalidOperationException("Old custom cast lost");
            ReadDisplay((3<<4)|12,(2<<3)|7);
            if(magnification!=3||visibleMask!=12)throw new InvalidOperationException("Four-animal preference lost");
            ReadDisplay(40,null,true);
            if(visibleMask!=4)throw new InvalidOperationException("Old dog default was retained");
            ReadDisplay(40,null);
            if(visibleMask!=8)throw new InvalidOperationException("New explicit dog choice was lost");
            ReadDisplay(null,null);
            CheckPointerAndMenu();CheckPlayControls();CheckPickupAndCalls();CheckChatControls();CheckBurrowSwitch();
            foreach(Season season in Enum.GetValues(typeof(Season))){
                var sample=new Pet(PetKind.Rat,new V(110,110),142,()=>season);
                using(var seasonalMenu=new ContextMenuStrip()){
                    sample.OutsideSnow=season==Season.Winter;AddActions(seasonalMenu.Items,sample);
                    ToolStripItem action=null;
                    foreach(ToolStripItem item in seasonalMenu.Items)if(item.Text==Seasons.ActionName(season))action=item;
                    if(action==null)throw new InvalidOperationException("Seasonal action missing");
                    action.PerformClick();
                    if(sample.Job!=Job.SeasonalPlay||sample.PlaySeason!=season)throw new InvalidOperationException("Seasonal action mismatch");
                }
            }
            PopulateMenu(null);
            var cast=(ToolStripMenuItem)menu.Items["cast"];var sizes=(ToolStripMenuItem)menu.Items.Find("sizes",true)[0];
            var pace=(ToolStripMenuItem)menu.Items.Find("pace",true)[0];foreach(int v in new[]{0,2,1}){
                pace.DropDownItems[v].PerformClick();if(activity!=v)throw new InvalidOperationException("Activity menu failed");
            }
            if(magnification!=2||visibleMask!=4)throw new InvalidOperationException("Unexpected display defaults");
            cast.DropDownItems[5].PerformClick();
            if(visibleMask!=2)throw new InvalidOperationException("Solo cat selection failed");
            cast.DropDownItems[6].PerformClick();
            if(visibleMask!=4)throw new InvalidOperationException("Solo crow selection failed");
            Pet crow=pets.Find(p=>p.Kind==PetKind.Crow);
            NoticePointer(crow.Pos+new V(117,0),true);
            NoticePointer(crow.Pos+new V(110,0),true);
            if(crow.Job==Job.Tug)throw new InvalidOperationException("A passing pointer should get a glance, not a bite");
            NoticePointer(crow.Pos+new V(119,0),true);
            if(crow.Job!=Job.Tug||tugOwner!=crow)throw new InvalidOperationException("Repeated teasing failed to start tug");
            CancelTug();
            nextNotice=0;pointerAnchor=null;
            BeginChat(new[]{new ChatLine(PetKind.Crow,"I was going to say something much longer.",surge:true)},clock.Elapsed.TotalSeconds);
            NoticePointer(crow.Pos+new V(40,0),true);
            NoticePointer(crow.Pos+new V(32,0),true);
            if(crow.Job==Job.Tug||tugOwner!=null||!IsSpeaking(crow))
                throw new InvalidOperationException("A nearby pointer must leave an active dialogue intact");
            EndDialoguePlayback();
            NoticePointer(crow.Pos+new V(40,0),true);
            NoticePointer(crow.Pos+new V(32,0),true);
            NoticePointer(crow.Pos+new V(42,0),true);
            if(crow.Job!=Job.Tug||tugOwner!=crow)
                throw new InvalidOperationException("A pet can grab the pointer after dialogue ends");
            grip.Begin(Point.Empty,0);
            CancelUnavailablePointer();
            if(tugOwner!=null||grip.Held||pointerAnchor.HasValue||crow.Job!=Job.Wander||nextNotice>playTime+1)
                throw new InvalidOperationException("Losing access to the pointer must release the tug and allow an early retry");
            options.AllowGrab=false;nextNotice=0;
            BeginChat(new[]{new ChatLine(PetKind.Crow,"The pointer must not interrupt with tug disabled.")},clock.Elapsed.TotalSeconds);
            NoticePointer(crow.Pos+new V(40,0),true);
            NoticePointer(crow.Pos+new V(32,0),true);
            if(crow.Job==Job.Tug||!IsSpeaking(crow))
                throw new InvalidOperationException("Disabled tug must leave the active dialogue intact");
            EndDialoguePlayback();options.AllowGrab=true;tugCooldown=nextNotice=0;pointerAnchor=null;
            for(int target=0;target<16;target++){
                for(int i=0;i<4;i++)if(((target^visibleMask)&(1<<i))!=0)cast.DropDownItems[i].PerformClick();
                if(visibleMask!=target)throw new InvalidOperationException("Cast menu selected wrong pet");
                foreach(Pet p in pets)if((Closest(p.Pos+new V(0,-12))==p)!=VisiblePet(p))
                    throw new InvalidOperationException("Hidden animal still captures input");
            }
            foreach(int scale in new[]{1,3,2}){
                sizes.DropDownItems[scale-1].PerformClick();
                if(magnification!=scale)throw new InvalidOperationException("Scale menu selection failed");
                foreach(Pet p in pets){
                    if((ToWorld(ToPixel(p.Tip))-p.Tip).Length>.0001)throw new InvalidOperationException("Tip scaling failed");
                    if(Closest(ToWorld(ToPixel(p.Pos+new V(0,-12))))!=p)throw new InvalidOperationException("Scaled hit test failed");
                }
                using(Bitmap b=new Bitmap(Width,Height)){DrawToBitmap(b,ClientRectangle);}
            }
            PopulateMenu(null);
            if(!((ToolStripMenuItem)((ToolStripMenuItem)menu.Items[1]).DropDownItems[1]).Checked)
                throw new InvalidOperationException("Scale checkmark missing");
        }
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr window,int message,IntPtr flags,IntPtr point);
        static void MouseMessage(Control control,int message,int flags,Point p){
            SendMessage(control.Handle,message,(IntPtr)flags,(IntPtr)((p.X&65535)|((p.Y&65535)<<16)));
        }
        void CheckCarriedScene(){
            int oldActivity=activity;
            var original=pets.ConvertAll(p=>p.Pos);
            var held=residentCrow;
            Pet rat=ChatPet(PetKind.Rat);
            try{
                visibleMask=15;activity=0;
                for(int i=0;i<pets.Count;i++){
                    var pet=pets[i];pet.Stop();MovePet(pet,new V(90+i*42,100));
                    pet.Head=pet.Body=0;
                    pet.Approach(Job.Wander,pet.Pos+new V(90,0),pet.Pos+new V(90,0),WorldSize);
                    pet.Phase=Phase.Move;
                }
                BeginPlacement(held);
                V inHand=held.Pos;
                double now=clock.Elapsed.TotalSeconds;
                BeginChat(new[]{new ChatLine(held.Kind,"Look here."),new ChatLine(rat.Kind,"I see it.")},now);
                int letters=chat.VisibleLength(now);
                var ages=pets.ConvertAll(p=>p.LifeClock);
                var positions=pets.ConvertAll(p=>p.Pos);
                for(int i=0;i<20;i++){now+=.02;AdvanceScene(now,.02,false);}
                if(!IsSpeaking(held)||chat.VisibleLength(now)<=letters||currentChatBox.IsEmpty||Available(held))
                    throw new InvalidOperationException("Carrying stopped the talking pet or released it to another activity");
                for(int i=0;i<pets.Count;i++)if(pets[i]!=held&&(pets[i].LifeClock-ages[i]<.35||(pets[i].Pos-positions[i]).Length<.1))
                    throw new InvalidOperationException("Carrying froze the other pet: "+pets[i].Kind);
                for(int i=0;i<160&&!IsSpeaking(rat);i++){now+=.02;AdvanceScene(now,.02,false);}
                if(!IsSpeaking(rat)||chat.Previous==null||placing!=held||(held.Pos-inHand).Length>.001)
                    throw new InvalidOperationException("Dialogue did not change speakers during pickup");
            }finally{
                EndPlacement();EndDialoguePlayback();activity=oldActivity;
                for(int i=0;i<pets.Count;i++){pets[i].Stop();MovePet(pets[i],original[i]);}
            }
        }
        void CheckPickupAndCalls(){
            int oldMask=visibleMask;
            bool oldDrag=options.AllowPetDrag,oldGrab=options.AllowGrab;
            double oldNotice=nextNotice;
            var start=new V(115,115);
            try{
                options.AllowPetDrag=true;options.AllowGrab=false;
                foreach(var pet in pets){
                    visibleMask=1<<(int)pet.Kind;V original=pet.Pos;
                    MovePet(pet,start);
                    Point hit=Point.Round(ToPixel(start+new V(0,-12)).Point);
                    Point screen=PointToScreen(hit);
                    OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,hit.X,hit.Y,0));
                    double speechStart=clock.Elapsed.TotalSeconds;
                    BeginChat(new[]{new ChatLine(pet.Kind,"Let me finish this thought before you put me down.")},speechStart);
                    OnMouseCaptureChanged(EventArgs.Empty);
                    PollPetPointer(new Point(screen.X+32,screen.Y-22),true);
                    if(placing!=pet||pet.Pos.X<=start.X)
                        throw new InvalidOperationException("Pickup was lost after mouse capture changed");
                    TickChat(speechStart+.18);
                    using(var bubble=new Bitmap(ClientSize.Width,ClientSize.Height)){
                        using(var canvas=Graphics.FromImage(bubble))DrawChat(canvas,speechStart+.18,ClientRectangle);
                        if(currentChatBox.IsEmpty||bubble.GetPixel(currentChatBox.Left+8,currentChatBox.Top+7).A==0)
                            throw new InvalidOperationException("Dragging a speaker erased its visible bubble");
                    }
                    using(var plain=new Bitmap(256,224))using(var lifted=new Bitmap(256,224)){
                        using(var g=Graphics.FromImage(plain))paint.DrawLifted(g,pet,0,.3,12);
                        using(var g=Graphics.FromImage(lifted))paint.DrawLifted(g,pet,1,.3,12);
                        bool hasVisibleChange=false;
                        for(int y=30;y<150&&!hasVisibleChange;y++)for(int x=65;x<180;x++)
                            if(plain.GetPixel(x,y).ToArgb()!=lifted.GetPixel(x,y).ToArgb()){hasVisibleChange=true;break;}
                        if(!hasVisibleChange)throw new InvalidOperationException("Pickup pose did not render");
                    }
                    PollPetPointer(new Point(screen.X+68,screen.Y+28),false);
                    V drop=start+ToWorld(new V(68,28));
                    if(PetPointerActive||landingPet!=pet||(pet.Pos-drop).Length>.01||pet.Job==Job.Tug||pet.Job==Job.Dizzy)
                        throw new InvalidOperationException("Release did not land at the pointer");
                    TickChat(speechStart+.5);
                    if(!IsSpeaking(pet)||currentChatBox.IsEmpty)throw new InvalidOperationException("Landing skipped the speaker");
                    EndDialoguePlayback();landingPet=null;
                    MovePet(pet,start);
                    OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,hit.X,hit.Y,0));
                    for(int n=0;n<6;n++)PollPetPointer(new Point(screen.X+(n%2==0?36:-36)*magnification,screen.Y),true);
                    PollPetPointer(new Point(screen.X-36*magnification,screen.Y),false);
                    if(landingPet!=pet||pet.Job!=Job.Dizzy||PetPointerActive)
                        throw new InvalidOperationException("Shaking a carried pet did not start the dizzy landing");
                    pet.Stop();landingPet=null;
                    MovePet(pet,original);
                }
                CheckCarriedScene();
                var crow=residentCrow;
                V old=crow.Pos;visibleMask=1<<(int)crow.Kind;
                options.AllowPetDrag=false;
                Point press=Point.Round(ToPixel(old+new V(0,-12)).Point);
                Point first=PointToScreen(press);
                OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,press.X,press.Y,0));
                PollPetPointer(new Point(first.X+44,first.Y),true);
                if(PetPointerActive||(crow.Pos-old).Length>.01)
                    throw new InvalidOperationException("Disabled dragging still moved the pet");
                options.AllowGrab=true;
                OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,press.X,press.Y,0));
                OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,press.X,press.Y,0));
                if(tugOwner!=crow)throw new InvalidOperationException("Cursor grab depended on the drag toggle");
                FinishCursorPrank(crow);commanded.Remove(crow);
                if(crow.Job!=Job.Wander)throw new InvalidOperationException("Unmoved cursor counted as mischief");
                options.AllowPetDrag=true;
                Command(crow,Job.Tug);tugTravel=18;FinishCursorPrank(crow);
                if(crow.Job!=Job.AfterPrank||tugOwner!=null)throw new InvalidOperationException("Missing guilty reaction after release");
                OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,press.X,press.Y,0));
                PollPetPointer(new Point(first.X+44,first.Y),true);
                if(placing!=crow||crow.Job!=Job.Wander)throw new InvalidOperationException("Could not catch a fleeing pet");
                PollPetPointer(new Point(first.X+44,first.Y),false);
                landingPet=null;MovePet(crow,old);commanded.Remove(crow);
                options.AllowPetDrag=false;

                ShowControls(null,Bounds.Location);
                page=2;BuildControls();
                if(controls.Controls.Find("allowPetDrag",true).Length!=1||
                    controls.Controls.Find("allowMouseGrab",true).Length!=1)
                    throw new InvalidOperationException("Missing pointer settings");
                visibleMask=15;
                foreach(var pet in pets){
                    var call=controls.Controls.Find("animalCall"+pet.Kind,true);
                    if(call.Length!=1)throw new InvalidOperationException("Missing animal call switch");
                    var check=(CheckBox)call[0];
                    check.Checked=false;
                    foreach(var other in pets)if(options.CallsEnabled(other.Kind)!=(other!=pet))
                        throw new InvalidOperationException("Animal call switches are not independent");
                    if(TryPetCall(pet,clock.Elapsed.TotalSeconds))
                        throw new InvalidOperationException("Muted animal called");
                    check.Checked=true;
                }
            }finally{
                EndPlacement();landingPet=null;ignoreMouseUp=false;
                CancelTug();commanded.Remove(residentCrow);options.AllowGrab=oldGrab;
                options.AllowPetDrag=oldDrag;visibleMask=oldMask;nextNotice=oldNotice;
                if(controls!=null)controls.Hide();
                page=0;
            }
        }
        void CheckPlayControls(){
            using(var layer=new WinterWeather()){
                layer.Bounds=Bounds;layer.Show();layer.Present(Bounds,0,pets,8,2);
                layer.Present(Bounds,6,pets,8,2);
                if(SendMessage(layer.Handle,0x84,IntPtr.Zero,IntPtr.Zero)!=(IntPtr)(-1))
                    throw new InvalidOperationException("Weather intercepts input");
            }
            ShowShelf(true);
            MouseMessage(shelf,0x201,1,new Point(31,46));MouseMessage(shelf,0x202,0,new Point(31,46));
            if(yard.Items.Count!=0)throw new InvalidOperationException("Clicking shelf must not leave an item underneath");
            for(int i=0;i<8;i++){
                shelf.ClientSize=i<4?new Size(220,148):new Size(339,200);PlaceShelf();
                Point to=shelf.PointToClient(PointToScreen(new Point(134+i*6,190)));
                Rectangle cell=shelf.Cell(i);
                MouseMessage(shelf,0x201,1,new Point(cell.Right-5,cell.Bottom-4));
                MouseMessage(shelf,0x200,1,to);
                if(!ghost.HasValue)throw new InvalidOperationException("Shelf drag preview missing");
                MouseMessage(shelf,0x202,0,to);
                if(ghost.HasValue||yard.Items.Count!=i+1||yard.Items[i].Kind!=(ItemKind)i)
                    throw new InvalidOperationException("Shelf drop failed");
            }
            var lastItem=yard.Items[7];var at=Point.Round(ToPixel(lastItem.Pos).Point);
            MouseMessage(this,0x201,1,at);MouseMessage(this,0x200,1,new Point(280,205));MouseMessage(this,0x202,0,new Point(280,205));
            if((lastItem.Pos-ToWorld(new V(280,205))).Length>1||dragging!=null)throw new InvalidOperationException("Desktop item drag failed");
            shelf.Close();if(shelfWanted||shelf.Visible)throw new InvalidOperationException("Shelf hide failed");
            ShowShelf(true);ShowShelf(false);yard.ClearItems();
            using(var d=new OptionsDialog(options))d.Apply(options);
            if(options.First!=20||options.Min!=20||options.Max!=40||options.RandomGrab)throw new InvalidOperationException("Options round trip failed");
            options.AllowGrab=false;Command(pets[0],Job.Tug);
            if(pets[0].Job==Job.Tug)throw new InvalidOperationException("Grab disabled");options.AllowGrab=true;
            Color tint=Color.FromArgb(70,139,90);options.UseColors=true;options.Colors[3]=tint;paint.SetPalette(options);
            bool found=false;using(Bitmap b=paint.Postcard(PetKind.Cat)){
                for(int y=0;y<b.Height&&!found;y++)for(int x=0;x<b.Width;x++)if(b.GetPixel(x,y).ToArgb()==tint.ToArgb()){found=true;break;}
            }
            if(!found)throw new InvalidOperationException("Custom body color missing from renderer");
            options.UseColors=false;paint.SetPalette(options);
            double wasDue=nextAntic;playTime=0;nextAntic=20;ChooseActivity(new V(92,90),false);
            if(yard.Pair!=null||pets.Exists(p=>p.Job!=Job.Wander))throw new InvalidOperationException("First wander interrupted");
            playTime=20;ChooseActivity(new V(92,90),false);
            if(yard.Pair==null&&automaticPet==null)throw new InvalidOperationException("No activity at first deadline");
            yard.EndPair();foreach(Pet p in pets)p.Stop();
            ChooseActivity(new V(92,90),false);
            if(nextAntic<40||nextAntic>60)throw new InvalidOperationException("Rest after activity outside configured bounds");
            playTime=0;firstActivity=true;nextAntic=wasDue;
        }
        int smokePhase,smokeDeliveries;bool displayChecked;
        Point initialPaperPosition;
        bool paperMoved;
        void SmokeTick(){
            if(!displayChecked){CheckDisplayControls();displayChecked=true;}
            Pet p=pets[0];
            if(smokePhase==0){
                p.Begin(Job.Fetch,WorldSize,new V(100,120));p.Picture=smokeDeliveries==1;p.MouthCarry=smokeDeliveries==2;
                smokePhase=1;paperMoved=false;
            }
            for(int i=0;i<12;i++){
                p.Update(.01,WorldSize,new V(100,120));
                if(!p.Carrying&&attached.ContainsKey(p))DropPaperOnScreen(p);
                SyncPaper(p);
            }
            if(p.Carrying&&papers.Count==1&&papers[0].Ready){
                if(papers[0].Visible==p.MouthCarry)throw new InvalidOperationException("Wrong paper carry style");
                if(smokePhase==1){initialPaperPosition=papers[0].Location;smokePhase=2;}
                if(Math.Abs(papers[0].Left-initialPaperPosition.X)>30)paperMoved=true;
            }
            if(p.NotesDelivered>smokeDeliveries){
                if(smokePhase!=2||!paperMoved||attached.ContainsKey(p)||papers.Count!=1||!papers[0].Visible)
                    throw new InvalidOperationException("Paper window delivery failed");
                if(papers[0].Text!=(smokeDeliveries==1?"桌宠小画":"桌宠便签"))throw new InvalidOperationException("Wrong paper content");
                if(smokeDeliveries==0&&papers[0].Controls[0].Controls[0].Text!="便签测试")throw new InvalidOperationException("Wrong custom note");
                if(smokeDeliveries==1&&(papers[0].Padding!=Padding.Empty||papers[0].Controls.Count!=0
                    ||papers[0].Width!=papers[0].Height))throw new InvalidOperationException("Photo geometry "+papers[0].Size+" client="+papers[0].ClientSize+" pixels="+papers[0].Photo.Size+" padding="+papers[0].Padding+" controls="+papers[0].Controls.Count);
                if(smokeDeliveries==1&&!papers[0].Animated)
                    throw new InvalidOperationException("Delivered window did not load the test GIF");
                using(Bitmap b=new Bitmap(Width,Height))DrawToBitmap(b,ClientRectangle);
                if(smokeDeliveries==2){
                    Paper same=papers[0];Pet carrier=pets.Find(pet=>VisiblePet(pet)&&pet.Job==Job.Wander);
                    if(carrier==null)throw new InvalidOperationException("No pet available to move paper");
                    MoveDroppedPaper(same);bool lifted=false;
                    for(int t=0;t<2500&&attached.ContainsKey(carrier);t++){
                        bool carried=carrier.Carrying;carrier.Update(.01,WorldSize,carrier.Pos,false,false);
                        if(carried&&!carrier.Carrying)DropPaperOnScreen(carrier);SyncPaper(carrier);
                        lifted|=carrier.Carrying&&!same.Visible;
                    }
                    if(!lifted||attached.ContainsKey(carrier)||!same.Visible||papers.Count!=1)
                            throw new InvalidOperationException("Redelivery did not use the same sticky");
                        V stand=residentCrow.Pos;
                        same.Location=PointToScreen(Point.Round(ToPixel(stand).Point));
                        if(TryPaperPrank(residentCrow,same.Location,false)||TryPaperPrank(residentCrow,Point.Empty,true))
                            throw new InvalidOperationException("Took a paper from under the user's hand");
                        if(!TryPaperPrank(residentCrow,new Point(int.MinValue,int.MinValue),false)||
                            !same.MovedByPet||attached[residentCrow]!=same)
                            throw new InvalidOperationException("Nearby crow did not relocate the existing paper");
                        DropPaperOnScreen(residentCrow);residentCrow.Stop();
                        nextPaperPrank=0;
                        if(TryPaperPrank(residentCrow,new Point(int.MinValue,int.MinValue),false))
                            throw new InvalidOperationException("The same paper was stolen repeatedly");
                }
                papers[0].Close();smokeDeliveries++;smokePhase=0;
                if(smokeDeliveries==3)Close();
                return;
            }
            if(clock.Elapsed.TotalSeconds>20)throw new TimeoutException("Desktop smoke timeout");
        }
    }
    static class Program {
        [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
        [STAThread]static int Main(string[] args){
            SetProcessDPIAware();bool smoke=Array.IndexOf(args,"--smoke")>=0;
            if(Array.IndexOf(args,"--check")>=0){Checks.Run();return 0;}
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var mutex=new Mutex(false,smoke?"DesktopTrio-Smoke":"DesktopTrio-Play")){
                bool held;try{held=mutex.WaitOne(0);}catch(AbandonedMutexException){held=true;}
                if(!held)return 0;
                string testFolder=null;
                try{
                    if(smoke){
                        testFolder=Checks.NewTestFolder();
                        Directory.CreateDirectory(Desktop.PhotosPath(testFolder));
                        Directory.CreateDirectory(Path.GetDirectoryName(Desktop.TipsFile(testFolder)));
                        Checks.WriteGif(Desktop.PhotosPath(testFolder));
                        File.WriteAllText(Desktop.TipsFile(testFolder),"便签测试");
                    }
                    using(var desk=new Desktop(smoke,testFolder))Application.Run(desk);
                } finally{
                    if(testFolder!=null){
                        string photos=Desktop.PhotosPath(testFolder),tipFile=Desktop.TipsFile(testFolder);
                        File.Delete(Path.Combine(photos,"animation.gif"));File.Delete(tipFile);
                        Directory.Delete(photos);Directory.Delete(Path.GetDirectoryName(tipFile));Directory.Delete(testFolder);
                    }
                    mutex.ReleaseMutex();
                }
            }return 0;
        }
    }
}
