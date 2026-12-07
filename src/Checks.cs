using System;
using System.Drawing;
using System.IO;
using System.Drawing.Imaging;
using System.Collections.Generic;
namespace DeskTrio {
    static class Checks {
        static void Need(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
        const string TinyGif="R0lGODlhAgACAIEAAP8AAAAAAAAAAAAAACH/C05FVFNDQVBFMi4wAwEAAAAh+QQADAAAACwAAAAAAgACAAAIBgABCAQQEAAh+QQBDAABACwAAAAAAgACAIEAAP8AAAAAAAAAAAAIBgABCAQQEAA7";
        public static string NewTestFolder(){return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"DesktopTrio-"+Guid.NewGuid().ToString("N"))).FullName;}
        public static string WriteGif(string folder){
            string path=Path.Combine(folder,"animation.gif");File.WriteAllBytes(path,Convert.FromBase64String(TinyGif));return path;
        }
        static void CheckGallery(){
            string folder=NewTestFolder();
            try{
                var gallery=new Gallery(folder);
                var notes=new Notes(Path.Combine(folder,"notes.txt"));
                Need(notes.Pick(PetKind.Cat)!=notes.Pick(PetKind.Cat),"Repeated built-in note");
                File.WriteAllText(notes.PathName,"  自定义  ");
                Need(notes.Pick(PetKind.Rat)=="自定义","Custom note");
                File.WriteAllText(notes.PathName,"第二句");
                Need(notes.Pick(PetKind.Crow)=="第二句","Live note reload");
                Need(gallery.Pick()==null,"Empty gallery");
                File.WriteAllText(Path.Combine(folder,"broken.jpg"),"invalid");
                Need(gallery.Pick()==null,"Corrupt image fallback");
                string gif=WriteGif(folder);
                using(var custom=gallery.Pick()){
                    Need(custom!=null&&ImageAnimator.CanAnimate(custom.Image),"Animated GIF decoding");
                    File.Delete(gif);
                    custom.Image.SelectActiveFrame(FrameDimension.Time,1);
                    Need(((Bitmap)custom.Image).GetPixel(0,0).B>240,"GIF frame playback after source removal");
                }
                using(var bmp=new Bitmap(7,4))bmp.Save(Path.Combine(folder,"added.PNG"),ImageFormat.Png);
                using(var a=gallery.Pick())Need(a!=null&&a.Image.Width==7,"Live PNG discovery");
                using(var bmp=new Bitmap(9,4))bmp.Save(Path.Combine(folder,"added.JPEG"),ImageFormat.Jpeg);
                using(var a=gallery.Pick())Need(a!=null&&a.Image.Width==9,"Avoid immediate repeat and load JPEG");
                using(var bmp=new Bitmap(12,4))bmp.Save(Path.Combine(folder,"third.png"),ImageFormat.Png);
                using(var a=gallery.Pick())Need(a!=null&&a.Image.Width==12,"New picture omitted from rotation");
                for(int cycle=0;cycle<2;cycle++){
                    var widths=new HashSet<int>();
                    for(int n=0;n<3;n++)using(var a=gallery.Pick())
                        Need(a!=null&&widths.Add(a.Image.Width),"Custom gallery repeated during a cycle");
                }
            }finally{foreach(string file in Directory.GetFiles(folder))File.Delete(file);Directory.Delete(folder);}
        }
        static void CheckSeasons(){
            var months=new[]{Season.Winter,Season.Winter,Season.Spring,Season.Spring,Season.Spring,Season.Summer,
                Season.Summer,Season.Summer,Season.Autumn,Season.Autumn,Season.Autumn,Season.Winter};
            DateTime date=new DateTime(2026,1,1);
            var pet=new Pet(PetKind.Cat,new V(110,110),371,()=>Seasons.On(date));
            var area=new Size(300,240);var cursor=new V(140,130);
            using(var painter=new Painter())using(var frame=new Bitmap(300,240))using(var g=Graphics.FromImage(frame)){
                for(int month=1;month<=12;month++){
                    date=new DateTime(2026,month,DateTime.DaysInMonth(2026,month));
                    Season expected=month==11?Season.Winter:months[month-1];
                    Need(pet.CurrentSeason==expected,"Wrong season for month "+month);
                    pet.OutsideSnow=expected==Season.Winter;pet.Begin(Job.SeasonalPlay,area,cursor);
                    date=date.AddDays(1);
                    Need(pet.PlaySeason==expected&&pet.CurrentSeason==months[date.Month-1],"Month rollover");
                    bool scattered=false;
                    Need(expected==Season.Summer||pet.Particles.Count==0,"Indoor seasonal pile");
                    bool returned=false;
                    for(int i=0;i<2500&&(pet.Job==Job.SeasonalPlay||pet.Job==Job.SeasonReturn||pet.Particles.Count>0);i++){
                        pet.Update(.01,area,cursor,false,false);
                        scattered|=pet.Particles.Exists(p=>p.Age>.1);
                        returned|=pet.Job==Job.SeasonReturn&&pet.Marks.Exists(m=>m.FromOutside==expected);
                        if(i%23==0)painter.Draw(g,pet);
                    }
                    Need((expected==Season.Summer?scattered:returned)&&pet.Particles.Count==0,"Seasonal effect did not finish");
                    pet.OutsideSnow=pet.CurrentSeason==Season.Winter;
                    for(int pick=0;pick<200;pick++){
                        pet.Stop();pet.IdleTime=0;pet.Update(.01,area,cursor);
                        if(pet.Job==Job.SeasonalPlay)break;
                    }
                    Need(pet.Job==Job.SeasonalPlay&&pet.PlaySeason==pet.CurrentSeason,"Automatic seasonal play");
                }
            }
        }
        static void CheckTugGestures(){
            foreach(double dpi in new[]{1.0,1.5,2.0}){
                var grip=new TugResponse();var mouth=new Point(400,300);
                Point written=mouth,next;double time=0;
                grip.Begin(mouth,time);
                for(int i=0;i<40;i++){
                    int dx=(int)Math.Round((i<2?32:i<14?9:0)*dpi);
                    time+=.02;var cursor=new Point(written.X-dx,written.Y);
                    Need(grip.Pull(cursor,mouth,new V(1,0),time,dpi,out next),"Gentle movement released pointer");
                    if(i==10)Need(grip.Resistance>.6,"Counterpull had no effect");
                    if(i==39)Need(grip.Resistance<.05,"Resistance persisted after resting");
                    grip.DidWrite(next);written=next;
                }
                bool held=true;
                for(int i=0;i<6&&held;i++){
                    time+=.02;var cursor=new Point(written.X+(int)Math.Round(50*dpi),written.Y);
                    held=grip.Pull(cursor,mouth,new V(1,0),time,dpi,out next);
                    grip.DidWrite(next);written=next;
                }
                Need(!held,"Fast flick failed to release");
            }
        }
        static void CheckTugFooting(){
            Size area=new Size(1800,900);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var p=new Pet(kind,new V(850,450),74);V pointer=p.Tip;
                p.Begin(Job.Tug,area,pointer);
                bool yielded=false,pushed=false,braced=false;
                for(int i=0;i<700;i++){
                    bool held=p.Gripping;V before=p.Pos,away=(p.Target-p.Pos).Unit;
                    if(held)p.GripResistance=1;
                    p.Update(.01,area,pointer,false,false);
                    if(!held||!p.Gripping)continue;
                    V step=p.Pos-before;double along=step.X*away.X+step.Y*away.Y;
                    yielded|=along<-.12;pushed|=yielded&&along>1.0;braced|=p.PlayHop< -2;
                }
                Need(yielded&&pushed&&braced,"Missing brace and counterpull for "+kind);
            }
        }
        static double TypePacket(ChatPlayback playback,double now,Predicate<PetKind> available){
            ChatLine line=playback.Current;
            while(playback.ShownText(now)!=playback.FullText&&now<90){playback.Tick(now,available);now+=.01;}
            Need(playback.Current==line&&playback.ShownText(now)==playback.FullText,"The packet must reach its last glyph");
            playback.Tick(now,available);
            return now;
        }

        static void CheckChat(){
            Need(ChatPlayback.Cooldown(ChatFrequency.High,1)<ChatPlayback.Cooldown(ChatFrequency.Medium,0)
                &&ChatPlayback.Cooldown(ChatFrequency.Medium,1)<ChatPlayback.Cooldown(ChatFrequency.Low,0),"Chat frequency changes the cooldown range");
            var crow=new ChatLine(PetKind.Crow,"Look, the left chair leg doubled in length.");
            var rat=new ChatLine(PetKind.Rat,"Three meetings for one leg.",true);
            var playback=new ChatPlayback();
            Predicate<PetKind> both=kind=>true;
            playback.Play(new[]{crow,rat},0);
            Need(playback.ShownText(.6).Length>0&&playback.ShownText(.6).Length<crow.Text.Length,"Crow text reveals progressively");
            double finished=TypePacket(playback,.01,both);
            playback.Tick(finished+.4,both);
            Need(playback.Current==rat&&playback.Previous==crow&&playback.PreviousText==crow.Text,
                "The full first turn stays visible as the second pet replies");
            playback.Tick(finished+5.99,both);
            Need(playback.Previous==crow,"Replying does not shorten the first turn's hold after its last letter");
            playback.Tick(finished+6.01,both);
            Need(playback.Previous==null&&playback.Current==rat,"The first bubble expires independently");
            playback.Play(new[]{crow,rat},0);
            Predicate<PetKind> crowOnly=kind=>kind==PetKind.Crow;
            finished=TypePacket(playback,.01,crowOnly);
            playback.Tick(finished+5.99,crowOnly);
            Need(playback.Current==crow,"A hidden rat never shortens a visible monologue");
            playback.Tick(finished+6.01,crowOnly);
            Need(playback.Current==null,"A hidden rat does not display a line");
            var opening=new ChatLine(PetKind.Crow,"Wait. One coin?",surge:true);
            var monologue=new ChatLine(PetKind.Crow,"We could have jumped over the gap and gone home but someone put a coin there.");
            playback.Play(new[]{opening},0);
            playback.Append(monologue,.2);
            playback.Append(rat,.3);
            double continuation=TypePacket(playback,.01,both)+.17;
            playback.Tick(continuation,both);
            Need(playback.Growing&&playback.Previous==null&&playback.Current==monologue&&
                playback.ShownText(continuation).StartsWith(opening.Text+" "),"Adjacent packets grow a single Crow turn");
            double cut=continuation+2.7;
            playback.Tick(cut,both);
            Need(playback.Current==rat&&playback.Popped&&playback.Previous==null&&playback.InterruptedSpeaker==PetKind.Crow,
                "Rat can still pop the Crow's extended rant");
            playback.Play(new[]{opening,rat},0);
            finished=TypePacket(playback,.01,both);
            playback.Tick(finished+.4,both);
            Need(playback.Current==rat&&!playback.Popped&&playback.PreviousText==opening.Text,"A short reaction stays readable");
            var reflect=new ChatLine(PetKind.Rat,"Why did a made-up number make the jump worth it?");
            playback.Play(new[]{rat,reflect},0);
            continuation=TypePacket(playback,.01,both)+.17;
            playback.Tick(continuation,both);
            Need(playback.Current==reflect&&playback.FullText==rat.Text+" "+reflect.Text&&!playback.Growing,
                "Rat can take a long continuous turn");
            finished=TypePacket(playback,continuation+.01,both);
            playback.Tick(finished+5.99,both);
            Need(playback.Current==reflect&&playback.ShownText(finished+5.99)==playback.FullText,
                "The entire multi-packet turn gets its full hold");
            playback.Tick(finished+6.01,both);
            Need(playback.Current==null,"A multi-packet turn expires six seconds after its final glyph");
            playback.Play(new[]{new ChatLine(PetKind.Rat,"甲。乙")},0);
            Need(playback.ShownText(.14)=="甲。"&&playback.ShownText(.27)=="甲。乙","Punctuation briefly pauses the text and voice");
        }


        static void CheckGemini(){
            using(var quick=new System.Threading.CancellationTokenSource()){
                Need(GeminiChat.ContinueAfterFirstLine(quick,2999)&&!quick.IsCancellationRequested,
                    "A timely first line can keep streaming");
            }
            using(var late=new System.Threading.CancellationTokenSource()){
                Need(!GeminiChat.ContinueAfterFirstLine(late,3000)&&late.IsCancellationRequested,
                    "A late first line cancels the network request");
            }
            using(var stale=new System.Threading.CancellationTokenSource()){
                stale.Cancel();
                Need(!GeminiChat.ContinueAfterFirstLine(stale,200),"A cleared window must not revive a canceled request");
            }
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            var cast=new[]{PetKind.Crow,PetKind.Rat};
            var delivered=new List<ChatLine>();
            var first=json.Serialize(new {speaker="crow",text="Look at that leg.",interrupt=false});
            var second=json.Serialize(new {speaker="rat",text="It can walk out on you.",interrupt=true});
            var hidden=json.Serialize(new {speaker="dog",text="I was here.",interrupt=false});
            string start="data: "+json.Serialize(new {event_type="step.start",step=new {type="model_output",content=new[]{new {type="text",text="["+first.Substring(0,12)}}}})+"\n\n";
            string delta="data: "+json.Serialize(new {event_type="step.delta",delta=new {type="text",text=first.Substring(12)+","+hidden+","+second+"]"}})+"\n\n";
            string thought="data: "+json.Serialize(new {event_type="step.delta",delta=new {type="thought_summary",text="[irrelevant]"}})+"\n\n";
            string end="data: "+json.Serialize(new {event_type="interaction.completed",interaction=new {status="completed"}})+"\n";
            using(var source=new StringReader(thought+start+delta+end)){
                int count=GeminiChat.ReadStream(source,cast,delivered.Add,System.Threading.CancellationToken.None);
                Need(count==2&&delivered[0].Speaker==PetKind.Crow&&delivered[1].Interrupt,"Gemini stream assembles only visible dialogue");
            }
            bool incomplete=false;
            delivered.Clear();
            try{
                using(var source=new StringReader(start+delta))
                    GeminiChat.ReadStream(source,cast,delivered.Add,System.Threading.CancellationToken.None);
            }catch(InvalidDataException){incomplete=true;}
            Need(incomplete&&delivered.Count==2,"Gemini delivers complete lines before request completion");
            var playback=new ChatPlayback();
            playback.Play(new[]{delivered[0]},0);
            string alreadyShown=playback.ShownText(.2);
            playback.Append(delivered[1],.2);
            Need(playback.ShownText(.2)==alreadyShown,"Streaming line must not restart the first bubble");
            double finish=TypePacket(playback,.2,kind=>true);
            playback.Tick(finish+.4,kind=>true);
            Need(playback.Current.Speaker==PetKind.Rat&&playback.PreviousText==delivered[0].Text,
                "A streamed reply keeps the entire previous turn visible");

            using(var cancel=new System.Threading.CancellationTokenSource()){
                cancel.Cancel();
                delivered.Clear();
                bool cancelled=false;
                try{
                    using(var source=new StringReader(start+delta+end))
                        GeminiChat.ReadStream(source,cast,delivered.Add,cancel.Token);
                }catch(OperationCanceledException){cancelled=true;}
                Need(cancelled&&delivered.Count==0,"Cancelled Gemini stream must not enqueue dialogue");
            }

            using(var frame=new Bitmap(16,12))using(var bytes=new MemoryStream()){
                frame.Save(bytes,ImageFormat.Jpeg);
                string jpeg=Convert.ToBase64String(bytes.ToArray());
                var payload=json.Deserialize<Dictionary<string,object>>(GeminiChat.BuildPayload(new[]{jpeg,jpeg},
                    "active window changed",cast,false,true,System.Threading.CancellationToken.None));
                var content=(System.Collections.IList)payload["input"];
                Need((string)payload["model"]==GeminiChat.Model&&(bool)payload["stream"]&&!(bool)payload["store"],"Use one stateless Gemini model with streamed output");
                Need(content.Count==5&&(string)((Dictionary<string,object>)content[1])["mime_type"]=="image/jpeg"
                    &&((string)((Dictionary<string,object>)content[0])["text"]).Contains("Frame 1 of 2")
                    &&((string)((Dictionary<string,object>)content[2])["text"]).Contains("Frame 2 of 2"),"Payload contains ordered in-memory frames");
                string voice=(string)payload["system_instruction"];
                Need(voice.Contains("乌鸦话密")&&voice.Contains("老鼠多数时候")&&!voice.Contains("猫像刚睡醒"),
                    "The prompt gives each present pet its own voice guide");
                var other=json.Deserialize<Dictionary<string,object>>(GeminiChat.BuildPayload(new[]{jpeg},
                    "test",new[]{PetKind.Cat,PetKind.Dog},true,false,System.Threading.CancellationToken.None));
                string otherVoice=(string)other["system_instruction"];
                Need(otherVoice.Contains("Cat sounds half awake")&&otherVoice.Contains("Old Dog is warm")&&
                    !otherVoice.Contains("Crow is quick"),"Cat and old dog get different speech profiles");
            }
            Need(ScreenDialogueWindow.Protected("Chrome","API 密钥 | Google AI Studio")
                &&ScreenDialogueWindow.Protected("CredentialUIBroker","Windows")
                &&!ScreenDialogueWindow.Protected("ChatGPT","ChatGPT"),"Sensitive foreground windows are excluded");
            var blank=new ScreenDialogueFrame("",new int[20],false);
            var pixels=new int[20];pixels[9]=0xFFFFFF;
            Need(!blank.ChangedFrom(blank)&&new ScreenDialogueFrame("",pixels,true).ChangedFrom(blank),"Only meaningful frame differences trigger commentary");
            var surface=new int[600];
            var localized=new int[600];
            for(int i=0;i<4;i++)localized[i]=0xFFFFFF;
            Need(!ScreenDialogueFrame.HasMeaningfulChange(localized,surface)&&
                ScreenDialogueFrame.HasMeaningfulChange(localized,surface,true),
                "Recent input admits a localized visible change");
            var freshInput=blank.WithRecentInput(true);
            Need(freshInput.RecentInput&&Object.ReferenceEquals(blank.Colors,freshInput.Colors)&&!freshInput.ChangedFrom(blank),
                "Stable screen images retain their encoded fingerprint while updating the input cue");

            using(var pixel=new PixelChat())using(var frame=new Bitmap(385,95))using(var g=Graphics.FromImage(frame)){
                var firstLine=pixel.SizeFor("你看",360,180);
                var longer=pixel.SizeFor("你看那块椅子",360,180);
                var wrapped=pixel.SizeFor(new string('椅',22),360,180);
                Need(longer.Width>firstLine.Width&&longer.Height==firstLine.Height&&wrapped.Height>longer.Height,
                    "Bubble grows across the visible line first and taller only after the text wraps");
                var a=pixel.SizeFor("左前腿拉长了一点。",360,180);
                Need(a.Width>80&&a.Width<=360&&a.Width%2==0,"Pixel text has stable scaled bounds");
                var box=new Rectangle(new Point(12,8),a);
                pixel.Draw(g,box,PetKind.Crow,false,a.Width/2);
                Need(frame.GetPixel(a.Width/2+12,12).A==255&&frame.GetPixel(12,8).A==0,"Pixel bubble has a transparent stepped corner");
                var colors=new HashSet<int>();
                foreach(PetKind species in Enum.GetValues(typeof(PetKind))){
                    g.Clear(Color.Transparent);
                    pixel.Draw(g,box,species,false,a.Width/2);
                    colors.Add(frame.GetPixel(a.Width/2+12,13).ToArgb());
                }
                Need(colors.Count==4,"Each pet has its own chat bubble color");
            }
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                Cue cue=PetSpeech.Sample(kind,"哎",0);
                Need(PetSpeech.IsVoice(cue)&&((int)cue-(int)Cue.RatTalk0)/PetSpeech.Variants==(int)kind,"Dialogue voice belongs to the actor");
                Need(PetSpeech.Sample(kind,"cat",1)!=PetSpeech.Sample(kind,"cut",1),"Changed word changes the local vowel");
                using(var clip=PetSpeech.Wave(cue)){
                    double seconds=(clip.Length-44)/48000.0;
                    if(kind==PetKind.Dog)Need(seconds>.36&&seconds<.42,"Dog holds a full rounded note");
                    else if(kind==PetKind.Cat)Need(seconds>.14&&seconds<.18,"Cat uses a short voiced hum");
                    else Need(seconds>0&&seconds<PetSpeech.LetterSeconds(kind),"A chirp finishes before the next letter");
                }
            }
            Need(PetSpeech.LetterSeconds(PetKind.Crow)<PetSpeech.LetterSeconds(PetKind.Rat)
                &&PetSpeech.LetterSeconds(PetKind.Rat)<PetSpeech.LetterSeconds(PetKind.Cat)
                &&PetSpeech.LetterSeconds(PetKind.Cat)<PetSpeech.LetterSeconds(PetKind.Dog),"Each actor has its own speaking pace");
            const string sameLine="哎，你快看，那边有个奇怪的东西！";
            int[] dog=PetSpeech.Plan(PetKind.Dog,sameLine);
            int[] cat=PetSpeech.Plan(PetKind.Cat,sameLine);
            int[] rat=PetSpeech.Plan(PetKind.Rat,sameLine);
            int[] crow=PetSpeech.Plan(PetKind.Crow,sameLine);
            Need(dog.Length==2&&PetSpeech.Plan(PetKind.Dog,"没事。").Length==1
                &&dog[1]>sameLine.Length/2,"Dog voices one or two spaced calls");
            Need(cat.Length<rat.Length&&rat.Length<crow.Length&&crow.Length>sameLine.Length/2,
                "The dialogue uses different numbers and patterns of sounds for each actor");
            Need(PetSpeech.Plan(PetKind.Crow,"……！").Length==0,"Punctuation alone is silent");
            foreach(int point in rat)Need(char.IsLetterOrDigit(sameLine[point]),"Accent starts only on visible text");
            const string testKey="test-key-not-for-a-service";
            byte[] sealedKey=GeminiKey.Seal(testKey);
            Need(GeminiKey.Unseal(sealedKey)==testKey&&GeminiKey.Unseal(null)=="","Gemini key round trips using Windows user protection");
            Need(System.Text.Encoding.UTF8.GetString(sealedKey).IndexOf(testKey,StringComparison.Ordinal)<0,"Gemini key is not stored as plain text");
        }

        public static void Run(){
            CheckChat();CheckGemini();
            CheckTugFooting();CheckTugGestures();
            CheckNewActivities();
            CheckWinter();
            CheckPlayground();
            CheckSeasons();
            CheckGallery();
            foreach(Cue cue in Enum.GetValues(typeof(Cue))){
                using(var wave=PetSounds.Wave(cue))using(var player=new System.Media.SoundPlayer(wave)){
                    player.Load();Need(player.IsLoadCompleted&&wave.Length>1000,"Sound generation");
                }
            }
            var area=new Size(760,480);var cursor=new V(420,225);var dt=.01;
            using(var paint=new Painter())using(var frame=new Bitmap(760,480))using(var g=Graphics.FromImage(frame)){
                foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                    var p=new Pet(kind,new V(220,240),1255+(int)kind);var planted=p.Feet.ConvertAll(f=>f.Pos);
                    p.Begin(Job.Mud,area,cursor);V origin=p.Pos;bool moved=false,marked=false;int n=0;
                    Need(p.Job==Job.FindMud&&p.Target.X<0,"Mud pickup must start off screen");
                    while(p.Phase!=Phase.Idle&&n++<1800){
                        p.Update(dt,area,cursor);bool haveStep=false;
                        for(int i=0;i<p.Feet.Count;i++)haveStep|=(p.Feet[i].Pos-planted[i]).Length>.01;
                        if(haveStep&&!moved){Need((p.Pos-origin).Length>=8,"Feet led body");moved=true;}
                        marked|=p.Marks.Count>0;
                        if(p.Job==Job.FindMud)Need(!marked,"Muddy before reaching the edge");
                        if(n%23==0)paint.Draw(g,p);
                    }
                    Need(moved&&marked&&p.Steps>1&&p.Phase==Phase.Idle,"Mud trail or first step failed: "+kind);
                    p.Begin(Job.Tug,area,cursor);double heldSeconds=0;n=0;
                    while(p.Phase!=Phase.Idle&&n++<1600){p.Update(dt,area,cursor);if(p.Gripping)heldSeconds+=dt;}
                    Need(Math.Abs(heldSeconds-TugResponse.HoldSeconds)<=2*dt&&!p.Gripping&&p.Phase==Phase.Idle,"Cursor grab/release failed: "+kind);
                    p.Begin(Job.Chase,area,cursor);for(n=0;n<900&&p.Phase!=Phase.Idle;n++)p.Update(dt,area,cursor);
                    Need(!p.Gripping&&p.Phase==Phase.Idle,"Chase timeout");
                    p.Begin(Job.Fetch,area,cursor);bool carried=false;
                    Need(p.Target.X<0||p.Target.X>area.Width||p.Target.Y<0||p.Target.Y>area.Height,"Pickup must be off screen");
                    for(n=0;n<2000&&p.NotesDelivered==0;n++){p.Update(dt,area,cursor);carried|=p.Carrying;}
                    Need(carried&&p.NotesDelivered==1&&!p.Carrying,"Fetch/drop failed: "+kind);
                    Need(p.Marks.Count==0,"Expired marks retained");
                    p.Begin(Job.Tug,area,cursor);p.Stop();Need(!p.Gripping&&p.Phase==Phase.Idle,"Cancel failed");
                    p.Stop();
                    for(n=0;n<6000;n++){p.Update(dt,area,cursor,false,false);Need(p.Job==Job.Wander,"Quiet mode started an antic");}
                }
            }
        }
        static void CheckFastFeet(){
            var bounds=new Size(520,360);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var runner=new Pet(kind,new V(260,185),71);V aim=new V();
                int startingSteps=runner.Steps;
                for(int tick=0;tick<1500;tick++){
                    if(tick%180==0){
                        aim=new V((tick/180)%2==0?470:50,(tick/180)%3==0?305:65);
                        runner.Begin(Job.Chase,bounds,aim);
                    }
                    runner.Update(.01,bounds,aim,false,false);
                    foreach(Foot foot in runner.Feet)
                        Need((foot.Pos-runner.Attach(foot.Offset.X,foot.Offset.Y,0)).Length<34,"Foot stranded in a fast turn: "+kind+" tick "+tick+" gap "+(foot.Pos-runner.Attach(foot.Offset.X,foot.Offset.Y,0)).Length+" phase "+runner.Phase+" age "+foot.Age);
                }
                runner.Stop();runner.IdleTime=4;
                for(int i=0;i<100;i++)runner.Update(.01,bounds,aim,false,false);
                Need(runner.Steps>startingSteps+12&&runner.Feet.TrueForAll(f=>f.Age<0&&
                    (f.Pos-runner.Attach(f.Offset.X,f.Offset.Y,0)).Length<12),"Feet failed to settle: "+kind);
            }
        }
        static void CheckShellIcons(){
            string folder=NewTestFolder();
            try{
                var rng=new Random(41);var recent=new HashSet<string>();
                Need(DesktopFind.PickIcon(folder,rng,recent)==null,"Empty folder invented an item");
                string png=Path.Combine(folder,"painting.png");
                using(var b=new Bitmap(12,8)){using(var g=Graphics.FromImage(b))g.Clear(Color.DarkOrange);b.Save(png,System.Drawing.Imaging.ImageFormat.Png);}
                using(var picked=DesktopFind.PickIcon(folder,rng,recent))Need(picked!=null&&picked.Image.GetPixel(8,8).ToArgb()==Color.DarkOrange.ToArgb(),"Photo in a folder was not collected as a small image");
                File.Delete(png);
                string app=Path.Combine(folder,"test pet.exe"),note=Path.Combine(folder,"记录.txt");
                File.Copy(typeof(Checks).Assembly.Location,app);File.WriteAllText(note,"sample");
                using(var appIcon=NestIcon.Read(app))using(var noteIcon=NestIcon.Read(note)){
                    Need(appIcon!=null&&noteIcon!=null&&appIcon.Key!=noteIcon.Key,"Different real icons collapsed");
                    recent.Add(noteIcon.Key);
                    using(var pick=DesktopFind.PickIcon(folder,rng,recent)){
                        Need(pick!=null&&pick.Key==appIcon.Key,"Folder did not produce its unseen actual icon");
                        File.Delete(app);Need(pick.Image.Width>0,"Snapshot depended on source file");
                    }
                    using(var second=DesktopFind.PickIcon(folder,rng,recent))
                        Need(second!=null&&second.Key==noteIcon.Key,"Folder change or repeat fallback failed");
                }
                File.Delete(note);
                string red=Path.Combine(folder,"first.ico"),blue=Path.Combine(folder,"second.ico");
                using(var output=File.Create(red))SystemIcons.Error.Save(output);
                using(var output=File.Create(blue))SystemIcons.Information.Save(output);
                recent.Clear();
                using(var first=DesktopFind.PickIcon(folder,rng,recent)){
                    Need(first!=null,"Custom ICO art not decoded");recent.Add(first.Key);
                    using(var other=DesktopFind.PickIcon(folder,rng,recent))
                        Need(other!=null&&first.Key!=other.Key,"Distinct ICO files produced one generic icon");
                }
            }finally{foreach(var file in Directory.GetFiles(folder))File.Delete(file);Directory.Delete(folder);}
        }
        static void CheckNestMemory(){
            string dir=NewTestFolder(),source=Path.Combine(dir,"original.ico");
            var area=new Size(420,280);
            var crow=new Pet(PetKind.Crow,new V(140,100),15);
            var restored=new Pet(PetKind.Crow,new V(140,100),16);
            try{
                using(var output=File.Create(source))SystemIcons.Information.Save(output);
                byte[] original=File.ReadAllBytes(source);
                var memory=new NestMemory(dir);
                for(int i=0;i<Pet.NestCapacity;i++){
                    var icon=NestIcon.Read(source);
                    Need(icon!=null&&icon.Image.Size==new Size(16,16),"Unexpected nest icon size");
                    crow.ForageAt(new V(80,60),icon,area);
                    bool rested=false;
                    for(int tick=0;tick<4000&&crow.Phase!=Phase.Idle;tick++){crow.Update(.01,area,crow.Pos,false,false);rested|=crow.Act==HabitatAct.NestRest&&crow.Phase==Phase.AtTarget;}
                    Need(rested==(i>=2),"Crow must rest exactly when its nest has at least three finds");
                    memory.SaveIfChanged(crow);
                }
                string save=Path.Combine(dir,"crow-nest.bin");byte[] saved=File.ReadAllBytes(save);
                Need(saved.Length<=8210&&crow.Finds.Count==8,"Oversize or incomplete nest");
                Need(Convert.ToBase64String(original)==Convert.ToBase64String(File.ReadAllBytes(source)),"Source icon changed");
                File.Delete(source);
                string key=crow.Finds[0].Key;int color=crow.Finds[0].Image.GetPixel(8,8).ToArgb();crow.ClearNest();
                new NestMemory(dir).Restore(restored);
                Need((crow.Nest(area)-restored.Nest(area)).Length<.1,"Lost saved nest location");
                Need(restored.Finds.Count==8&&restored.Finds.TrueForAll(i=>i.Key==key&&i.Image.GetPixel(8,8).ToArgb()==color),
                    "Nest did not survive restart and removal of original");
                restored.Finds[0].ReleaseImage();Need(restored.Finds[0].Image.GetPixel(8,8).ToArgb()==color,"Hidden icon lost");
                restored.Finds[0].Dispose();restored.Finds[0]=null;restored.NestVersion++;
                var next=new NestMemory(dir);next.SaveIfChanged(restored);next.Restore(crow);
                Need(crow.Finds.Count==8&&crow.Finds[0]==null&&crow.Finds[1].Key==key,"Twig order was lost");
                File.WriteAllBytes(save,new byte[]{78,83,84,49,1,1});
                next.Restore(crow);
                Need(crow.Finds.Count==8,"Partial save replaced live nest");
            }finally{
                crow.ClearNest();restored.ClearNest();
                foreach(string path in Directory.GetFiles(dir))File.Delete(path);
                Directory.Delete(dir);
            }
        }
        static void CheckTunnelMemory(Size area){
            var original=new Pet(PetKind.Rat,new V(210,175),129);
            original.Begin(Job.Habitat,area,original.Pos);
            for(int tick=0;tick<5000&&original.Act!=HabitatAct.RestInside;tick++)
                original.Update(.01,area,original.Pos,false,false);
            Need(original.HasHole&&original.HasTunnelExit&&original.Act==HabitatAct.RestInside,
                "A newly built tunnel has two mouths before the rat disappears");
            bool entry=original.UsingTunnelExit;
            using(var bytes=new MemoryStream()){
                using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true))original.WriteHome(writer,area);
                bytes.Position=0;
                var resized=new Size(840,510);
                var restored=new Pet(PetKind.Rat,new V(185,140),223);
                using(var reader=new BinaryReader(bytes,System.Text.Encoding.UTF8,true))restored.ReadHome(reader,resized);
                Need(restored.HasHole&&restored.HasTunnelExit&&restored.BurrowScale==0&&restored.UsingTunnelExit==entry,
                    "Saved underground traversal retains both openings and the entrance");
                for(int tick=0;tick<1000&&restored.Act!=HabitatAct.LeaveHole;tick++)
                    restored.Update(.01,resized,restored.Pos,false,false);
                Need(restored.Act==HabitatAct.LeaveHole&&restored.UsingTunnelExit!=entry&&
                    (restored.Pos-restored.Hole(resized)).Length<49,
                    "A saved rat emerges from its other opening on the resized screen");
            }
            using(var bytes=new MemoryStream()){
                using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true)){
                    writer.Write(1);writer.Write((byte)PetKind.Rat);
                    writer.Write(true);writer.Write(true);writer.Write(.16);writer.Write(false);
                    writer.Write(false);writer.Write(0d);writer.Write(0d);
                    writer.Write(false);writer.Write(0d);writer.Write(0d);writer.Write(false);
                }
                bytes.Position=0;
                var legacy=new Pet(PetKind.Rat,new V(170,160),87);
                using(var reader=new BinaryReader(bytes,System.Text.Encoding.UTF8,true))legacy.ReadHome(reader,area);
                Need(legacy.HasHole&&!legacy.HasTunnelExit&&Math.Abs(legacy.Hole(area,false).Y-area.Height*.16)<.01,
                    "A legacy single opening retains its old location");
                legacy.Begin(Job.Habitat,area,legacy.Pos);
                for(int tick=0;tick<5000&&legacy.Phase!=Phase.Idle;tick++)legacy.Update(.01,area,legacy.Pos,false,false);
                Need(legacy.HasTunnelExit&&legacy.Phase==Phase.Idle,"A legacy rat builds its missing second opening");
            }
        }


        static void CheckHabitatTrips(){
            var area=new Size(680,430);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                if(kind==PetKind.Crow)continue;
                var p=new Pet(kind,new V(205,180),104);
                for(int visit=0;visit<2;visit++){
                    p.Begin(Job.Habitat,area,p.Pos);var seen=new HashSet<HabitatAct>();bool inside=false;
                    V entered=new V(),emerged=new V();
                    for(int i=0;i<5000&&p.Phase!=Phase.Idle;i++){
                        if(p.Act==HabitatAct.EnterHole)entered=p.Hole(area);
                        if(p.Act==HabitatAct.LeaveHole)emerged=p.Hole(area);
                        seen.Add(p.Act);inside|=p.BurrowScale==0;p.Update(.01,area,p.Pos,false,false);
                    }
                    Need(p.Phase==Phase.Idle,"Unfinished habitat visit "+kind);
                    if(kind==PetKind.Dog)Need(visit==0?seen.Contains(HabitatAct.Bury)&&p.HasBurial:seen.Contains(HabitatAct.Chew)&&!p.HasBurial,"Bone retrieval");
                    if(kind==PetKind.Rat)Need(inside&&p.HasHole&&p.HasTunnelExit&&seen.Contains(HabitatAct.LeaveHole)&&
                        Math.Abs(entered.X-emerged.X)>area.Width*.8,"Rat must disappear into one mouth and emerge from the other");
                    if(kind==PetKind.Cat)Need(seen.Contains(HabitatAct.CatNap),"Missing nap");
                }
            }
            CheckTunnelMemory(area);
            var edges=new HashSet<int>();int angled=0;
            for(int seed=0;seed<48;seed++){
                var p=new Pet(PetKind.Cat,new V(280,200),seed);p.Begin(Job.Fetch,area,p.Pos);p.MouthCarry=false;
                V edge=p.Target;edges.Add(edge.X<0?0:edge.X>area.Width?1:edge.Y<0?2:3);
                for(int i=0;i<3500&&!p.Carrying;i++)p.Update(.01,area,p.Pos,false,false);
                Need(p.Carrying,"Unreachable pickup edge");V d=p.Target-p.Pos;
                if(Math.Abs(d.X)>30&&Math.Abs(d.Y)>30)angled++;
            }
            Need(edges.Count==4&&angled>=42,"Paper paths collapsed to one direction");
            var dry=new Pet(PetKind.Crow,new V(130,130),1,()=>Season.Winter);
            dry.Begin(Job.SeasonalPlay,area,dry.Pos);Need(dry.Phase==Phase.Idle&&dry.Marks.Count==0&&dry.Particles.Count==0,"Snow without outside snowfall");
            Need(Outdoor.SnowCode(71)&&Outdoor.SnowCode(86)&&!Outdoor.SnowCode(61)&&!Outdoor.SnowCode(0),"Weather classification");
        }
        static void CheckNewActivities(){CheckHabitatTrips();
            CheckFastFeet();
            var boundsForIcon=new Size(560,340);
            var forager=new Pet(PetKind.Crow,new V(210,160),15);
            foreach(var icon in new[]{new V(18,15),new V(530,100),new V(230,150)}){
                var material=NestIcon.Read(typeof(Checks).Assembly.Location);
                Need(material!=null,"Missing shell icon");
                forager.ForageAt(icon,material,boundsForIcon);
                bool searched=false,retrieved=false;double searchTime=0,maxGap=0;
                for(int i=0;i<2500&&forager.Phase!=Phase.Idle;i++){
                    forager.Update(.01,boundsForIcon,icon,false,false);
                    if(forager.Job==Job.Rummage){searched=true;searchTime+=.01;}
                    if(forager.Job==Job.BringTwig){Need(searched,"Found item before rummaging");retrieved=true;}
                    foreach(var foot in forager.Feet)maxGap=Math.Max(maxGap,(foot.Pos-forager.Attach(foot.Offset.X,foot.Offset.Y,0)).Length);
                }
                Need(maxGap<32&&searchTime>1.5&&retrieved&&forager.Finds[forager.Finds.Count-1]==material,"Crow forage or stride failed");
            }
            forager.ForageAt(new V(80,55),NestIcon.Read(typeof(Checks).Assembly.Location),boundsForIcon);forager.Stop();
            Need(forager.NestSticks==3,"Cancelled trip generated loot");
            forager.ClearNest();
            CheckShellIcons();
            CheckNestMemory();
            CheckNestLayout();
            var art=new PaperArt();int previous=0;
            for(int deck=0;deck<3;deck++){
                var backgrounds=new HashSet<int>();
                for(int i=0;i<6;i++)using(Bitmap card=art.Next()){
                    int color=card.GetPixel(0,0).ToArgb();
                    Need(backgrounds.Add(color)&&previous!=color,"Repeated picture in shuffled illustration deck");
                    previous=color;
                }
            }
            var bounds=new Size(720,420);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(240,215),48);
                pet.Begin(Job.FindTwig,bounds,pet.Pos);
                if(kind!=PetKind.Crow){Need(pet.Job==Job.Wander,"Other animal started building nest");continue;}
                for(int trip=0;trip<9;trip++){
                    pet.ForageAt(new V(86+trip*4,76),null,bounds);bool lifted=false,woven=false;
                    for(int i=0;i<2600&&pet.Phase!=Phase.Idle;i++){
                        pet.Update(.01,bounds,pet.Pos,false,false);
                        lifted|=pet.Job==Job.BringTwig;woven|=pet.Job==Job.Weave;
                    }
                    Need(lifted&&woven&&pet.NestSticks==Math.Min(8,trip+1),"Nest failed to grow one twig per trip");
                }
            }
        }
        static void CheckNestLayout(){
            for(int i=1;i<Pet.NestCapacity;i++){
                V gap=Pet.NestSlot(i)-Pet.NestSlot(i-1);
                Need(Math.Abs(gap.X)<=10&&Math.Abs(gap.Y)<=8,"Nest skips a neighboring slot");
            }
            var center=new V(40,30);
            using(var painter=new Painter())
            using(var image=new Bitmap(80,60))
            using(var g=Graphics.FromImage(image)){
                var finds=new List<NestIcon>{null,null};
                painter.DrawNest(g,center,finds);
                Need(image.GetPixel(40,30).A==0,"Two finds look like a completed roost");
                finds.Add(null);
                painter.DrawNest(g,center,finds);
                Need(image.GetPixel(40,30).A==255&&image.GetPixel(40,41).A==255,
                    "Three finds did not create a bed with a front rim");
            }
        }
        static void CheckWinter(){
            Need(!Seasons.SnowDate(new DateTime(2026,11,28))&&Seasons.SnowDate(new DateTime(2026,11,29))&&
                Seasons.SnowDate(new DateTime(2028,2,29))&&!Seasons.SnowDate(new DateTime(2027,3,1)),"Winter boundaries");
            Need(WinterWeather.GroundAlpha(.4,.94,24)>WinterWeather.GroundAlpha(.4,.94,4)&&
                WinterWeather.GroundAlpha(.4,.94,24)>WinterWeather.GroundAlpha(.4,.45,24),"Snow gradient or accumulation");
            var area=new Size(580,360);var pets=Trio();var dog=new Pet(PetKind.Dog,new V(105,170),29);
            dog.SnowUnderfoot=true;dog.Approach(Job.Prop,new V(280,170),new V(300,170),area);
            for(int i=0;i<420;i++)dog.Update(.01,area,new V(),false,false);
            Need(dog.Feet.Count==4&&dog.Marks.Count>6&&dog.Marks.TrueForAll(m=>m.Snow),"Snow tracks on ordinary movement");
            for(int i=0;i<1000;i++)dog.Update(.01,area,new V(),false,false);
            Need(dog.Marks.Count==0,"Snow tracks failed to fade");
            pets.Add(dog);dog.Stop();
            foreach(Pet p in pets){if(p==dog)continue;var yard=new Playground(17);
                Need(yard.TryPair(pets,q=>q==p||q==dog,area,1,true),"Dog social pairing");yard.EndPair();}
            var ball=new DeskItem(ItemKind.Ball,dog.Pos);Need(ball.Interest(dog)>0,"Dog ball preference");
        }
        static List<Pet> Trio(){
            return new List<Pet>{
                new Pet(PetKind.Rat,new V(148,117),11),new Pet(PetKind.Cat,new V(195,111),22),
                new Pet(PetKind.Crow,new V(172,156),33)};
        }
        static void CheckPlayground(){
            var area=new Size(420,280);V cursor=new V(100,80);
            var prefs=new PetOptions();var rng=new Random(77);
            for(int i=0;i<200;i++){double t=prefs.Interval(rng,2);Need(t>=20&&t<=40,"Configured interval bounds");}
            using(var art=new ItemArt())using(var canvas=new Bitmap(200,120))using(var g=Graphics.FromImage(canvas)){
                foreach(ItemKind kind in Enum.GetValues(typeof(ItemKind))){
                    art.Draw(g,kind,50,50,2,30);var yard=new Playground(41);var pets=Trio();
                    var item=yard.Add(kind,new V(185,155),area);
                    bool visited=false;
                    for(int i=0;i<1600&&yard.Items.Count>0&&item.Uses<3;i++){
                        yard.Tick(.01,pets,p=>true,area,null);
                        foreach(var p in pets)p.Update(.01,area,cursor,false,false);
                        if(item.Visitor!=null){
                            visited=true;Need(item.Interest(item.Visitor)>0,"Incorrect species");
                            if(i==40){yard.Cancel(item.Visitor);Need(item.Visitor==null,"Interrupted item claim");}
                        }
                    }
                    Need(visited&&item.Uses>0,"Unreachable item "+kind);
                    if(item.Food)Need(yard.Items.Count==0&&item.Uses==3,"Food portions "+kind);
                    else Need((item.Pos-new V(185,155)).Length>4,"Toy did not roll "+kind);
                    yard.ClearItems();Need(pets.TrueForAll(p=>p.Job!=Job.Prop),"Clear stranded pet");
                }
            }
            foreach(PairGame game in Enum.GetValues(typeof(PairGame))){
                var pets=Trio();var pair=new PairPlay(pets[0],pets[2],game,area,game==PairGame.Tag?pets[1]:null);
                bool hopped=false;V start=pair.ToyPos;bool passed=false;
                while(pair.Advance(.01,area)){
                    foreach(var p in pets)p.Update(.01,area,cursor,false,false);
                    hopped|=pair.A.PlayHop>2||pair.B.PlayHop>2;passed|=(pair.ToyPos-start).Length>8;
                }
                Need(pair.Stage==4&&pair.Age<24,"Incomplete pair choreography "+game);
                if(game==PairGame.Tussle)Need(hopped,"Tussle poses missing");
                if(game==PairGame.Pass)Need(passed,"Pair toy did not move");
                pair.End();Need(pets.TrueForAll(p=>!p.Directed),"Pair did not finish");
            }
            var group=Trio();var garden=new Playground(3);
            Predicate<Pet> two=p=>p.Kind!=PetKind.Rat;
            Need(!garden.TryPair(group,two,area,0,false),"Quiet mode initiated play");
            Need(garden.TryPair(group,two,area,1,false),"Visible pair should play");
            garden.Cancel(group[1]);Need(garden.Pair==null&&group[2].Job==Job.Wander,"Partner not released");
            Need(!garden.TryPair(group,two,area,1,false),"Immediate rematch");
            group[1].Begin(Job.Fetch,area,cursor);
            Need(!garden.TryPair(group,two,area,2,true),"Interrupted delivery");
        }
    }
}
