using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeskTrio {
    sealed partial class Desktop {
        readonly ChatPlayback chat=new ChatPlayback();
        readonly Random chatRandom=new Random();
        readonly HabitatAct[] observedActs=new HabitatAct[4];
        readonly PixelChat pixelChat=new PixelChat();
        ChatLine speakingLine;
        int[] voicePoints;
        int nextVoicePoint;
        Rectangle chatDamage;
        double nextChatAt,nextChatEventCheck,lastChatAt=double.NegativeInfinity;
        CancellationTokenSource geminiCancel;
        Task<int> geminiRequest;
        ConcurrentQueue<ChatLine> geminiLines;
        bool chatEnglish,geminiEnglish,geminiStarted;
        string geminiStatus;

        void ChatSettings(TableLayoutPanel grid){
            Heading(grid,L("桌宠聊天","Pet chat"));
            SettingCheck(grid,"petChatEnabled",L("允许宠物自动闲聊","Allow ambient pet chat"),options.ChatEnabled,
                L("在专属动作或彼此经过时偶尔开口","Let pets talk during their activities or nearby encounters"),enabled=>{
                    options.ChatEnabled=enabled;
                    if(!enabled&&!manualChat)chat.Clear();
                    if(!smoke)options.Save(Preferences);
                });

            SettingCheck(grid,"petChatVoice",L("对白语音","Dialogue voice"),options.ChatVoice,
                L("按台词播放动物音节。关闭后仍显示文字。","Play animal syllables based on the line. Text stays visible when muted."),enabled=>{
                    options.ChatVoice=enabled;
                    if(!enabled)StopChatVoice();
                    if(!smoke)options.Save(Preferences);
                });

            var row=EvenColumns(2);
            row.Height=Math.Max(37,controls.Font.Height+18);
            row.ColumnStyles[0].Width=61;row.ColumnStyles[1].Width=39;
            string title=L("聊天频率","Chat frequency");
            row.Controls.Add(new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill},0,0);
            var frequency=new ComboBox{Name="chatFrequency",AccessibleName=title,DropDownStyle=ComboBoxStyle.DropDownList,
                Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,11,0)};
            frequency.Items.AddRange(new object[]{L("低","Low"),L("中","Medium"),L("高","High")});
            frequency.SelectedIndex=(int)options.Frequency;
            frequency.SelectedIndexChanged+=(s,e)=>{
                options.Frequency=(ChatFrequency)frequency.SelectedIndex;
                nextChatAt=lastChatAt+ChatPlayback.Cooldown(options.Frequency,.5);
                if(!smoke)options.Save(Preferences);
            };
            row.Controls.Add(frequency,1,0);AddCommand(grid,row);

            var preview=TextButton(L("预览聊天","Preview chat"),"chatPreview",PreviewChat);
            preview.Enabled=geminiRequest==null&&pets.Exists(VisiblePet);
            AddCommand(grid,preview);
            bool hasSavedKey=GeminiKey.Saved(GeminiKeyPath).Length>0;
            var key=TextButton(hasSavedKey?L("管理 Gemini API Key…","Manage Gemini API key…"):
                L("添加 Gemini API Key…","Add Gemini API key…"),"geminiApiKey",ManageGeminiKey);
            key.Enabled=geminiRequest==null;
            AddCommand(grid,key);
            var test=TextButton(L("用图片生成 Gemini 对白…","Generate Gemini dialogue from images…"),"geminiChatTest",StartGeminiChat);
            test.Enabled=geminiRequest==null&&pets.Exists(VisiblePet);
            AddCommand(grid,test);
            var stop=TextButton(L("取消 Gemini 请求","Cancel Gemini request"),"geminiChatCancel",CancelGeminiChat);
            if(geminiRequest!=null)AddCommand(grid,stop);
            if(geminiStatus!=null)AddCommand(grid,new Label{Text=geminiStatus,AutoSize=true,Dock=DockStyle.Fill});
        }

        void PreviewChat(){
            var speaker=pets.Find(p=>CanChat(p.Kind,true));
            if(CanChat(PetKind.Crow,true)){
                var lines=new System.Collections.Generic.List<ChatLine>{
                    new ChatLine(PetKind.Crow,L("这儿挺宽敞的。","Plenty of room here.")),
                    new ChatLine(PetKind.Crow,L("我把旁边那片也圈进来，就能建一个——","If I take that bit too, we could build a—"))
                };
                if(CanChat(PetKind.Rat,true))lines.Add(new ChatLine(PetKind.Rat,L("你先交房租。","Pay your rent first."),true));
                BeginChat(lines.ToArray(),clock.Elapsed.TotalSeconds);
                manualChat=true;
            }else if(speaker!=null){
                BeginChat(new[]{new ChatLine(speaker.Kind,L("听见了。我在。","Heard you. I'm here."))},clock.Elapsed.TotalSeconds);
                manualChat=true;
            }
        }

        const string GeminiKeyPath=@"Software\DesktopTrio";

        void ManageGeminiKey(){
            using(var dialog=new GeminiKeyDialog(GeminiKey.Saved(GeminiKeyPath).Length>0)){
                if(dialog.ShowDialog(controls)!=DialogResult.OK)return;
                try{
                    GeminiKey.Save(GeminiKeyPath,dialog.Value);
                    geminiStatus=dialog.Value.Length==0?L("已删除此电脑保存的 Key。","Removed the key saved on this computer."):
                        L("Gemini API Key 已保存在此电脑。","Gemini API key saved on this computer.");
                }catch(Exception error){
                    if(!(error is System.Security.Cryptography.CryptographicException||error is System.Security.SecurityException
                        ||error is UnauthorizedAccessException||error is IOException))throw;
                    geminiStatus=L("无法更新本机的 Gemini API Key。","Could not update the saved Gemini API key.");
                }
            }
            BuildControls();
        }

        void StartGeminiChat(){
            if(geminiRequest!=null)return;
            var cast=pets.FindAll(VisiblePet).ConvertAll(p=>p.Kind).ToArray();
            if(cast.Length==0)return;
            string defaultKey=GeminiKey.ForRequest(GeminiKeyPath);
            using(var dialog=new GeminiChatDialog(defaultKey)){
                if(dialog.ShowDialog(controls)!=DialogResult.OK)return;
                string[] frames=dialog.Frames;
                string key=dialog.ApiKey,context=dialog.SceneContext;
                chat.Clear();
                StopChatVoice();
                geminiStarted=false;
                geminiCancel=new CancellationTokenSource(TimeSpan.FromSeconds(22));
                CancellationToken token=geminiCancel.Token;
                bool english=Lang.English;geminiEnglish=english;
                var queue=new ConcurrentQueue<ChatLine>();
                geminiLines=queue;
                geminiStatus=L("正在等待 Gemini…","Waiting for Gemini…");
                geminiRequest=Task.Run(()=>GeminiChat.Request(key,frames,context,cast,english,queue.Enqueue,token));
            }
        }

        void CancelGeminiChat(){
            if(geminiCancel==null)return;
            geminiCancel.Cancel();
            if(geminiStarted){chat.Clear();StopChatVoice();}
        }

        void CheckGeminiChat(double now){
            if(geminiRequest==null)return;
            if(geminiEnglish!=Lang.English)CancelGeminiChat();
            if(!geminiCancel.IsCancellationRequested){
                ChatLine line;
                while(geminiLines.TryDequeue(out line)){
                    if(!CanChat(line.Speaker,true))continue;
                    if(!geminiStarted){
                        BeginChat(new[]{line},now);
                        geminiStarted=manualChat=true;
                    }else chat.Append(line,now);
                }
            }
            if(!geminiRequest.IsCompleted||!geminiLines.IsEmpty&&!geminiCancel.IsCancellationRequested)return;
            var request=geminiRequest;geminiRequest=null;geminiLines=null;
            var cancel=geminiCancel;geminiCancel=null;
            try{
                if(cancel.IsCancellationRequested){
                    if(request.IsFaulted){var ignored=request.Exception;}
                    geminiStatus=L("Gemini 请求已取消或超时。","Gemini request canceled or timed out.");
                }else{
                    request.GetAwaiter().GetResult();
                    geminiStatus=geminiStarted?null:L("这一组画面没有可播放的对白。","No playable dialogue for these frames.");
                }
            }catch(WebException error){
                int status=0;
                using(var response=error.Response as HttpWebResponse){if(response!=null)status=(int)response.StatusCode;}
                geminiStatus=status==400||status==401||status==403?L("检查 Gemini API Key 和项目权限。","Check your Gemini API key and project access."):
                    status==429?L("Gemini 请求受限，请检查项目额度。","Gemini rate limit reached. Check project limits."):
                    L("Gemini 请求失败","Gemini request failed")+(status==0?".":" ("+status+").");
            }catch(Exception){
                geminiStatus=L("Gemini 或所选图片未返回完整对白。","Gemini or the selected images did not provide complete dialogue.");
            }finally{cancel.Dispose();}
            if(ControlsOpen&&page==2)BuildControls();
        }

        Pet ChatPet(PetKind kind){return pets.Find(p=>p.Kind==kind);}
        bool CanChat(PetKind kind,bool awake){
            Pet p=ChatPet(kind);
            return p!=null&&VisiblePet(p)&&!p.Gripping&&!p.Carrying
                &&(p.Act!=HabitatAct.RestInside&&p.Act!=HabitatAct.EnterHole&&p.Act!=HabitatAct.LeaveHole)
                &&(!awake||p.Act!=HabitatAct.CatNap&&p.Act!=HabitatAct.NestRest&&p.Act!=HabitatAct.Doze)
                &&ClientRectangle.Contains(Point.Round(ToPixel(p.Pos).Point));
        }

        bool manualChat;
        void BeginChat(ChatLine[] lines,double now){
            if(!Lang.English&&soundEnabled&&options.ChatVoice)HanSpeech.WarmUp();
            chat.Play(lines,now);chatEnglish=Lang.English;lastChatAt=now;
            nextChatAt=now+ChatPlayback.Cooldown(options.Frequency,chatRandom.NextDouble());
        }

        void TickChat(double now){
            CheckGeminiChat(now);
            if(chat.Current!=null){
                if(chatEnglish!=Lang.English)chat.Clear();
                else chat.Tick(now,kind=>CanChat(kind,true));
                if(chat.Current==null)manualChat=false;
            }
            if(now>=nextChatEventCheck){
                nextChatEventCheck=now+.2;
                foreach(var pet in pets){
                    int index=(int)pet.Kind;var previous=observedActs[index];
                    observedActs[index]=pet.Act;
                    if(!options.ChatEnabled||now<nextChatAt||geminiRequest!=null||chat.Current!=null||!CanChat(pet.Kind,true))continue;
                    if(previous==HabitatAct.NestRest&&pet.Act==HabitatAct.None){
                        BeginChat(new[]{new ChatLine(PetKind.Crow,L("这块得再压一下。","That bit needs pressing down.")),
                            new ChatLine(PetKind.Crow,L("算了。今晚不刮风吧？","Eh. It's not windy tonight, right?"))},now);
                    }else if(previous!=pet.Act&&pet.Act==HabitatAct.Unbury){
                        var rat=ChatPet(PetKind.Rat);
                        if(CanChat(PetKind.Rat,true)&&(rat.Pos-pet.Pos).Length<85)
                            BeginChat(new[]{new ChatLine(PetKind.Dog,L("我记得就在这儿。","Pretty sure it's here.")),
                                new ChatLine(PetKind.Rat,L("你踩着呢。","You're standing on it."))},now);
                        else BeginChat(new[]{new ChatLine(PetKind.Dog,L("我记得就在这儿。","Pretty sure it's here."))},now);
                    }else if(pet.Act==HabitatAct.None&&previous==HabitatAct.LeaveHole){
                        var crow=ChatPet(PetKind.Crow);
                        if(CanChat(PetKind.Crow,true)&&(crow.Pos-pet.Pos).Length<85)
                            BeginChat(new[]{new ChatLine(PetKind.Crow,L("哎，出来了。","Oh, you're out.")),
                                new ChatLine(PetKind.Crow,L("我刚刚想到一个特别好的扩建方案——","I've got a really good idea for an extension—")),
                                new ChatLine(PetKind.Rat,L("我没请你。","I didn't invite you."),true)},now);
                    }
                }
            }
            PetKind? interrupted=chat.InterruptedSpeaker;
            if(interrupted.HasValue&&chat.Age(now)<.65){
                var listener=ChatPet(interrupted.Value);
                var speaker=ChatPet(chat.Current.Speaker);
                if(listener.Job==Job.Wander&&CanChat(listener.Kind,true)){
                    V direction=speaker.Pos-listener.Pos;
                    if(direction.Length>1)listener.Head=Math.Atan2(direction.Y/Pet.K,direction.X);
                }
            }
            TickChatVoice(now);
            RefreshChatDamage();
        }

        void ClearChatDamage(){
            if(!chatDamage.IsEmpty){Invalidate(chatDamage);chatDamage=Rectangle.Empty;}
        }

        Rectangle BubbleBox(ChatLine line,int offset){
            var pet=ChatPet(line.Speaker);
            Point at=Point.Round(ToPixel(pet.Pos).Point);
            Size size=pixelChat.SizeFor(line.Text,Math.Min(366,Math.Max(30,ClientSize.Width-12)));
            int x=Math.Max(6,Math.Min(at.X-size.Width/2,ClientSize.Width-size.Width-6));
            int y=at.Y-27*magnification-offset-size.Height;
            if(y<5)y=Math.Min(Math.Max(5,ClientSize.Height-size.Height-6),at.Y+12+offset);
            return new Rectangle(new Point(x,y),size);
        }

        void RefreshChatDamage(){
            ClearChatDamage();
            if(chat.Current==null)return;
            Rectangle primary=BubbleBox(chat.Current,0);
            chatDamage=chat.Previous==null?primary:Rectangle.Union(primary,BubbleBox(chat.Previous,primary.Height+4));
            chatDamage.Inflate(2,8);
            Invalidate(chatDamage);
        }

        void DrawChat(Graphics g,double now){
            if(chat.Current==null||paused||editing||placing!=null||pressedPet!=null)return;
            var old=g.Save();
            g.ResetTransform();
            var current=chat.Current;
            var box=BubbleBox(current,0);
            var at=Point.Round(ToPixel(ChatPet(current.Speaker).Pos).Point);
            if(chat.Previous!=null)pixelChat.Draw(g,BubbleBox(chat.Previous,box.Height+4),chat.Previous.Text,true,int.MinValue);
            pixelChat.Draw(g,box,chat.ShownText(now),false,box.Bottom<at.Y?at.X-box.Left:int.MinValue);
            g.Restore(old);
        }

        void StopChatVoice(){
            if(speakingLine==null)return;
            speakingLine=null;
            voicePoints=null;
            nextVoicePoint=0;
            sounds.StopSpeaking();
        }

        void TickChatVoice(double now){
            if(!soundEnabled||!options.ChatVoice||chat.Current==null){StopChatVoice();return;}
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
            CreateControlWindow();
            page=2;
            BuildControls();
            if(controls.Controls.Find("petChatVoice",true).Length!=1||controls.Controls.Find("geminiChatTest",true).Length!=1
                ||controls.Controls.Find("geminiApiKey",true).Length!=1)
                throw new InvalidOperationException("Gemini chat settings are missing");
            var field=(ComboBox)controls.Controls.Find("chatFrequency",true)[0];
            if(field.Items.Count!=3||field.SelectedIndex!=1)throw new InvalidOperationException("Chat frequency defaults");
            foreach(int level in new[]{0,2,1}){
                field.SelectedIndex=level;
                if((int)options.Frequency!=level)throw new InvalidOperationException("Chat frequency setting not applied");
            }
            int oldMask=visibleMask;
            try{
                visibleMask=(1<<(int)PetKind.Crow)|(1<<(int)PetKind.Rat);
                PreviewChat();
                if(chat.Current==null||chat.Current.Speaker!=PetKind.Crow)throw new InvalidOperationException("Chat preview did not start");
                string capture=Environment.GetEnvironmentVariable("DESKTOP_PETS_SMOKE_CHAT_CAPTURE");
                if(!string.IsNullOrEmpty(capture)){
                    controls.Name="ChatSettingsSmoke";
                    controls.ShowInTaskbar=false;
                    controls.Location=new Point(-23000,-23000);
                    controls.Show();controls.PerformLayout();controls.Update();
                    using(var image=new Bitmap(controls.Width,controls.Height)){
                        controls.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                        image.Save(capture,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    string bubble=Path.Combine(Path.GetDirectoryName(capture),"pixel-bubble-preview.png");
                    double now=clock.Elapsed.TotalSeconds;
                    chat.Play(new[]{new ChatLine(PetKind.Crow,"再长，它就自己走了。"),new ChatLine(PetKind.Rat,"先管好你那张嘴。",true)},now-.40);
                    using(var image=new Bitmap(Width,Height)){
                        DrawToBitmap(image,ClientRectangle);
                        image.MakeTransparent(Color.Magenta);
                        image.Save(bubble,System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }finally{
                chat.Clear();manualChat=false;visibleMask=oldMask;controls.Dispose();page=0;
            }
        }
    }

    sealed class GeminiKeyDialog:Form {
        readonly TextBox field;
        public string Value {get {return field.Text.Trim();}}
        static string L(string zh,string en){return Lang.English?en:zh;}

        public GeminiKeyDialog(bool hasSavedKey){
            Text=L("Gemini API Key","Gemini API key");
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;
            ClientSize=new Size(475,158);Font=new Font("Microsoft YaHei UI",10);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1};
            Controls.Add(layout);
            layout.Controls.Add(new Label{Text=L("可使用你在 Google AI Studio 创建的 Key。保存后由当前 Windows 用户加密保管。",
                "Use a key created in Google AI Studio. Windows encrypts it for your current user."),AutoSize=true,MaximumSize=new Size(440,0)});
            field=new TextBox{Dock=DockStyle.Top,UseSystemPasswordChar=true,MaxLength=512};
            layout.Controls.Add(field);
            var buttons=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            var save=new Button{AutoSize=true,Text=L("保存","Save"),DialogResult=DialogResult.OK,Enabled=false};
            var cancel=new Button{AutoSize=true,Text=L("取消","Cancel"),DialogResult=DialogResult.Cancel};
            var remove=new Button{AutoSize=true,Text=L("删除已保存的 Key","Remove saved key"),Visible=hasSavedKey};
            remove.Click+=(s,e)=>{field.Clear();DialogResult=DialogResult.OK;};
            field.TextChanged+=(s,e)=>save.Enabled=Value.Length>0;
            buttons.Controls.AddRange(new Control[]{save,cancel,remove});layout.Controls.Add(buttons);
            AcceptButton=save;CancelButton=cancel;
        }
    }

    sealed class GeminiChatDialog:Form {
        readonly TextBox apiKey,sceneContext;
        readonly Button generate;
        public string[] Frames {get;private set;}
        public string ApiKey {get {return apiKey.Text.Trim();}}
        public string SceneContext {get {return sceneContext.Text;}}
        static string L(string zh,string en){return Lang.English?en:zh;}

        public GeminiChatDialog(string defaultKey){
            Text=L("用图片生成 Gemini 4 Hydrogen 对白","Generate Gemini 4 Hydrogen dialogue from images");
            StartPosition=FormStartPosition.CenterParent;MinimumSize=new Size(480,355);ClientSize=new Size(505,325);
            MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;Font=new Font("Microsoft YaHei UI",10);
            var pad=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(13),ColumnCount=1,AutoScroll=true};
            Controls.Add(pad);
            string intro=L("选 1–5 张演示图片。按文件名排序（例如 01、02、03）。点生成后，所选图片及说明会发给 Gemini。",
                "Choose 1–5 demo images. They are sorted by filename (01, 02, 03). Generate sends the chosen images and context to Gemini.");
            var info=new Label{Text=intro,AutoSize=true,MaximumSize=new Size(468,0),Margin=new Padding(3,3,3,10)};
            pad.Controls.Add(info);
            var browse=new Button{Text=L("选择图片…","Choose images…"),AutoSize=true};
            var selection=new Label{Text=L("尚未选择","No images selected"),AutoSize=true};
            browse.Click+=(s,e)=>{
                using(var open=new OpenFileDialog{Multiselect=true,CheckFileExists=true,Filter="Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"}){
                    if(open.ShowDialog(this)!=DialogResult.OK)return;
                    if(open.FileNames.Length>5){selection.Text=L("一次最多选择 5 张。","Pick up to 5 images.");Frames=null;}
                    else{
                        Frames=open.FileNames;
                        Array.Sort(Frames,(a,b)=>StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a),Path.GetFileName(b)));
                        selection.Text=Frames.Length+L(" 张图片已选择"," images selected");
                    }
                    ValidateInput();
                }
            };
            pad.Controls.Add(browse);pad.Controls.Add(selection);
            pad.Controls.Add(new Label{Text=L("Gemini API Key（在此处改动仅用于本次）","Gemini API key (edits here apply only once)"),AutoSize=true});
            apiKey=new TextBox{Dock=DockStyle.Top,UseSystemPasswordChar=true,MaxLength=512,
                Text=defaultKey??""};
            pad.Controls.Add(apiKey);apiKey.TextChanged+=(s,e)=>ValidateInput();
            pad.Controls.Add(new Label{Text=L("这段画面里的操作（选填）","Operations shown in these frames (optional)"),AutoSize=true});
            sceneContext=new TextBox{Dock=DockStyle.Top,Multiline=true,Height=51,MaxLength=500};pad.Controls.Add(sceneContext);
            var buttons=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.RightToLeft};
            generate=new Button{AutoSize=true,Text=L("生成对白","Generate dialogue"),DialogResult=DialogResult.OK};
            var cancel=new Button{AutoSize=true,Text=L("取消","Cancel"),DialogResult=DialogResult.Cancel};
            buttons.Controls.Add(generate);buttons.Controls.Add(cancel);pad.Controls.Add(buttons);
            AcceptButton=generate;CancelButton=cancel;ValidateInput();
        }
        void ValidateInput(){generate.Enabled=Frames!=null&&Frames.Length>0&&ApiKey.Length>0;}
    }
}
