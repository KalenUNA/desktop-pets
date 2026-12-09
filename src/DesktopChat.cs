using System.Linq;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeskTrio {
    sealed partial class Desktop {
        readonly ChatPlayback chat=new ChatPlayback();
        readonly PixelChat pixelChat=new PixelChat();
        ChatLine speakingLine;
        int[] voicePoints;
        int nextVoicePoint;
        Rectangle chatDamage;
        CancellationTokenSource geminiCancel;
        Task<int> geminiRequest;
        ConcurrentQueue<ChatLine> geminiLines;
        bool chatEnglish,geminiEnglish,geminiStarted;
        string geminiStatus;
        Label geminiHint;
        string observingKey;
        ScreenDialogueWindow observedWindow,captureWindow,lastCapturedWindow;
        Task<ScreenDialogueFrame> capture;
        ScreenDialogueFrame lastScreenFrame,lastSentFrame;
        double nextScreenPoll,nextCapture,windowSince,nextRequest,nextScreenComment,lastFrameAt;
        bool openingPending;
        int nextLead;
        Pet commentGlance;
        V glanceTarget;
        double glanceUntil;


        void ChatSettings(TableLayoutPanel grid){
            Heading(grid,L("AI 对白","AI dialogue"));
            bool hasSavedKey=GeminiKey.Saved(GeminiKeyPath).Length>0;
            var key=TextButton(hasSavedKey?L("API 密钥 · 已保存","API key · saved"):
                L("输入 API 密钥…","Enter API key…"),"geminiApiKey",ManageGeminiKey);
            AddCommand(grid,key);
            var observe=SettingCheck(grid,"geminiObserve",L("AI 桌面评论","AI desktop commentary"),
                options.GeminiObserve&&hasSavedKey,
                L("启用后，Gemini 会分析前台窗口的缩小画面","When enabled, Gemini analyzes reduced images of the foreground window"),enabled=>{
                    options.GeminiObserve=enabled;
                    observingKey=null;
                    nextRequest=0;
                    ResetScreenDialogue();
                    SetGeminiStatus(null);
                    if(!smoke)options.Save(Preferences);
                });
            observe.Enabled=hasSavedKey||smoke;
            var help=new Label{Text=L("开启后，Gemini 会分析前台窗口的缩小画面。",
                "When enabled, Gemini analyzes reduced images of the foreground window."),
                AutoSize=true,Dock=DockStyle.Fill,Margin=new Padding(2,0,12,6)};
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(help,0,grid.RowCount++);

            SettingCheck(grid,"petChatVoice",L("对白语音","Dialogue voice"),options.ChatVoice,
                L("按台词播放动物音节。关闭后仍显示文字。","Play animal syllables based on the line. Text stays visible when muted."),enabled=>{
                    options.ChatVoice=enabled;
                    if(!enabled)StopChatVoice();
                    if(!smoke)options.Save(Preferences);
                });

            var row=EvenColumns(2);
            row.Height=Math.Max(37,controls.Font.Height+18);
            row.ColumnStyles[0].Width=61;row.ColumnStyles[1].Width=39;
            string title=L("评论频率","Comment frequency");
            row.Controls.Add(new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill},0,0);
            var frequency=new ComboBox{Name="chatFrequency",AccessibleName=title,DropDownStyle=ComboBoxStyle.DropDownList,
                Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,11,0)};
            frequency.Items.AddRange(new object[]{L("低","Low"),L("中","Medium"),L("高","High")});
            frequency.SelectedIndex=(int)options.Frequency;
            frequency.SelectedIndexChanged+=(s,e)=>{
                options.Frequency=(ChatFrequency)frequency.SelectedIndex;
                nextScreenComment=clock.Elapsed.TotalSeconds+ChatPlayback.Cooldown(options.Frequency,.35);
                if(!smoke)options.Save(Preferences);
            };
            row.Controls.Add(frequency,1,0);AddCommand(grid,row);

            var hold=EvenColumns(2);
            hold.Height=Math.Max(37,controls.Font.Height+18);
            hold.Controls.Add(new Label{Text=L("说完后停留（秒）","Hold after typing (sec)"),
                TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill},0,0);
            var duration=new NumericUpDown{Name="chatHoldSeconds",Minimum=2,Maximum=12,Value=options.ChatHoldSeconds,
                Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,11,0)};
            duration.ValueChanged+=(s,e)=>{
                chat.HoldSeconds=options.ChatHoldSeconds=(int)duration.Value;
                if(!smoke)options.Save(Preferences);
            };
            hold.Controls.Add(duration,1,0);AddCommand(grid,hold);

            geminiHint=new Label{Text=geminiStatus??"",AutoSize=true,Dock=DockStyle.Fill,Visible=geminiStatus!=null};
            AddCommand(grid,geminiHint);
        }

        const string GeminiKeyPath=@"Software\DesktopTrio";

        void ManageGeminiKey(){
            using(var dialog=new GeminiKeyDialog(GeminiKey.Saved(GeminiKeyPath).Length>0)){
                if(dialog.ShowDialog(controls)!=DialogResult.OK)return;
                try{
                    GeminiKey.Save(GeminiKeyPath,dialog.Value);
                    if(dialog.Value.Length==0){
                        options.GeminiObserve=false;
                        options.Save(Preferences);
                    }
                    observingKey=null;
                    nextRequest=0;
                    ResetScreenDialogue();
                    geminiStatus=dialog.Value.Length==0?L("已删除此电脑保存的密钥。","Removed the key saved on this computer."):
                        L("API 密钥已保存在此电脑。","API key saved on this computer.");
                }catch(Exception error){
                    if(!(error is System.Security.Cryptography.CryptographicException||error is System.Security.SecurityException
                        ||error is UnauthorizedAccessException||error is IOException))throw;
                    geminiStatus=L("无法更新本机的 API 密钥。","Could not update the saved API key.");
                }
            }
            BuildControls();
        }

        void ResetScreenDialogue(bool finishVisibleTurn=false){
            observedWindow=null;lastScreenFrame=null;lastSentFrame=null;openingPending=false;commentGlance=null;
            if(finishVisibleTurn)CancelGeminiChat(false);
            else EndDialoguePlayback();
        }

        void EndDialoguePlayback(){
            CancelGeminiChat();
            chat.Clear();PlantSpeaker();StopChatVoice();ClearChatDamage();
        }

        void ObserveGemini(double now){
            if(!options.GeminiObserve||smoke||tugOwner!=null)return;
            if(observingKey==null){
                observingKey=GeminiKey.ForRequest(GeminiKeyPath);
                if(observingKey.Length==0)SetGeminiStatus(L("先输入 API 密钥。","Enter an API key first."));
            }
            if(observingKey.Length==0)return;

            if(now>=nextScreenPoll){
                nextScreenPoll=now+.7;
                var current=ScreenDialogueWindow.Current();
                if(current==null){
                    if(observedWindow!=null&&!PetPointerActive)ResetScreenDialogue(true);
                }else if(!current.SameWindow(observedWindow)){
                    ResetScreenDialogue(true);
                    observedWindow=current;windowSince=now;nextCapture=now;
                    openingPending=true;
                }else if(!current.SameContent(observedWindow)){
                    lastScreenFrame=null;lastSentFrame=null;nextCapture=now;commentGlance=null;
                    CancelGeminiChat(false);
                    observedWindow=current;
                }
            }

            if(capture!=null&&capture.IsCompleted){
                var frame=capture.GetAwaiter().GetResult();
                capture=null;
                if(frame!=null&&captureWindow.SameContent(observedWindow)&&captureWindow.StillActive()){
                    var previous=now-lastFrameAt<=7&&captureWindow.SameContent(lastCapturedWindow)?lastScreenFrame:null;
                    lastCapturedWindow=captureWindow;
                    lastScreenFrame=frame;lastFrameAt=now;
                    bool ready=geminiRequest==null&&chat.Current==null&&now>=nextRequest;
                    bool changed=now>=nextScreenComment&&frame.ChangedFrom(lastSentFrame);
                    if(ready&&(openingPending||changed))StartScreenDialogue(captureWindow,previous,frame,now);
                }
            }
            if(observedWindow==null||capture!=null||geminiRequest!=null||chat.Current!=null||now<nextCapture
                ||now-windowSince<.8||now<nextRequest)return;
            if(!openingPending&&now+2<nextScreenComment)return;
            if(!pets.Exists(p=>CanChat(p.Kind,true)))return;
            nextCapture=now+2.2;
            var target=observedWindow;
            var reusable=target.SameContent(lastCapturedWindow)?lastScreenFrame:null;
            captureWindow=target;
            capture=Task.Run(()=>{
                try{return target.Capture(reusable);}
                catch(System.Runtime.InteropServices.ExternalException){return null;}
                catch(ArgumentException){return null;}
                catch(InvalidOperationException){return null;}
            });
        }

        void StartScreenDialogue(ScreenDialogueWindow target,ScreenDialogueFrame previous,ScreenDialogueFrame frame,double now){
            var cast=new System.Collections.Generic.List<PetKind>();
            for(int i=0;i<4;i++){
                var kind=(PetKind)((nextLead+i)%4);
                if(CanChat(kind,true))cast.Add(kind);
            }
            if(cast.Count==0)return;
            nextLead=((int)cast[0]+1)%4;
            bool opening=openingPending;
            openingPending=false;lastSentFrame=frame;
            nextRequest=now+8;
            nextScreenComment=now+ChatPlayback.Cooldown(options.Frequency,.35);
            string[] frames=opening||previous==null||!frame.ChangedFrom(previous)
                ?new[]{frame.Image}:new[]{previous.Image,frame.Image};
            string context=target.App+(frame.RecentInput?"; recent mouse or keyboard activity.":".");
            string key=observingKey;
            var speakers=cast.ToArray();
            pendingCast=0;
            foreach(var speaker in speakers)pendingCast|=1<<(int)speaker;
            geminiStarted=false;
            Point center;
            if(target.TryCenter(out center)){
                Point local=PointToClient(center);
                commentGlance=ChatPet(speakers[0]);glanceTarget=ToWorld(new V(local.X,local.Y));
                glanceUntil=now+GeminiChat.FirstLineTimeout/1000.0;
            }
            var elapsed=Stopwatch.StartNew();
            var deadline=new CancellationTokenSource(GeminiChat.FirstLineTimeout);
            geminiCancel=deadline;
            CancellationToken token=deadline.Token;
            bool english=Lang.English;geminiEnglish=english;
            var queue=new ConcurrentQueue<ChatLine>();
            geminiLines=queue;
            SetGeminiStatus(L("正在等待 Gemini…","Waiting for Gemini…"));
            geminiRequest=Task.Run(()=>{
                if(!target.StillActive())return 0;
                bool hasFirstLine=false;
                return GeminiChat.Request(key,frames,context,speakers,english,opening,line=>{
                    if(!hasFirstLine){
                        if(!GeminiChat.ContinueAfterFirstLine(deadline,elapsed.ElapsedMilliseconds))return;
                        hasFirstLine=true;
                    }
                    if(!token.IsCancellationRequested)queue.Enqueue(line);
                },token);
            });
        }

        int pendingCast;
        bool WaitingToSpeak(Pet pet){
            return (pendingCast&(1<<(int)pet.Kind))!=0||chat.HasQueuedTurn(pet.Kind);
        }

        void CancelGeminiChat(bool clearPlayback=true){
            pendingCast=0;
            if(geminiCancel==null)return;
            geminiCancel.Cancel();
            if(clearPlayback&&geminiStarted){chat.Clear();StopChatVoice();}
        }

        void CheckGeminiChat(double now){
            if(geminiRequest==null)return;
            if(geminiEnglish!=Lang.English)CancelGeminiChat();
            if(!geminiCancel.IsCancellationRequested){
                ChatLine line;
                while(geminiLines.TryDequeue(out line)){
                    if(!CanChat(line.Speaker,true))continue;
                    if(!geminiStarted){
                        commentGlance=null;
                        BeginChat(new[]{line},now);
                        geminiStarted=true;
                    }else chat.Append(line,now);
                }
            }
            if(!geminiRequest.IsCompleted||!geminiLines.IsEmpty&&!geminiCancel.IsCancellationRequested)return;
            var request=geminiRequest;geminiRequest=null;geminiLines=null;commentGlance=null;pendingCast=0;
            var cancel=geminiCancel;geminiCancel=null;
            try{
                if(cancel.IsCancellationRequested){
                    if(request.IsFaulted){var ignored=request.Exception;}
                    geminiStatus=geminiStarted||observedWindow==null?null:
                        L("这次首句超过三秒，已跳过。","The first line missed the three-second window.");
                }else{
                    request.GetAwaiter().GetResult();
                    geminiStatus=geminiStarted?null:L("这一组画面没有可播放的对白。","No playable dialogue for these frames.");
                }
            }catch(WebException error){
                int status=0;
                using(var response=error.Response as HttpWebResponse){if(response!=null)status=(int)response.StatusCode;}
                double backoff=(status==502||status==503)?18:60;
                nextRequest=Math.Max(nextRequest,now+backoff);
                geminiStatus=status==400||status==401||status==403?L("检查 API 密钥和项目权限。","Check your API key and project access."):
                    status==429?L("Gemini 请求受限，请检查项目额度。","Gemini rate limit reached. Check project limits."):
                    (status==502||status==503)?L("Gemini 暂时忙，请稍等。","Gemini is temporarily busy."):
                    L("Gemini 请求失败","Gemini request failed")+(status==0?".":" ("+status+").");
            }catch(Exception){
                geminiStatus=L("Gemini 未返回完整对白。","Gemini did not return complete dialogue.");
            }finally{cancel.Dispose();}
            SetGeminiStatus(options.GeminiObserve?geminiStatus:null);
        }

        void SetGeminiStatus(string value){
            geminiStatus=value;
            if(geminiHint==null||geminiHint.IsDisposed)return;
            geminiHint.Text=value??"";
            geminiHint.Visible=value!=null;
        }

        Pet ChatPet(PetKind kind){return pets.Find(p=>p.Kind==kind);}
        bool CanChat(PetKind kind,bool awake){
            Pet p=ChatPet(kind);
            return p!=null&&VisiblePet(p)&&(p.Job!=Job.Dizzy||IsSpeaking(p))&&(p!=landingPet||IsSpeaking(p)||chat.HasQueuedTurn(kind))&&!p.Directed&&p.Job!=Job.Tug&&p.Job!=Job.AfterPrank&&!p.Gripping&&!p.Carrying
                &&(p.Act!=HabitatAct.RestInside&&p.Act!=HabitatAct.EnterHole&&p.Act!=HabitatAct.LeaveHole)
                &&(!awake||p.Act!=HabitatAct.CatNap&&p.Act!=HabitatAct.NestRest&&p.Act!=HabitatAct.Doze)
                &&ClientRectangle.Contains(Point.Round(ToPixel(p.Pos).Point));
        }

        Pet stoppedSpeaker;
        double restingHead,restingLean;
        bool IsSpeaking(Pet pet){return chat.Current!=null&&chat.Current.Speaker==pet.Kind;}
        void PlantSpeaker(){
            Pet speaker=chat.Current==null?null:ChatPet(chat.Current.Speaker);
            if(stoppedSpeaker==speaker)return;
            if(stoppedSpeaker!=null){
                stoppedSpeaker.Head=restingHead;stoppedSpeaker.Lean=restingLean;
            }
            stoppedSpeaker=speaker;
            if(speaker==null)return;
            restingHead=speaker.Head;restingLean=speaker.Lean;
            speaker.PlayHop=0;
            foreach(var foot in speaker.Feet){
                foot.Origin=foot.Pos;foot.Age=-1;foot.Lift=0;
            }
        }

        void BeginChat(ChatLine[] lines,double now){
            if(!Lang.English&&options.ChatVoice)HanSpeech.WarmUp();
            chat.HoldSeconds=options.ChatHoldSeconds;
            chat.Play(lines,now);chatEnglish=Lang.English;PlantSpeaker();
        }

        void TickChat(double now){
            if(!options.GeminiObserve&&geminiRequest==null&&chat.Current==null&&commentGlance==null)return;
            ObserveGemini(now);
            CheckGeminiChat(now);
            ChatLine beforeTick=chat.Current;
            if(beforeTick!=null){
                if(chatEnglish!=Lang.English)chat.Clear();
                else chat.Tick(now,kind=>CanChat(kind,true),geminiCancel!=null&&!geminiCancel.IsCancellationRequested);
            }
            if(chat.Popped&&chat.Current!=beforeTick&&!currentChatBox.IsEmpty){
                popBox=currentChatBox;
                popAt=now;
            }
            PlantSpeaker();
            if(stoppedSpeaker!=null&&stoppedSpeaker.Kind==PetKind.Crow){
                int letters=chat.VisibleLength(now);
                double beat=letters<chat.Current.Text.Length?Math.Sin(letters*.73):0;
                stoppedSpeaker.Head=restingHead+.34*beat;
                stoppedSpeaker.Lean=beat>.22?1:0;
            }
            PetKind? interrupted=chat.InterruptedSpeaker;
            if(interrupted.HasValue&&chat.Age(now)<.65){
                var listener=ChatPet(interrupted.Value);
                var speaker=ChatPet(chat.Current.Speaker);
                if(listener.Job==Job.Wander&&CanChat(listener.Kind,true)){
                    V direction=speaker.Pos-listener.Pos;
                    if(direction.Length>1&&chat.Age(now)>.19){
                        listener.Head=Math.Atan2(direction.Y/Pet.K,direction.X);
                        listener.Lean=1;
                    }
                }
            }
            if(commentGlance!=null){
                if(now>=glanceUntil||!CanChat(commentGlance.Kind,true))commentGlance=null;
                else {
                    V direction=glanceTarget-commentGlance.Pos;
                    if(direction.Length>5){
                        double aim=Math.Atan2(direction.Y/Pet.K,direction.X);
                        commentGlance.Head+=Pet.Clamp(Pet.Wrap(aim-commentGlance.Head),-.22,.22);
                    }
                }
            }
            TickChatVoice(now);
            RefreshChatDamage(now);
        }

        Rectangle currentChatBox,previousChatBox,popBox;
        double popAt;
        const double ChatPopSeconds=.23;
        string drawnChatText,drawnPreviousText;
        int currentChatTail,previousChatTail;
        PetKind drawnSpeaker,drawnPreviousSpeaker;

        void ClearChatDamage(){
            if(!chatDamage.IsEmpty)Invalidate(chatDamage);
            chatDamage=currentChatBox=previousChatBox=popBox=Rectangle.Empty;
            drawnChatText=drawnPreviousText=null;
        }

        Rectangle BubbleBox(PetKind speaker,string shown,string full,bool old){
            Point at=Point.Round(ToPixel(ChatPet(speaker).Pos).Point);
            // Both bubbles use the same width limit throughout a turn. Placement can change independently.
            int width=Math.Min(500,Math.Max(220,ClientSize.Width*39/100));
            int widest=(ClientSize.Width-28)/2;
            Size size=pixelChat.SizeFor(shown,Math.Max(40,Math.Min(width,widest)),Math.Max(44,ClientSize.Height-20),old,full);
            int x=Math.Max(6,Math.Min(at.X-size.Width/2,ClientSize.Width-size.Width-6));
            int rise=ChatPet(speaker)==placing?24:0;
            int y=at.Y-(27+rise)*magnification-size.Height;
            if(y<5)y=Math.Min(Math.Max(5,ClientSize.Height-size.Height-8),at.Y+12);
            return new Rectangle(x,y,size.Width,size.Height);
        }

        Rectangle ArrangePrevious(ref Rectangle current){
            if(chat.Previous==null||!VisiblePet(ChatPet(chat.Previous.Speaker)))return Rectangle.Empty;
            Rectangle previous=BubbleBox(chat.Previous.Speaker,chat.PreviousText,chat.PreviousText,true);
            Rectangle clearance=current;clearance.Inflate(4,9);
            if(!clearance.IntersectsWith(previous))return previous;
            int above=clearance.Top-previous.Height-4;
            int below=clearance.Bottom+4;
            if(above>=5)previous.Y=above;
            else if(below+previous.Height<=ClientSize.Height-7)previous.Y=below;
            else if(clearance.Left-previous.Width-4>=6)previous.X=clearance.Left-previous.Width-4;
            else if(clearance.Right+previous.Width+4<=ClientSize.Width-6)previous.X=clearance.Right+4;
            else{
                int middle=ClientSize.Width/2;
                bool previousLeft=ChatPet(chat.Previous.Speaker).Pos.X<=ChatPet(chat.Current.Speaker).Pos.X;
                int previousMin=previousLeft?6:middle+6,previousMax=previousLeft?middle-6:ClientSize.Width-6;
                int currentMin=previousLeft?middle+6:6,currentMax=previousLeft?ClientSize.Width-6:middle-6;
                previous.X=Math.Max(previousMin,Math.Min(previous.X,previousMax-previous.Width));
                current.X=Math.Max(currentMin,Math.Min(current.X,currentMax-current.Width));
            }
            return previous;
        }

        int BubbleTail(PetKind speaker,Rectangle box){
            Point at=Point.Round(ToPixel(ChatPet(speaker).Pos).Point);
            return box.Bottom<at.Y&&at.X>=box.Left&&at.X<box.Right?at.X-box.Left:int.MinValue;
        }

        Rectangle ChatPopDamage(){
            if(popBox.IsEmpty)return Rectangle.Empty;
            Rectangle box=popBox;box.Inflate(16,16);return box;
        }

        void RefreshChatDamage(double now){
            if(chat.Current==null){ClearChatDamage();return;}
            bool wasPopping=!popBox.IsEmpty;
            if(now-popAt>=ChatPopSeconds)popBox=Rectangle.Empty;
            string shown=chat.ShownText(now);
            PetKind speaker=chat.Current.Speaker;
            Rectangle current=BubbleBox(speaker,shown,chat.FullText,false);
            Rectangle previous=ArrangePrevious(ref current);
            PetKind prior=previous.IsEmpty?speaker:chat.Previous.Speaker;
            int tail=BubbleTail(speaker,current);
            int oldTail=previous.IsEmpty||prior==speaker?int.MinValue:BubbleTail(prior,previous);
            string oldText=previous.IsEmpty?null:chat.PreviousText;
            if(!wasPopping&&current==currentChatBox&&previous==previousChatBox
                &&tail==currentChatTail&&oldTail==previousChatTail&&shown==drawnChatText&&oldText==drawnPreviousText
                &&speaker==drawnSpeaker&&prior==drawnPreviousSpeaker)return;
            if(!chatDamage.IsEmpty)Invalidate(chatDamage);
            chatDamage=previous.IsEmpty?current:Rectangle.Union(current,previous);
            if(!popBox.IsEmpty)chatDamage=Rectangle.Union(chatDamage,ChatPopDamage());
            chatDamage.Inflate(2,8);
            Invalidate(chatDamage);
            currentChatBox=current;previousChatBox=previous;
            drawnChatText=shown;drawnPreviousText=oldText;
            currentChatTail=tail;previousChatTail=oldTail;
            drawnSpeaker=speaker;drawnPreviousSpeaker=prior;
        }


        void DrawChatPop(Graphics g,double now){
            if(popBox.IsEmpty)return;
            double travel=Pet.Clamp((now-popAt)/ChatPopSeconds,0,1);
            int offset=4+(int)(10*travel);
            int size=2+(int)(4*(1-travel));
            using(var ink=new SolidBrush(Color.FromArgb((int)(225*(1-travel)),208,190,134))){
                for(int i=1;i<4;i++){
                    int x=popBox.Left+i*popBox.Width/4,y=popBox.Top+i*popBox.Height/4;
                    g.FillRectangle(ink,x,popBox.Top-offset,size,size);
                    g.FillRectangle(ink,x,popBox.Bottom+offset,size,size);
                    g.FillRectangle(ink,popBox.Left-offset,y,size,size);
                    g.FillRectangle(ink,popBox.Right+offset,y,size,size);
                }
            }
        }

        void DrawChat(Graphics g,double now,Rectangle clip){
            if(chat.Current==null||currentChatBox.IsEmpty||paused||editing)return;
            if(!chatDamage.IntersectsWith(clip))return;
            var state=g.Save();
            g.ResetTransform();
            DrawChatPop(g,now);
            if(!previousChatBox.IsEmpty)
                pixelChat.Draw(g,previousChatBox,drawnPreviousSpeaker,true,previousChatTail);
            pixelChat.Draw(g,currentChatBox,drawnSpeaker,false,currentChatTail);
            g.Restore(state);
        }


        void StopChatVoice(){
            if(speakingLine==null)return;
            speakingLine=null;
            voicePoints=null;
            nextVoicePoint=0;
            sounds.StopSpeaking();
        }

        void TickChatVoice(double now){
            if(!options.ChatVoice||chat.Current==null){StopChatVoice();return;}
            if(speakingLine!=chat.Current){
                StopChatVoice();
                speakingLine=chat.Current;
                voicePoints=PetSpeech.Plan(speakingLine.Speaker,speakingLine.Text);
            }
            int end=chat.VisibleLength(now),due=-1;
            while(nextVoicePoint<voicePoints.Length&&voicePoints[nextVoicePoint]<end)
                due=voicePoints[nextVoicePoint++];
            // Drop stale accents if the app was paused or multiple letters appeared in a tick.
            if(due>=0&&end-due<=2)sounds.Speak(speakingLine.Speaker,speakingLine.Text,due,now);
        }

        void CheckChatControls(){
            int oldMask=visibleMask;
            ShowControls(null,Bounds.Location);
            try{
                page=2;BuildControls();
                foreach(var name in new[]{"geminiObserve","geminiApiKey","petChatVoice","chatHoldSeconds","chatFrequency",
                    "allowPetDrag","allowMouseGrab","animalCallCrow","animalCallDog","animalCallCat","animalCallRat"})
                    if(controls.Controls.Find(name,true).Length!=1)throw new InvalidOperationException("Missing setting: "+name);
                foreach(var name in new[]{"geminiChatTest","chatPreview","petChatEnabled"})
                    if(controls.Controls.Find(name,true).Length!=0)throw new InvalidOperationException("Unexpected extra chat control");
                var observe=(CheckBox)controls.Controls.Find("geminiObserve",true)[0];
                if(observe.Checked||options.GeminiObserve)throw new InvalidOperationException("Observation must be off by default");
                observe.Checked=true;
                ObserveGemini(100);
                if(!options.GeminiObserve||capture!=null||geminiRequest!=null)
                    throw new InvalidOperationException("Isolated UI smoke must never capture or call the API");
                observe.Checked=false;
                if(options.GeminiObserve)throw new InvalidOperationException("Observation switch did not turn off");

                var hold=(NumericUpDown)controls.Controls.Find("chatHoldSeconds",true)[0];
                hold.Value=8;
                if(options.ChatHoldSeconds!=8||chat.HoldSeconds!=8)throw new InvalidOperationException("Dialogue hold setting not applied");
                var frequency=(ComboBox)controls.Controls.Find("chatFrequency",true)[0];
                if(frequency.Items.Count!=3)throw new InvalidOperationException("Expected low, medium and high");
                frequency.SelectedIndex=2;
                if(options.Frequency!=ChatFrequency.High)throw new InvalidOperationException("Dialogue frequency not applied");
                visibleMask=(1<<(int)PetKind.Crow)|(1<<(int)PetKind.Rat);
                double now=clock.Elapsed.TotalSeconds;
                var lead=residentCrow;
                double originalHead=lead.Head;
                commentGlance=lead;glanceTarget=lead.Pos+new V(0,28);
                glanceUntil=now+GeminiChat.FirstLineTimeout/1000.0;
                TickChat(now+.10);
                if(Math.Abs(Pet.Wrap(lead.Head-originalHead))<.05||commentGlance!=lead)
                    throw new InvalidOperationException("The waiting pet does not visibly start turning");
                TickChat(now+2.98);
                if(commentGlance!=lead)throw new InvalidOperationException("The glance ended before the response window");
                TickChat(now+3.02);
                if(commentGlance!=null||chat.Current!=null)throw new InvalidOperationException("A timed-out glance must settle without speaking");
                lead.Head=originalHead;
                BeginChat(new[]{new ChatLine(PetKind.Crow,"再长一点就能自己走了。"),
                    new ChatLine(PetKind.Rat,"你先把它放下。",true)},now-.4);
                if(!IsSpeaking(lead)||Available(lead)||lead.Feet.Any(foot=>foot.Age>=0||foot.Lift!=0))
                    throw new InvalidOperationException("The speaking pet must stop with its feet planted");
                TickChat(now+.50);
                TickChat(now+1.20);
                var rat=ChatPet(PetKind.Rat);
                if(!IsSpeaking(rat)||IsSpeaking(lead)||!Available(lead)||previousChatBox.IsEmpty)
                    throw new InvalidOperationException("Only the current speaker stops, while the previous bubble stays visible");
                using(var image=new Bitmap(Width,Height))DrawToBitmap(image,ClientRectangle);

                page=0;BuildControls();
                if(controls.Controls.Find("actionsCrow",true).Length!=1||
                    controls.Controls.Find("actionsRat",true).Length!=1||
                    controls.Controls.Find("actionsDog",true).Length!=0)
                    throw new InvalidOperationException("Only visible actors should have action groups");
                SetVisible(pets.Find(member=>member.Kind==PetKind.Rat),false);
                BuildControls();
                if(controls.Controls.Find("actionsCrow",true).Length!=1||controls.Controls.Find("actionsRat",true).Length!=0)
                    throw new InvalidOperationException("Hiding mouse removed the wrong group");
                foreach(var name in new[]{"geminiObserve","geminiApiKey","petChatVoice","chatHoldSeconds","chatFrequency"})
                    if(controls.Controls.Find(name,true).Length!=0)throw new InvalidOperationException("AI controls must be in Settings");
                using(var menu=new ContextMenuStrip()){
                    AddActions(menu.Items,residentCrow);
                    if(menu.Items.Count!=4)throw new InvalidOperationException("Unexpected duplicate action rows");
                }
            }finally{
                ResetScreenDialogue();visibleMask=oldMask;options.Frequency=ChatFrequency.Medium;
                options.ChatHoldSeconds=ChatPlayback.DefaultHoldSeconds;page=0;controls.Hide();
            }
        }
    }

    sealed class GeminiKeyDialog:Form {
        readonly TextBox field;
        public string Value {get {return field.Text.Trim();}}
        static string L(string zh,string en){return Lang.English?en:zh;}

        public GeminiKeyDialog(bool hasSavedKey){
            Text=L("API 密钥","API key");
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;
            ClientSize=new Size(475,158);Font=new Font("Microsoft YaHei UI",10);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1};
            Controls.Add(layout);
            layout.Controls.Add(new Label{Text=L("在这里输入 API 密钥。当前服务使用 Google AI Studio 的密钥，Windows 会为你加密保存。",
                "Enter your API key here. The current service uses Google AI Studio keys, encrypted by Windows."),AutoSize=true,MaximumSize=new Size(440,0)});
            field=new TextBox{Dock=DockStyle.Top,UseSystemPasswordChar=true,MaxLength=512};
            layout.Controls.Add(field);
            var buttons=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            var save=new Button{AutoSize=true,Text=L("保存","Save"),DialogResult=DialogResult.OK,Enabled=false};
            var cancel=new Button{AutoSize=true,Text=L("取消","Cancel"),DialogResult=DialogResult.Cancel};
            var remove=new Button{AutoSize=true,Text=L("删除已保存的密钥","Remove saved key"),Visible=hasSavedKey};
            remove.Click+=(s,e)=>{field.Clear();DialogResult=DialogResult.OK;};
            field.TextChanged+=(s,e)=>save.Enabled=Value.Length>0;
            buttons.Controls.AddRange(new Control[]{save,cancel,remove});layout.Controls.Add(buttons);
            AcceptButton=save;CancelButton=cancel;
        }
    }

}
