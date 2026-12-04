using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace DeskTrio {
    static class HanSpeech {
        [DllImport("icu.dll",EntryPoint="utrans_openU",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern IntPtr Open(string id,int length,int direction,IntPtr rules,int ruleLength,IntPtr parseError,ref int status);
        [DllImport("icu.dll",EntryPoint="utrans_transUChars",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern void Transliterate(IntPtr handle,StringBuilder text,ref int length,int capacity,int start,ref int end,ref int status);
        [DllImport("icu.dll",EntryPoint="utrans_close",ExactSpelling=true)]
        static extern void Close(IntPtr handle);

        static readonly Lazy<Task<IntPtr>> engine=new Lazy<Task<IntPtr>>(()=>Task.Run((Func<IntPtr>)OpenEngine));

        static IntPtr OpenEngine(){
            try{
                const string rules="Han-Latin; Latin-ASCII";
                int status=0;
                IntPtr handle=Open(rules,rules.Length,0,IntPtr.Zero,0,IntPtr.Zero,ref status);
                if(status<=0)return handle;
                if(handle!=IntPtr.Zero)Close(handle);
            }catch(DllNotFoundException){}
            catch(EntryPointNotFoundException){}
            return IntPtr.Zero;
        }

        internal static void WarmUp(){var pending=engine.Value;}

        internal static string Read(char glyph){
            Task<IntPtr> pending=engine.Value;
            if(!pending.IsCompleted||pending.Result==IntPtr.Zero)return "";
            var text=new StringBuilder(24).Append(glyph);
            int length=1,end=1,status=0;
            try{Transliterate(pending.Result,text,ref length,text.Capacity,0,ref end,ref status);}
            catch(EntryPointNotFoundException){return "";}
            return status<=0?text.ToString():"";
        }
    }
}
