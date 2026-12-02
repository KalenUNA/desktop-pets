using System;
using System.Collections.Generic;
using System.IO;
namespace DeskTrio {
    sealed class TipText {
        readonly string[] lines=new string[2];
        readonly Func<bool,string> draw;
        public bool OtherLanguage;
        public TipText(bool english,string line,string counterpart,Func<bool,string> draw){
            lines[english?1:0]=line;lines[english?0:1]=counterpart;this.draw=draw;
        }
        public string Display{
            get{
                bool english=Lang.English!=OtherLanguage;
                int index=english?1:0;
                return lines[index]??(lines[index]=draw(english));
            }
        }
    }
    sealed class Notes {
        public readonly string PathName;
        readonly Random random=new Random();
        readonly HashSet<string>[] drawn={new HashSet<string>(),new HashSet<string>()};
        readonly string[] previous=new string[2];
        readonly string[][] defaults={
            new[]{"你刚才也看见那块奶酪了吗？","这颗瓜子，我留到下班再嗑。","我数过了，洞里还差一粒米。"},
            new[]{"这张纸，好像挺适合坐。","挪一点，让我晒会儿。","刚刚那个光点去哪儿了？"},
            new[]{"亮晶晶的东西，归我了。","这枚瓶盖，换你一粒花生。","窗台上那根羽毛是我的。"},
            new[]{"球滚到哪儿去了？","你看，我找到回来的路了。","这串小爪印是我的。"}};
        static readonly string[][] english={
            new[]{"Did you see that cheese?","Saving this seed for later.","One grain short."},
            new[]{"This paper is my seat.","Scoot over. Sunbeam.","Where did the light go?"},
            new[]{"Shiny. Mine.","One bottle cap for a peanut?","That feather is spoken for."},
            new[]{"Where did the ball go?","Found my way back!","Those are my tracks."}};
        public string EnglishPath{get{return Path.Combine(Path.GetDirectoryName(PathName),"English.txt");}}
        public string EditPath{get{return Lang.English?EnglishPath:PathName;}}
        public readonly MemeFeed Feed=new MemeFeed();
        public Notes(string file){PathName=file;}
        public string Pick(PetKind kind){return Next(kind).Display;}

        static IEnumerable<string> Lines(string path){
            try{
                var file=new FileInfo(path);
                if(file.Exists&&file.Length<=1024*1024)return File.ReadAllLines(path);
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new string[0];
        }

        Dictionary<string,string>[] Load(){
            var pools=new[]{new Dictionary<string,string>(),new Dictionary<string,string>()};
            // Also accept older user files containing bilingual pairs or English-only lines.
            foreach(string raw in Lines(PathName)){
                string line=raw.Trim();if(line.Length==0)continue;
                int split=line.IndexOf('|');
                if(split>0&&split<line.Length-1){
                    string zh=line.Substring(0,split).Trim(),en=line.Substring(split+1).Trim();
                    if(zh.Length>0&&en.Length>0){pools[0][zh]=en;pools[1][en]=zh;}
                }else{
                    bool han=false;foreach(char ch in line)if(ch>=0x3400&&ch<=0x9fff){han=true;break;}
                    pools[han?0:1][line]=null;
                }
            }
            foreach(string raw in Lines(EnglishPath)){
                string line=raw.Trim();if(line.Length>0&&!pools[1].ContainsKey(line))pools[1][line]=null;
            }
            foreach(string title in Feed.Snapshot())if(!pools[0].ContainsKey(title))pools[0][title]=null;
            return pools;
        }

        string Draw(Dictionary<string,string> pool,PetKind kind,bool inEnglish,out string counterpart){
            int i=inEnglish?1:0;
            if(pool.Count==0){
                for(int n=0;n<defaults[(int)kind].Length;n++){
                    string zh=defaults[(int)kind][n],en=english[(int)kind][n];
                    pool[inEnglish?en:zh]=inEnglish?zh:en;
                }
            }
            var available=new List<string>();
            foreach(string line in pool.Keys)if(!drawn[i].Contains(line))available.Add(line);
            if(available.Count==0){
                drawn[i].ExceptWith(pool.Keys);
                available.AddRange(pool.Keys);
                if(available.Count>1)available.Remove(previous[i]);
            }
            string chosen=available[random.Next(available.Count)];
            previous[i]=chosen;drawn[i].Add(chosen);counterpart=pool[chosen];
            return chosen;
        }
        public TipText Next(PetKind kind){
            var pools=Load();
            int current=Lang.English?1:0;
            bool other=previous[current]!=null&&pools[1-current].Count>0&&random.Next(12)==0;
            bool language=Lang.English!=other;
            string counterpart;
            string line=Draw(pools[language?1:0],kind,language,out counterpart);
            return new TipText(language,line,counterpart,en=>{
                string ignored;
                return Draw(Load()[en?1:0],kind,en,out ignored);
            }){OtherLanguage=other};
        }
    }
}
