using System;
using System.Drawing;
using System.IO;
using System.Linq;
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
            playback.HoldSeconds=9;
            playback.Tick(continuation+2.7,both);
            Need(playback.Current==monologue&&!playback.Popped,"Rat must wait until the Crow's last glyph appears");
            finished=TypePacket(playback,continuation+2.71,both);
            playback.Tick(finished+8.99,both);
            Need(playback.Current==monologue&&!playback.Popped&&playback.ShownText(finished+8.99)==playback.FullText,
                "The entire Crow rant stays visible for the configured reading time before a pop");
            playback.Tick(finished+9,both);
            Need(playback.Current==rat&&playback.Popped&&playback.Previous==null&&playback.InterruptedSpeaker==PetKind.Crow,
                "Rat still pops the Crow's extended rant after its reading time");
            playback.HoldSeconds=ChatPlayback.DefaultHoldSeconds;
            var reply=new ChatLine(PetKind.Rat,rat.Text);
            playback.Play(new[]{opening,monologue,reply},0);
            continuation=TypePacket(playback,.01,both)+.17;
            playback.Tick(continuation,both);
            playback.Tick(continuation+2.7,both);
            Need(playback.Current==monologue&&!playback.Popped,"An ordinary Rat reply must not pop a long Crow turn");
            finished=TypePacket(playback,continuation+2.71,both);
            playback.Tick(finished+.63,both);
            Need(playback.Current==reply&&!playback.Popped&&playback.PreviousText==opening.Text+" "+monologue.Text,
                "The full Crow turn stays readable during an ordinary reply");
            playback.Tick(finished+5.99,both);
            Need(playback.Previous==monologue,"A long Crow turn keeps its full reading time");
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
            foreach(string opening in new[]{
                "I noticed the mug falling and I have several long explanations. Here comes another one.",
                "杯子已经掉下去好一会儿了，但是我还要把后面没说完的话全部讲完。第二句不应该出来。"}){
                var remarks=new List<ChatLine>();
                string overlong=json.Serialize(new {speaker="rat",text=opening,interrupt=false});
                string repeated=json.Serialize(new {speaker="rat",text="I have even more to say.",interrupt=false});
                string frame="data: "+json.Serialize(new {event_type="step.delta",delta=new {type="text",text="["+overlong+","+first+","+repeated+"]"}})+"\n\n";
                using(var source=new StringReader(frame+end))
                    GeminiChat.ReadStream(source,cast,remarks.Add,System.Threading.CancellationToken.None);
                Need(remarks.Count==2&&remarks[0].Speaker==PetKind.Rat&&remarks[1].Speaker==PetKind.Crow,
                    "Rat opens with one packet and has no second turn");
                string shortText=remarks[0].Text;
                Need(opening[0]=='杯'?shortText.Length<=16:shortText.Split(' ').Length<=8,
                    "An overlong model opening must be bounded before playback");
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
                Need(voice.Contains("乌鸦话密")&&voice.Contains("老鼠整场只开口一次")&&!voice.Contains("猫像刚睡醒"),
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
                const string phrase="Small parts move before the longer word arrives at the bottom of the bubble.";
                Size initial=pixel.SizeFor("Small parts",230,240,false,phrase);
                Size next=pixel.SizeFor("Small parts move before the longer",230,240,false,phrase);
                Size earlier=pixel.SizeFor("Small parts move before the longer",230,240,true,phrase);
                Need(initial.Height<next.Height&&earlier==next,"A second bubble cannot reflow already typed words");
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

        static void CheckBiteSprint(){
            Size area=new Size(1000,600);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(330,220),kind==PetKind.Dog?9:1);
                pet.Head=pet.Body=0;pet.AfterCursorBite();
                for(int i=0;i<89;i++)
                    pet.Update(.01,area,new V(222+Math.Max(0,i-60)*2,210),false,false);
                double middle=0,late=0;
                for(int i=0;i<300;i++){
                    V before=pet.Pos;
                    pet.Update(.01,area,new V(278,210),false,false);
                    double step=(pet.Pos-before).Length;
                    if(i>=50&&i<150)middle+=step;
                    if(i>=225)late+=step;
                    Need((pet.Pos-Pet.Keep(pet.Pos,area)).Length<.001,"Bite sprint crossed the desk edge");
                }
                Need(middle>200&&late/.75<middle*.5,"Missing sustained burst or recovery for "+kind);
            }
        }
        static void CheckAfterPrank(){
            Size area=new Size(540,320);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                V start=new V(210,153);
                var pet=new Pet(kind,start,733);
                pet.AfterPrank();
                for(int i=0;i<60;i++)pet.Update(.01,area,start+new V(-108,-10),false,false);
                for(int i=0;i<28;i++)pet.Update(.01,area,start+new V(-108+i*2,-10),false,false);
                bool greeting=pet.Greeting;
                Need(pet.Job==Job.AfterPrank&&pet.Phase!=Phase.AtTarget&&(greeting||(pet.Target-start).Length>30),"Missing response "+kind);
                for(int i=0;i<800;i++){
                    pet.Update(.01,area,start+new V(-52,-10),false,false);
                    Need((pet.Pos-Pet.Keep(pet.Pos,area)).Length<.001,"Fled outside desk");
                    if(pet.Job!=Job.AfterPrank)break;
                }
                Need(pet.Job==Job.Wander&&(greeting||(pet.Pos-start).Length>50),"Did not settle "+kind);
                foreach(int mode in new[]{0,1,2}){
                    pet=new Pet(kind,start,933);pet.AfterPrank();
                    for(int i=0;i<470&&pet.Job==Job.AfterPrank;i++){
                        V cursor=mode==0?start-new V(20,10):mode==1?start+new V(-230+i*24,-10):start+new V(-108+Math.Min(i,45)*2,-10);
                        pet.Update(.01,area,cursor,false,false,mode!=2);
                        Need((pet.Pos-start).Length<.001,"Evaded a still, passing, or unavailable cursor");
                    }
                    Need(pet.Job==Job.Wander,"Never relaxed without pursuit");
                }
                pet=new Pet(kind,new V(488,158),33);pet.AfterPrank();
                for(int i=0;i<55;i++)pet.Update(.01,area,new V(385,148),false,false);
                for(int i=0;i<29;i++)pet.Update(.01,area,new V(385+i*2,148),false,false);
                Need(pet.Greeting||Math.Abs(pet.Target.Y-158)>30,"Did not escape along a blocked edge "+kind);
                pet.Stop();Need(pet.Job==Job.Wander&&pet.PickupAngle==0,"Catch left flight active");
            }
            foreach(bool stolen in new[]{false,true}){
                var pet=new Pet(PetKind.Crow,new V(185,140),755);
                pet.PickUpPaper(new V(215,156),area,false,stolen);
                for(int i=0;i<2400&&pet.NotesDelivered==0;i++)pet.Update(.01,area,new V(50,50),false,false);
                Need(pet.NotesDelivered==1&&(pet.Job==Job.AfterPrank)==stolen,"Wrong reaction to moving a paper");
            }
        }
        static void CheckEscapeTracks(){
            var area=new Size(620,340);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(151,175),101);
                pet.Begin(Job.Mud,area,pet.Pos);
                for(int i=0;i<2200&&(pet.Job!=Job.Mud||pet.Pos.X<49);i++)
                    pet.Update(.01,area,new V(),false,false);
                Need(pet.Job==Job.Mud&&pet.Marks.Count>0,"Wet feet never entered the desk");
                int left=0;foreach(Foot foot in pet.Feet)left+=foot.Coating;
                var clean=new Pet(kind,pet.Pos,101);
                V start=pet.Pos;
                pet.AfterPrank();clean.AfterPrank();
                int stamps=0;bool redirected=false;
                V cut=new V(),goal=new V();
                for(int i=0;i<410;i++){
                    V cursor=start+new V(-96+Math.Min(35,Math.Max(0,i-35))*1.65,-9);
                    if(i==103){cut=pet.Pos+new V(67,-34);goal=pet.Target;}
                    if(i>=103)cursor=cut+new V(-1.4,.66)*Math.Min(35,i-103);
                    Phase beforePhase=pet.Phase;int before=pet.Marks.Count;
                    pet.Update(.01,area,cursor,false,false);clean.Update(.01,area,cursor,false,false);
                    if(i>103&&beforePhase==Phase.Move&&pet.Phase==Phase.Move&&(pet.Target-goal).Length>38)redirected=true;
                    for(int n=before;n<pet.Marks.Count;n++){
                        var mark=pet.Marks[n];stamps++;
                        Need(pet.Feet.Exists(f=>f.Age<0&&(f.Pos-mark.Pos).Length<.01),"Floating print");
                    }
                }
                Need(redirected,"Did not turn away from an interception "+kind);
                Need(clean.Marks.Count==0&&stamps>0&&stamps<=left,"Dirt appeared without contact or outlasted its supply");
            }
        }
        static void CheckGreetings(){
            Size area=new Size(540,320);int welcomed=0,startled=0;
            for(int seed=0;seed<42;seed++){
                V start=new V(275,164);var dog=new Pet(PetKind.Dog,start,seed);dog.AfterPrank();
                V cursor=start+new V(-106,-8);
                for(int i=0;i<55;i++)dog.Update(.01,area,cursor,false,false);
                for(int i=0;i<28;i++){cursor.X+=2;dog.Update(.01,area,cursor,false,false);}
                if(!dog.Greeting){
                    Need(dog.Job==Job.AfterPrank&&dog.Target.X>start.X,"Startled dog did not withdraw");
                    startled++;continue;
                }
                welcomed++;int sides=0;
                for(int i=0;i<800&&dog.Greeting;i++){
                    dog.Update(.01,area,cursor,false,false);
                    V radial=dog.Pos-cursor;
                    if(radial.Length>15)sides|=1<<((radial.X>=0?1:0)+(radial.Y>=0?2:0));
                    Need(!dog.Gripping&&dog.Job!=Job.Tug,"Greeting moved the pointer");
                }
                Need(sides==15&&!dog.Greeting&&dog.Job==Job.Wander,"Dog failed to circle and settle "+seed);
            }
            Need(welcomed>30&&startled>0,"Missing alternate greeting");
            foreach(bool withdraw in new[]{true,false}){
                var cat=new Pet(PetKind.Cat,new V(171,143),101);
                cat.Head=cat.Body=.1;cat.AfterPrank();bool watched=false,dodged=false;
                V planted=new V(),intercept=new V();int crossing=-1;
                for(int i=0;i<320;i++){
                    V mouse=new V(75+Math.Min(40,Math.Max(0,i-36))*1.4,130);
                    // Put the cursor ahead of the running cat, whatever its current sprint speed.
                    if(crossing<0&&cat.Phase==Phase.Move&&cat.Pos.X>244){
                        crossing=i;intercept=cat.Pos+new V(96,-10);
                    }
                    if(crossing>=0)mouse=intercept-new V(Math.Min(i-crossing,42)*2.2,0);
                    if(watched&&withdraw)mouse=new V(490,80);
                    cat.Update(.01,area,mouse,false,false);
                    if(!watched&&crossing>=0&&cat.Job==Job.AfterPrank&&cat.Phase==Phase.AtTarget){watched=true;planted=cat.Pos;}
                    if(watched&&!withdraw&&(cat.Pos-planted).Length>22)dodged=true;
                    if(watched&&withdraw&&cat.Job==Job.Wander)break;
                }
                Need(watched&&(withdraw?cat.Job==Job.Wander&&(cat.Pos-planted).Length<1:dodged),"Cat did not read the interception");
            }
            var rat=new Pet(PetKind.Rat,new V(170,143),101);rat.AfterPrank();
            for(int i=0;i<320;i++){
                V pointer=new V(75+Math.Min(42,Math.Max(0,i-35))*1.6,130);
                rat.Update(.01,new Size(420,250),pointer,false,false);
            }
            Need(rat.Pos.Y>214||rat.Pos.Y<56||rat.Pos.X<56||rat.Pos.X>363,"Rat did not reach cover along the desk edge");
        }
        static void CheckCarrySilhouette(){
            using(var painter=new Painter())using(var upright=new Bitmap(150,150))using(var carried=new Bitmap(150,150))
            using(var a=Graphics.FromImage(upright))using(var b=Graphics.FromImage(carried)){
                foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                    var p=new Pet(kind,new V(76,98),21);p.Head=p.Body=0;
                    a.Clear(Color.SlateGray);b.Clear(Color.SlateGray);
                    painter.DrawLifted(a,p,0,.3,0);painter.DrawLifted(b,p,1,.3,0);
                    int lift=kind==PetKind.Dog?15:kind==PetKind.Cat?24:kind==PetKind.Crow?21:19;
                    int pixels=0;
                    // The entire top half of the torso must survive a straight lift pixel for pixel.
                    for(int y=45;y<84;y++)for(int x=25;x<127;x++){
                        int src=upright.GetPixel(x,y).ToArgb();
                        if(src!=Color.SlateGray.ToArgb())pixels++;
                        Need(src==carried.GetPixel(x,y-lift).ToArgb(),"Straight pickup stretched "+kind);
                    }
                    Need(pixels>25,"Empty held silhouette: "+kind);
                }
            }
        }
        static void CheckDizzy(){
            using(var painter=new Painter())using(var plain=new Bitmap(132,132))using(var spiral=new Bitmap(132,132))
            using(var a=Graphics.FromImage(plain))using(var b=Graphics.FromImage(spiral)){
                foreach(PetKind kind in Enum.GetValues(typeof(PetKind)))foreach(double yaw in new[]{0.0,Math.PI*.5,Math.PI,-Math.PI*.5}){
                    var p=new Pet(kind,new V(66,75),21);p.Head=p.Body=yaw;
                    a.Clear(Color.SlateGray);b.Clear(Color.SlateGray);painter.Draw(a,p);
                    p.Shaken=true;painter.Draw(b,p);int count=0;
                    for(int y=0;y<132;y++)for(int x=0;x<132;x++){
                        Color pixel=spiral.GetPixel(x,y);
                        if(pixel.ToArgb()==plain.GetPixel(x,y).ToArgb())continue;
                        count++;
                        if(kind==PetKind.Rat)Need(pixel.ToArgb()==Color.Black.ToArgb(),"Rat spiral added a backing");
                        if(kind==PetKind.Cat||kind==PetKind.Crow){
                            bool native=pixel==Color.FromArgb(182,189,195)||pixel==Color.FromArgb(53,60,70)||pixel==Color.FromArgb(32,38,46);
                            bool stroke=pixel.ToArgb()==Color.Black.ToArgb()||kind==PetKind.Crow&&pixel==Color.FromArgb(135,146,155);
                            Need(stroke||native,"Unexpected dizzy eye fill for "+kind);
                        }
                    }
                    Need(yaw==-Math.PI*.5?count==0:count>0,"Draw spirals only for visible eyes: "+kind);
                    p.Shaken=false;b.Clear(Color.SlateGray);painter.Draw(b,p);
                    for(int y=0;y<132;y++)for(int x=0;x<132;x++)
                        Need(spiral.GetPixel(x,y)==plain.GetPixel(x,y),"Restored pose lost its ordinary eye");
                }
            }
            var gesture=new CarryShake();
            var start=new V(120,110);
            foreach(V travel in new[]{new V(34,0),new V(0,34),new V(25,25)}){
                gesture.Begin(start,0);
                for(int i=1;i<=9;i++)gesture.Sample(start+travel*i,i*.07);
                Need(!gesture.Triggered,"Straight drag caused dizziness");
                gesture.Begin(start,0);
                for(int i=1;i<=8;i++)gesture.Sample(start+travel*(i%2),i*.55);
                Need(!gesture.Triggered,"Slow placing caused dizziness");
                gesture.Begin(start,0);
                for(int i=1;i<=4;i++)gesture.Sample(start+travel*(i%2),i*.09);
                Need(gesture.Triggered,"Repeated shake was missed");
            }
            gesture.Begin(start,0);
            for(int i=1;i<30;i++)gesture.Sample(start+new V(i%2*2,0),.01*i);
            Need(!gesture.Triggered,"Jitter caused dizziness");
            Size world=new Size(500,300);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var p=new Pet(kind,start,71);p.BeginDizzy();
                for(int i=0;i<98;i++)p.Update(.01,world,start,false,false);
                Need(p.Steps>0&&(p.Pos-start).Length>12,"No stumbling steps");
                V down=p.Pos;
                for(int i=1;i<=426;i++){
                    p.Update(.01,world,start,false,false);
                    Need((p.Pos-down).Length<1,"Dizzy pet slid across the desk");
                    var pose=new FallPose(p);
                    if(kind!=PetKind.Crow){
                        var paw=p.Feet.Find(foot=>foot.Offset.X>0);
                        double target=pose.FrontFootTarget(p,paw);
                        Need(target<=paw.Offset.X+2,"Front paw reached beyond its short contact");
                        if(i==62){
                            Need(target<paw.Offset.X-1&&pose.Chest>pose.Hips+.55,"Torso did not tip past the front feet");
                            V chest=p.Attach(8,0,14);
                            Need(pose.Offset(p,chest.X).X*Math.Cos(p.Body)>3,"Torso failed to move in the facing direction");
                        }
                    }
                    if(i==35)Need(pose.Forepaw>pose.Hindpaw+.5,"Paws failed to brace in sequence");
                    if(i>=116&&i<=275)
                        Need(p.Job==Job.Dizzy&&pose.Hips>.99&&pose.Chest>.99,"Pet rose too soon");
                    if(i==350)Need(pose.Head<.01&&pose.Hips>.98&&pose.Chest<.5,"Pet stood up in one piece");
                    if(i<424)Need(p.Job==Job.Dizzy,"Recovery ended mid-animation");
                }
                Need(p.Job==Job.Wander&&p.Phase==Phase.Idle&&!p.Shaken,"Pet did not recover");
            }
        }
        public static void Run(){
            CheckCarrySilhouette();CheckDizzy();
            CheckGreetings();
            CheckEscapeTracks();
            CheckAfterPrank();CheckBiteSprint();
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
            CheckCallPoses();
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
        static void CheckCallPoses(){
            using(var paint=new Painter())foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(85,66),71);
                foreach(double yaw in new[]{0.0,Math.PI/2,Math.PI,-Math.PI/2}){
                    pet.Body=pet.Head=yaw;
                    using(var quiet=new Bitmap(170,130))using(var call=new Bitmap(170,130)){
                        pet.CallStarted=0;pet.UpdateCall(3);
                        using(var g=Graphics.FromImage(quiet))paint.Draw(g,pet);
                        pet.UpdateCall(.045);
                        Need(pet.CallStrength>.4,"No call envelope for "+kind);
                        using(var g=Graphics.FromImage(call))paint.Draw(g,pet);
                        V dir=new V(Math.Cos(yaw),Pet.K*Math.Sin(yaw)).Unit;bool heard=false,mouth=false;
                        for(int y=0;y<130;y++)for(int x=0;x<170;x++){
                            if(quiet.GetPixel(x,y)==call.GetPixel(x,y))continue;
                            V offset=new V(x,y)-pet.Tip;
                            double ahead=dir.X*offset.X+dir.Y*offset.Y;
                            if(ahead>6)heard=true;
                            if(ahead<3&&offset.Length<17)mouth=true;
                        }
                        Need(heard,"Missing outward call strokes: "+kind);
                        if(Math.Sin(yaw)>-.48)Need(mouth,"Jaw did not change: "+kind);
                        pet.UpdateCall(.49);
                        Need(pet.CallStrength==0,"Call pose outlasted the sound: "+kind);
                    }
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
                string folderKey;
                using(var folderIcon=NestIcon.Read(folder))
                using(var picked=DesktopFind.PickIcon(folder,rng,recent)){
                    Need(folderIcon!=null&&picked!=null&&picked.Key==folderIcon.Key,"The folder itself is collectible");
                    folderKey=folderIcon.Key;
                }
                string photo=Path.Combine(folder,"painting.jpg");
                using(var b=new Bitmap(2100,1600)){
                    using(var g=Graphics.FromImage(b))g.Clear(Color.DarkOrange);
                    b.Save(photo,System.Drawing.Imaging.ImageFormat.Jpeg);
                }
                bool foundFolder=false,foundPhoto=false;
                for(int seed=0;seed<16;seed++)
                    using(var picked=DesktopFind.PickIcon(folder,new Random(seed),recent)){
                        Need(picked!=null,"Folder with a photo must provide a find");
                        foundFolder|=picked.Key==folderKey;
                        if(picked.Key!=folderKey){
                            Color pixel=picked.Image.GetPixel(8,8);
                            Need(picked.Image.Size==new Size(16,16)&&pixel.R>245&&pixel.G>125&&pixel.B<15,
                                "A normal-sized JPG is collected as a tiny photo");
                            foundPhoto=true;
                        }
                    }
                Need(foundFolder&&foundPhoto,"A populated folder can provide its own icon or a photo");
                File.Delete(photo);
                recent.Add(folderKey);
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
                        Need(second!=null&&(second.Key==noteIcon.Key||second.Key==folderKey),"Removed file lingered in folder sampling");
                }
                File.Delete(note);
                string red=Path.Combine(folder,"first.ico"),blue=Path.Combine(folder,"second.ico");
                using(var output=File.Create(red))SystemIcons.Error.Save(output);
                using(var output=File.Create(blue))SystemIcons.Information.Save(output);
                recent.Clear();recent.Add(folderKey);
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
                    Need(rested==crow.NestReady,"Crow can only settle on a base that supports it");
                    Need(i!=0||!rested,"One small icon cannot support the crow");
                    Need(i!=2||rested,"Three overlapping icons can form a resting base");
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
            var crow=new Pet(PetKind.Crow,new V(60,35),11);
            var center=new V(60,35);
            using(var painter=new Painter())
            using(var first=new Bitmap(120,70))
            using(var second=new Bitmap(120,70))
            using(var third=new Bitmap(120,70)){
                crow.Finds.Add(null);
                Need(!crow.NestReady,"One loose stick must not support the crow");
                using(var g=Graphics.FromImage(first))painter.DrawNest(g,center,crow.Finds);
                crow.Finds.Add(null);
                Need(crow.NestReady,"Two crossing branches can support an unfinished nest");
                using(var g=Graphics.FromImage(second))painter.DrawNest(g,center,crow.Finds);
                crow.Finds.Add(NestIcon.Pebble(9));
                using(var g=Graphics.FromImage(third))painter.DrawNest(g,center,crow.Finds);
                int changed=0,far=0;
                for(int y=0;y<third.Height;y++)for(int x=0;x<third.Width;x++){
                    if(third.GetPixel(x,y)==second.GetPixel(x,y))continue;
                    changed++;
                    if((new V(x,y)-center-Pet.NestSlot(2)).Length>9)far++;
                }
                Need(changed>3&&far==0,"The third trip adds only its placed material, not a pre-drawn nest");
                Need(first.GetPixel(60,49).A==0&&second.GetPixel(60,49).A==0&&third.GetPixel(60,49).A==0,
                    "The unfinished nest has no automatic rim");
                crow.ClearNest();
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
        static void CheckFoodStorage(){
            var area=new Size(580,350);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var owner=new Pet(kind,new V(280,160),6){Hunger=20};
                var bystander=new Pet(PetKind.Dog,new V(284,157),7);
                var pets=new List<Pet>{owner};
                if(kind==PetKind.Cat)pets.Add(bystander);
                var yard=new Playground(19);
                ItemKind food=kind==PetKind.Cat?ItemKind.Fish:kind==PetKind.Crow?ItemKind.Crumbs:ItemKind.Cheese;
                var snack=yard.Add(food,new V(293,165),area);
                bool carried=false;
                for(int i=0;i<2000&&snack.StoredFor==null;i++){
                    yard.Tick(.01,pets,p=>true,area,null);
                    owner.Update(.01,area,owner.Pos,false,false);
                    carried|=snack.InMouth;
                }
                Need(carried&&snack.StoredFor==owner&&snack.Uses==0,"Food was not carried and cached: "+kind);
                Need((snack.Pos-owner.FoodCacheSpot(area)).Length<.1,"Stored food missed the home spot");
                for(int i=0;i<1000;i++){
                    owner.Stop();
                    yard.Tick(.01,pets,p=>true,area,null);
                }
                Need(snack.Visitor==null&&snack.Uses==0,"A full pet raided its own stash");
                owner.Hunger=78;
                for(int i=0;i<1600&&yard.Items.Contains(snack);i++){
                    yard.Tick(.01,pets,p=>true,area,null);
                    owner.Update(.01,area,owner.Pos,false,false);
                }
                Need(!yard.Items.Contains(snack)&&snack.Uses==3&&owner.Hunger<55,"Pet did not return to eat: "+kind);
            }
        }
        static void CheckFoodLifecycle(){
            var area=new Size(580,350);
            var crow=new Pet(PetKind.Crow,new V(270,170),35){Hunger=21};
            var pets=new List<Pet>{crow};
            var yard=new Playground(22);
            crow.PlaceNest(new V(490,200),area);
            crow.Finds.AddRange(new NestIcon[3]);
            var food=yard.Add(ItemKind.Seeds,new V(285,165),area);
            for(int i=0;i<1500&&!food.InMouth;i++){
                yard.Tick(.01,pets,p=>true,area,null);
                crow.Update(.01,area,crow.Pos,false,false);
            }
            Need(food.InMouth&&!food.CanMove,"Picked-up food stayed draggable");
            var lastFood=food.Pos;
            yard.Tick(.01,pets,p=>false,area,null,p=>true);
            Need(food.InMouth&&food.Visitor==crow,"Brief unavailability dropped a carried snack");
            yard.Cancel(crow);
            Need(!food.InMouth&&food.CanMove&&food.Visitor==null&&food.StoredFor==null&&
                (food.Pos-lastFood).Length<.1&&food.Uses==0,"An interrupted trip lost or duplicated the snack");
            crow.Hunger=24;
            for(int i=0;i<2300&&food.StoredFor==null;i++){
                yard.Tick(.01,pets,p=>true,area,null);
                crow.Update(.01,area,crow.Pos,false,false);
            }
            Need(food.StoredFor==crow,"A dropped snack could not be cached on a later trip");
            crow.PlaceNest(new V(100,100),area);
            yard.MoveCache(crow,area);
            Need((food.Pos-crow.FoodCacheSpot(area)).Length<.1&&!food.CanMove,"Cache stayed at the moved nest's old position");
            for(int i=0;i<28;i++)yard.Add(ItemKind.Ball,new V(295,210),area);
            Need(yard.Items.Count==20&&yard.CachedFoods(crow).FirstOrDefault()==food,"Shelf limit evicted a resident's stored food");
            double hunger=crow.Hunger;
            yard.Tick(20,pets,p=>false,area,null);
            Need(Math.Abs(crow.Hunger-hunger)<.001&&food.Visitor==null,"A hidden pet grew hungry or ate off screen");
            crow.Hunger=76;
            var nearby=yard.Add(ItemKind.Seeds,crow.Pos,area);
            yard.Tick(.30,pets,p=>true,area,null);
            Need(food.Visitor==crow&&nearby.Visitor==null,"A hungry pet ignored its own cache for new food");

            var memoryFolder=NewTestFolder();
            try{
                var memory=new ActivityMemory(memoryFolder);
                crow.Hunger=49;food.Uses=1;
                memory.FinishFood(crow,area,true,yard);
                var restored=new Pet(PetKind.Crow,new V(260,120),5);
                var restoredYard=new Playground(5);
                var resized=new Size(820,440);
                memory.RestoreFood(restored,resized,restoredYard);
                var saved=restoredYard.CachedFoods(restored).FirstOrDefault();
                Need(saved!=null&&saved.Uses==1&&saved.Kind==food.Kind&&restored.Hunger==49&&
                    Math.Abs(saved.Pos.X/resized.Width-food.Pos.X/area.Width)<.001,
                    "Remembered hunger, position or portions did not restore on a new display");
                memory.FinishFood(restored,resized,false,restoredYard);
                var emptyYard=new Playground(8);
                memory.RestoreFood(restored,resized,emptyYard);
                Need(emptyYard.Items.Count==0,"Disabling retention left a stash after restart");
            }finally{
                foreach(string file in Directory.GetFiles(memoryFolder))File.Delete(file);
                Directory.Delete(memoryFolder);
                crow.ClearNest();
            }
        }
        static void CheckMultipleCaches(){
            var area=new Size(640,400);
            foreach(PetKind kind in Enum.GetValues(typeof(PetKind))){
                var pet=new Pet(kind,new V(280,175),17);
                var companion=new Pet(PetKind.Dog,new V(290,176),41);
                var pets=new List<Pet>{pet};
                if(kind==PetKind.Cat)pets.Add(companion);
                var yard=new Playground(24);
                int limit=kind==PetKind.Crow||kind==PetKind.Rat?3:2;
                ItemKind type=kind==PetKind.Cat?ItemKind.Fish:kind==PetKind.Crow?ItemKind.Crumbs:ItemKind.Cheese;
                for(int portion=0;portion<=limit;portion++){
                    pet.Hunger=20;
                    var food=yard.Add(type,new V(295,180),area);
                    for(int step=0;step<2500&&food.StoredFor==null&&yard.Items.Contains(food);step++){
                        yard.Tick(.01,pets,p=>p==pet,area,null,p=>true);
                        pet.Update(.01,area,pet.Pos,false,false);
                    }
                    Need(yard.CachedFoods(pet).Count()==Math.Min(portion+1,limit),"Wrong cache capacity: "+kind);
                    if(portion==limit)Need(!yard.Items.Contains(food)&&food.Uses==3,"Full cache did not eat new food");
                }
                var stash=yard.CachedFoods(pet).ToArray();
                for(int i=0;i<stash.Length;i++)for(int j=0;j<i;j++)
                    Need((stash[i].Pos-stash[j].Pos).Length>=8,"Two portions landed on the same slot");
            }

            var folder=NewTestFolder();
            try{
                var rat=new Pet(PetKind.Rat,new V(210,150),7){Hunger=37};
                var yard=new Playground(11);
                for(int i=0;i<3;i++)yard.RestoreFood(rat,ItemKind.Cheese,new V(105+i*15,85),i+1,area);
                var memory=new ActivityMemory(folder);
                memory.FinishFood(rat,area,true,yard);
                var restored=new Playground(11);
                memory.RestoreFood(rat,area,restored);
                Need(restored.CachedFoods(rat).Select(food=>food.Uses).SequenceEqual(new[]{2,1,0}),
                    "Restart lost stash portions or bite counts");

                string path=Path.Combine(folder,"rat-activity.food");
                using(var stream=File.Create(path))using(var writer=new BinaryWriter(stream)){
                    writer.Write((byte)1);writer.Write((byte)53);writer.Write(true);
                    writer.Write((byte)ItemKind.Seeds);writer.Write((byte)2);writer.Write(.3);writer.Write(.65);
                }
                var legacy=new Playground(16);
                memory.RestoreFood(rat,area,legacy);
                Need(rat.Hunger==53&&legacy.CachedFoods(rat).Count()==1&&
                    legacy.CachedFoods(rat).First().Uses==1,"Legacy one-portion stash did not restore");
                byte[] data=File.ReadAllBytes(path);
                File.WriteAllBytes(path,data.Take(data.Length-1).ToArray());
                var truncated=new Playground(16);
                memory.RestoreFood(rat,area,truncated);
                Need(!truncated.Items.Any(),"Truncated stash created an item");
            }finally{
                foreach(string file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }
        static void CheckPlayRoutes(){
            var area=new Size(580,360);
            var yard=new Playground(820);
            var pets=new List<Pet>{new Pet(PetKind.Cat,new V(155,115),24),new Pet(PetKind.Crow,new V(395,230),18)};
            int[] last={-1,-1,-1,-1};
            for(int i=0;i<32;i++){
                Need(yard.TryPair(pets,p=>true,area,1,true),"Could not start a repeat encounter");
                int gameId=(int)yard.Pair.Game;
                Need(yard.Pair.Route!=last[gameId],"Repeated the same play route twice");
                last[gameId]=yard.Pair.Route;
                yard.EndPair();
                Need(pets.TrueForAll(p=>!p.BraceWhileWalking&&!p.WatchingPlay&&p.Job==Job.Wander),"Interrupted encounter stranded a pet");
            }
            foreach(PairGame game in Enum.GetValues(typeof(PairGame))){
                V previous=new V();
                for(int route=0;route<3;route++){
                    var a=new Pet(PetKind.Cat,new V(155,115),24);
                    var b=new Pet(PetKind.Crow,new V(395,230),18);
                    var play=new PairPlay(a,b,game,area,null,route);
                    if(game==PairGame.Pass)Need(b.WatchingPlay&&(b.Target-b.Pos).Length<1,"Receiver took a position before a kick");
                    else if(route>0)Need((a.Target-previous).Length>28,"Opening route repeated for "+game);
                    previous=a.Target;
                    V startB=b.Pos;
                    double activeTravel=0;
                    while(play.Advance(.015,area)){
                        if(play.Stage==0)startB=b.Pos;
                        if(play.Stage==1)activeTravel=Math.Max(activeTravel,(b.Pos-startB).Length);
                        a.Update(.015,area,new V(),false,false);b.Update(.015,area,new V(),false,false);
                        Need((Pet.Keep(a.Pos,area)-a.Pos).Length<.01&&(Pet.Keep(b.Pos,area)-b.Pos).Length<.01,"Play left the desk");
                    }
                    Need(play.Stage==4&&play.Age<24,"Timed out "+game+" route "+route);
                    if(game==PairGame.Tussle&&route!=0)
                        Need(activeTravel>10,"Receiver never moved in "+game+" route "+route);
                    play.End();
                }
            }
        }
        static void CheckLiveToyOutcomes(){
            var area=new Size(485,290);
            int clean=0,loose=0,firstWins=0,secondWins=0;
            for(int seed=0;seed<48;seed++)
            foreach(PairGame game in new[]{PairGame.Pass,PairGame.Tussle}){
                var a=new Pet((PetKind)(seed%4),new V(95,83),23);
                var b=new Pet((PetKind)((seed+1+seed/4%3)%4),new V(353,195),42);
                var play=new PairPlay(a,b,game,area,null,seed%3,seed);
                double dt=seed%2==0?.01:.033;
                V waiting=b.Pos;int kicks=0,catches=0;bool sawResult=false,dropped=false;
                while(play.Advance(dt,area)){
                    Need(play.Age<28,"Play failed to resolve "+seed+" "+game);
                    if(game==PairGame.Pass){
                        if(kicks==0)Need((waiting-b.Pos).Length<.01,"Receiver ran before the opening kick");
                        if(play.Kicks>kicks){
                            var shooter=kicks%2==0?a:b;
                            Need((shooter.Attach(14,0,0)-play.ToyPos).Length<=13,"Ball kicked without contact");
                        }
                        if(play.Catches>catches){
                            var receiver=catches%2==0?b:a;
                            Need((receiver.Attach(14,0,0)-play.ToyPos).Length<=10.01,"Remote catch");
                        }
                        Need(play.Kicks<=play.Catches+1,"Uncaught ball produced another kick");
                        kicks=play.Kicks;catches=play.Catches;
                    }else if(play.Winner!=null){
                        if(!sawResult){
                            Need(play.GripA!=play.GripB&&(play.Winner==a)==play.GripA,"Winner did not keep the rope");
                            sawResult=true;
                        }
                        dropped|=!play.GripA&&!play.GripB;
                    }
                    a.Update(dt,area,new V(),false,false);b.Update(dt,area,new V(),false,false);
                }
                if(game==PairGame.Tussle){
                    Need(sawResult&&dropped,"Tug ended before the prize was set down");
                    if(play.Winner==a)firstWins++;else secondWins++;
                }else if(play.LooseBall){if(play.Misses>0)loose++;}
                else {Need(catches==3,"Passes completed without contact");clean++;}
                play.End();
            }
            Need(clean>0&&loose>0&&firstWins>0&&secondWins>0,"Missing toy outcomes");
            bool returned=false;
            for(int seed=0;seed<32&&!returned;seed++){
                var pets=new List<Pet>{new Pet(PetKind.Cat,new V(95,83),23),new Pet(PetKind.Crow,new V(353,195),42)};
                var yard=new Playground(seed);
                for(int round=0;round<4;round++){
                    Need(yard.TryPair(pets,p=>true,area,1,true),"Missing scheduled pass");
                    if(yard.Pair.Game==PairGame.Pass)break;
                    yard.EndPair();
                }
                var pass=yard.Pair;
                for(int i=0;i<2400&&yard.Pair!=null;i++){
                    yard.Tick(.01,pets,p=>true,area,null);
                    foreach(Pet p in pets)p.Update(.01,area,new V(),false,false);
                }
                Need(yard.Pair==null,"Scheduled pass never ended");
                if(pass.LooseBall){
                    Need(yard.Items.Count==1&&yard.Items[0].Kind==ItemKind.Ball&&yard.Items[0].CanMove&&
                        (yard.Items[0].Pos-pass.ToyPos).Length<3,"Missed ball was lost or duplicated");
                    returned=true;
                }
            }
            Need(returned,"No missed ball was returned to the desktop");
        }
        static void CheckGroundPickup(){
            foreach(PetKind first in Enum.GetValues(typeof(PetKind)))
            foreach(PetKind second in Enum.GetValues(typeof(PetKind))){
                if(first==second)continue;
                foreach(bool reverse in new[]{false,true})
                for(int route=0;route<3;route++){
                    Size area=reverse?new Size(215,160):new Size(640,400);
                    double dt=reverse?.025:.01;
                    var a=new Pet(first,new V(reverse?160:68,71),37);
                    var b=new Pet(second,new V(reverse?55:310,104),41);
                    var play=new PairPlay(a,b,PairGame.Tussle,area,null,route);
                    V left=play.RopeA,right=play.RopeB,waiting=b.Pos;
                    bool one=false,two=false;
                    while(play.Advance(dt,area)){
                        if(!one&&play.GripA)Need((left-a.PlayMouth).Length<.26,"First contact too far from rope");
                        if(!two&&play.GripB)Need(one&&(right-b.PlayMouth).Length<.26,"Second contact too far from rope");
                        if(!one&&!play.GripA)Need((left-play.RopeA).Length<.001&&(waiting-b.Pos).Length<.001,"First pickup moved an unheld end or the observer");
                        if(!two&&!play.GripB)Need((right-play.RopeB).Length<.001,"Far rope end lifted before contact");
                        one|=play.GripA;two|=play.GripB;
                        a.Update(dt,area,new V(),false,false);b.Update(dt,area,new V(),false,false);
                    }
                    Need(two&&play.Stage==4,"Incomplete pickup: "+first+"/"+second+" reverse="+reverse);
                    play.End();
                    Need(!a.WatchingPlay&&!b.WatchingPlay&&a.PickupAngle==0&&b.PickupAngle==0,"Play pose survived cleanup");
                }
            }
        }
        static void CheckFoodTheft(){
            var area=new Size(640,400);
            int ownerWins=0;
            for(int seed=0;seed<42;seed++){
                bool interrupted=seed==40,ownerAway=seed==41;
                var owner=new Pet(PetKind.Crow,new V(ownerAway?500:348,174),15){Hunger=10,IdleTime=90};
                var thief=new Pet(PetKind.Rat,new V(215,190),25){Hunger=80,IdleTime=90};
                var pets=new List<Pet>{owner,thief};
                var yard=new Playground(seed);
                yard.RestoreFood(owner,ItemKind.Cheese,new V(305,168),3,area);
                var food=yard.Items[0];food.Wait=0;
                yard.Tick(13,pets,p=>true,area,null);
                Need(food.Visitor==thief&&food.StoredFor==owner,"Thief did not single out a cached snack");
                bool sawFight=false,wobbled=false;
                for(int step=0;step<1400&&food.Theft;step++){
                    yard.Tick(.01,pets,p=>true,area,null);
                    foreach(Pet p in pets)p.Update(.01,area,p.Pos,false,false);
                    sawFight|=food.Defender==owner;
                    wobbled|=food.Defender!=null&&(food.FoodPosition-food.Pos).Length>1;
                    if(interrupted&&food.Defender!=null){yard.Cancel(owner);break;}
                }
                Need(yard.Items.Count==1&&!food.Theft&&food.Defender==null,"Theft left a duplicate or unresolved fight");
                if(interrupted){
                    Need(sawFight&&food.StoredFor==owner&&food.Visitor==null&&thief.Job==Job.Wander,
                        "Interrupted fight did not release both pets or return the food");
                    continue;
                }
                if(ownerAway){
                    Need(!sawFight&&food.FleeingWithFood&&food.Visitor==thief&&food.StoredFor==null,
                        "An absent owner caught the theft");
                    V oldPlace=new V(305,168);
                    for(int step=0;step<1300&&yard.Items.Contains(food);step++){
                        yard.Tick(.01,pets,p=>true,area,null);
                        foreach(Pet p in pets)p.Update(.01,area,p.Pos,false,false);
                    }
                    Need(!yard.Items.Contains(food)&&food.Uses==3&&(food.Pos-oldPlace).Length>45&&thief.Job==Job.AfterPrank,
                        "Stolen food did not reach the escape spot and get eaten exactly once");
                    continue;
                }
                var roll=new Random(seed);
                roll.NextDouble(); // Time until the next incident takes one draw.
                bool expectedOwner=roll.Next(100)<70;
                Need(sawFight&&wobbled&&(food.StoredFor==owner)==expectedOwner,"The contested outcome missed its 70/30 roll");
                if(expectedOwner)ownerWins++;
                else Need(food.FleeingWithFood&&food.Visitor==thief&&food.InMouth,"The thief won but did not carry the food away");
            }
            Need(ownerWins>20&&ownerWins<40,"Deterministic trial did not cover both results");
        }
        static void CheckPlayground(){
            var area=new Size(420,280);V cursor=new V(100,80);
            var prefs=new PetOptions();var rng=new Random(77);
            for(int i=0;i<200;i++){double t=prefs.Interval(rng,2);Need(t>=20&&t<=40,"Configured interval bounds");}
            using(var art=new ItemArt())using(var canvas=new Bitmap(200,120))using(var g=Graphics.FromImage(canvas)){
                foreach(ItemKind kind in Enum.GetValues(typeof(ItemKind))){
                    art.Draw(g,kind,50,50,2,30);var yard=new Playground(41);var pets=Trio();
                    foreach(var p in pets)p.Hunger=80;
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
            CheckLiveToyOutcomes();
            CheckPlayRoutes();
            CheckGroundPickup();
            CheckFoodStorage();
            CheckFoodLifecycle();
            CheckMultipleCaches();
            CheckFoodTheft();
            foreach(PairGame game in Enum.GetValues(typeof(PairGame))){
                var pets=Trio();var pair=new PairPlay(pets[0],pets[2],game,area,game==PairGame.Tag?pets[1]:null);
                bool hopped=false,reached=false,replied=false,waited=false;
                V start=pair.ToyPos;bool passed=false;
                V restingB=pair.B.Pos,groundA=pair.RopeA,groundB=pair.RopeB;
                bool actingAlone=false,gotOne=false,hadA=false,hadB=false;
                while(pair.Advance(.01,area)){
                    if(game==PairGame.Tussle){
                        if(!hadA&&!pair.GripA&&pair.Stage==0)Need((pair.RopeA-groundA).Length<.001,"Loose A end moved before contact");
                        if(!pair.GripB&&pair.Stage<4)Need((pair.RopeB-groundB).Length<.001,"Loose B end moved before contact");
                        if(pair.GripA&&!hadA)Need((pair.A.PlayMouth-groundA).Length<.26,"First muzzle missed the grounded end");
                        if(pair.GripB&&!hadB)Need((pair.B.PlayMouth-groundB).Length<.26,"Second muzzle missed the grounded end");
                        if(pair.Stage==0&&!pair.GripA)Need((pair.B.Pos-restingB).Length<.001,"Partner approached before seeing the first pickup");
                        gotOne|=pair.GripA&&!pair.GripB&&pair.B.WatchingPlay;
                        hadA=pair.GripA;hadB=pair.GripB;
                    }
                    actingAlone|=pair.Stage==0&&pair.B.WatchingPlay&&(pair.A.Pos-pair.A.Start).Length>3;
                    foreach(var p in pets)p.Update(.01,area,cursor,false,false);
                    hopped|=pair.A.PlayHop>2||pair.B.PlayHop>2;passed|=(pair.ToyPos-start).Length>8;
                    waited|=pair.Stage==1&&(pair.A.WatchingPlay||pair.B.WatchingPlay);
                    if(pair.Game==PairGame.Tussle&&pair.Stage>0&&pair.Stage<4){
                        Need((pair.A.Pos-pair.B.Pos).Length>68,"Bodies must leave a visible space between the rope ends");
                        Need((pair.RopeA-pair.RopeB).Length>15,"Rope disappeared between the mouths");
                    }
                    reached|=pair.Stage==1&&pair.A.PlayReach.Length>4&&pair.B.PlayReach.Length<1;
                    replied|=reached&&pair.Stage==1&&pair.B.PlayReach.Length>3;
                }
                Need(pair.Stage==4&&pair.Age<24,"Incomplete pair choreography "+game);
                if(!pair.HasToy)Need(waited,"Play partners never waited for a cue: "+game);
                Need(actingAlone,"The second pet followed in lockstep: "+game);
                if(game==PairGame.Tussle)Need(gotOne&&hopped&&reached&&replied,"Rope needs a pickup, a pull and a separate reaction");
                if(game==PairGame.Pass)Need(passed&&Math.Abs(pair.Spin)>180,"Ball did not roll between the players");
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
