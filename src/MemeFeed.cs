using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DeskTrio {
    sealed class MemeFeed {
        static readonly string[] Empty=new string[0];
        string[] latest=Empty;
        Task<string[]> pending;
        DateTime refreshAfter;
        public bool Enabled {get;private set;}

        public void SetEnabled(bool value){
            Enabled=value;
            if(!value){latest=Empty;pending=null;refreshAfter=DateTime.MinValue;}
            else Snapshot();
        }

        // Called by the UI. Network I/O only runs on the worker.
        public string[] Snapshot(){
            if(!Enabled)return Empty;
            if(pending!=null&&pending.IsCompleted){
                var result=pending.Status==TaskStatus.RanToCompletion?pending.Result:Empty;
                if(pending.IsFaulted){var observed=pending.Exception;}
                if(result.Length>0)latest=result;
                else refreshAfter=DateTime.UtcNow.AddMinutes(20);
                pending=null;
            }
            if(pending==null&&DateTime.UtcNow>=refreshAfter){
                refreshAfter=DateTime.UtcNow.AddHours(6);
                pending=Task.Run((Func<string[]>)Fetch);
            }
            return latest;
        }

        internal static string[] Fetch(){
            try{
                ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
                string url="https://cnmeme.wiki/api/v1/public/memes?limit=24&tag="+Uri.EscapeDataString("口头禅");
                var request=(HttpWebRequest)WebRequest.Create(url);
                request.Timeout=request.ReadWriteTimeout=7000;
                request.UserAgent="DesktopPets/1.0";
                using(var response=request.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream())){
                    var buffer=new char[131073];
                    int count=reader.ReadBlock(buffer,0,buffer.Length);
                    if(count==buffer.Length)return Empty;
                    var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(new string(buffer,0,count));
                    object raw;
                    if(data==null||!data.TryGetValue("items",out raw)||!(raw is IList))return Empty;
                    var titles=new List<string>();
                    foreach(var item in (IList)raw){
                        var entry=item as Dictionary<string,object>;
                        object title;
                        if(entry==null||!entry.TryGetValue("title",out title))continue;
                        string line=title as string;
                        if(line!=null&&Regex.IsMatch(line,@"\A[\u3400-\u9fff，。？！、]{2,18}\z")&&!titles.Contains(line))titles.Add(line);
                    }
                    return titles.ToArray();
                }
            }catch(WebException){}catch(IOException){}catch(InvalidOperationException){}catch(ArgumentException){}
            return Empty;
        }
    }
}
