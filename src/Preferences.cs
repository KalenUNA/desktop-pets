using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskTrio {
    sealed class PetOptions {
        public int First=20,Min=20,Max=40;
        public bool AllowGrab=true,AllowPetDrag=true,RandomGrab,UseColors;
        public bool ChatVoice=true,GeminiObserve;
        public ChatFrequency Frequency=ChatFrequency.Medium;
        public int ChatHoldSeconds=ChatPlayback.DefaultHoldSeconds;
        const int AllCalls=15;
        int callMask=AllCalls;
        public bool CallsEnabled(PetKind kind){return (callMask&(1<<(int)kind))!=0;}
        public void SetCalls(PetKind kind,bool enabled){
            int bit=1<<(int)kind;
            callMask=enabled?callMask|bit:callMask&~bit;
        }
        public Color[] Colors=(Color[])Defaults.Clone();
        public static readonly Color[] Defaults={
            Color.FromArgb(165,107,90),Color.FromArgb(228,166,162),Color.FromArgb(34,35,42),
            Color.FromArgb(182,189,195),Color.FromArgb(176,183,190),Color.FromArgb(34,35,42),
            Color.FromArgb(53,60,70),Color.FromArgb(48,52,59),Color.FromArgb(16,20,27),
            Color.FromArgb(192,134,84),Color.FromArgb(157,104,70),Color.FromArgb(53,43,41)};
        public double Interval(Random r,int activity){
            double fraction=r.NextDouble();if(activity==2)fraction*=fraction;
            return Min+(Max-Min)*fraction;
        }
        static int Read(string key,string name,int fallback,int min,int max){
            object v=Registry.GetValue(key,name,fallback);
            return v is int?Math.Max(min,Math.Min(max,(int)v)):fallback;
        }
        public void Load(string key){
            First=Read(key,"FirstWanderTimeSeconds",20,0,3600);
            Min=Read(key,"MinWanderingTimeSeconds",20,1,3600);
            Max=Read(key,"MaxWanderingTimeSeconds",40,Min,3600);
            AllowPetDrag=Read(key,"AllowPetDrag",1,0,1)==1;
            AllowGrab=Read(key,"Task_CanAttackMouse",1,0,1)==1;RandomGrab=Read(key,"AttackRandomly",0,0,1)==1;
            UseColors=Read(key,"UseCustomColors",0,0,1)==1;
            callMask=Read(key,"PetCallMask",AllCalls,0,AllCalls);
            ChatVoice=Read(key,"PetChatVoice",1,0,1)==1;
            GeminiObserve=Read(key,"GeminiObserveForeground",0,0,1)==1;
            Frequency=(ChatFrequency)Read(key,"ChatFrequency",1,0,2);
            ChatHoldSeconds=Read(key,"ChatHoldSeconds",ChatPlayback.DefaultHoldSeconds,2,12);
            for(int i=0;i<Colors.Length;i++)Colors[i]=Color.FromArgb(unchecked((int)0xff000000)|Read(key,"Color"+i,Defaults[i].ToArgb()&0xffffff,0,0xffffff));
        }
        public void Save(string key){
            string[] names={"FirstWanderTimeSeconds","MinWanderingTimeSeconds","MaxWanderingTimeSeconds","Task_CanAttackMouse","AttackRandomly","UseCustomColors","AllowPetDrag"};
            int[] values={First,Min,Max,AllowGrab?1:0,RandomGrab?1:0,UseColors?1:0,AllowPetDrag?1:0};
            for(int i=0;i<names.Length;i++)Registry.SetValue(key,names[i],values[i],RegistryValueKind.DWord);
            for(int i=0;i<Colors.Length;i++)Registry.SetValue(key,"Color"+i,Colors[i].ToArgb()&0xffffff,RegistryValueKind.DWord);
            Registry.SetValue(key,"PetCallMask",callMask,RegistryValueKind.DWord);
            Registry.SetValue(key,"PetChatVoice",ChatVoice?1:0,RegistryValueKind.DWord);
            Registry.SetValue(key,"GeminiObserveForeground",GeminiObserve?1:0,RegistryValueKind.DWord);
            Registry.SetValue(key,"ChatFrequency",(int)Frequency,RegistryValueKind.DWord);
            Registry.SetValue(key,"ChatHoldSeconds",ChatHoldSeconds,RegistryValueKind.DWord);
        }
    }

    sealed class OptionsDialog:Form {
        readonly NumericUpDown first,min,max;
        readonly CheckBox random,custom;
        readonly Button[] swatches=new Button[PetOptions.Defaults.Length];
        static Label LabelAt(string s,int x,int y,int w){return new Label{Text=Lang.T(s),Left=x,Top=y,Width=w,Height=22};}
        NumericUpDown Seconds(string name,int y,int n,int low){
            Controls.Add(LabelAt(name,18,y+3,200));
            var field=new NumericUpDown{Left=234,Top=y,Width=75,Minimum=low,Maximum=3600,Value=n};
            Controls.Add(field);Controls.Add(LabelAt("秒",317,y+3,32));return field;
        }
        CheckBox Toggle(string name,int y,bool value){
            var box=new CheckBox{Text=Lang.T(name),Left=18,Top=y,Width=318,Checked=value};Controls.Add(box);return box;
        }
        public OptionsDialog(PetOptions options){
            Text=Lang.T("行为与配色");StartPosition=FormStartPosition.CenterScreen;TopMost=true;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(361,474);Font=new Font("Microsoft YaHei UI",9);
            first=Seconds("首次自由散步",16,options.First,0);
            min=Seconds("两次自主活动之间 · 最短散步",49,options.Min,1);
            max=Seconds("两次自主活动之间 · 最长散步",82,options.Max,1);
            min.ValueChanged+=(s,e)=>{if(max.Value<min.Value)max.Value=min.Value;};
            max.ValueChanged+=(s,e)=>{if(min.Value>max.Value)min.Value=max.Value;};
            random=Toggle("偶尔主动叼指针",124,options.RandomGrab);random.Enabled=options.AllowGrab;
            custom=Toggle("使用自定义配色",195,options.UseColors);
            string[] labels={"身体","爪脚","深色细节"};
            for(int c=0;c<3;c++)Controls.Add(LabelAt(labels[c],104+c*75,232,74));
            string[] animals={"老鼠","猫","乌鸦","小狗"};
            for(int row=0;row<animals.Length;row++){
                Controls.Add(LabelAt(animals[row],22,262+row*40,68));
                for(int col=0;col<3;col++){
                    int i=row*3+col;var b=new Button{Left=98+col*75,Top=256+row*40,Width=60,Height=28,
                        BackColor=options.Colors[i],UseVisualStyleBackColor=false,Enabled=custom.Checked,AccessibleName=Lang.T(animals[row])+" "+Lang.T(labels[col])};
                    b.Click+=(s,e)=>{using(var d=new ColorDialog{Color=b.BackColor,FullOpen=true})if(d.ShowDialog(this)==DialogResult.OK)b.BackColor=d.Color;};
                    swatches[i]=b;Controls.Add(b);
                }
            }
            custom.CheckedChanged+=(s,e)=>{foreach(var b in swatches)b.Enabled=custom.Checked;};
            var reset=new Button{Text=Lang.T("原始配色"),Left=16,Top=399,Width=82,Height=30};
            reset.Click+=(s,e)=>{for(int i=0;i<swatches.Length;i++)swatches[i].BackColor=PetOptions.Defaults[i];custom.Checked=false;};
            Controls.Add(reset);
            var cancel=new Button{Text=Lang.T("取消"),Left=190,Top=399,Width=68,Height=30,DialogResult=DialogResult.Cancel};
            var ok=new Button{Text=Lang.T("应用"),Left=267,Top=399,Width=76,Height=30,DialogResult=DialogResult.OK};
            Controls.Add(cancel);Controls.Add(ok);CancelButton=cancel;AcceptButton=ok;
        }
        public void Apply(PetOptions o){
            o.First=(int)first.Value;o.Min=(int)min.Value;o.Max=(int)max.Value;
            o.RandomGrab=random.Checked;o.UseColors=custom.Checked;
            for(int i=0;i<swatches.Length;i++)o.Colors[i]=swatches[i].BackColor;
        }
    }
}
