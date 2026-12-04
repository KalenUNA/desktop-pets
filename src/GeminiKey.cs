using System;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace DeskTrio {
    static class GeminiKey {
#if PERSONAL_EDITION
        internal const string ValueName="GeminiApiKey";
#else
        internal const string ValueName="GeminiApiKeyPublic";
#endif

        public static string ForRequest(string path){
            return Select(Saved(path),Environment.GetEnvironmentVariable);
        }

        internal static string Select(string saved,Func<string,string> environment){
            if(!string.IsNullOrWhiteSpace(saved))return saved.Trim();
#if PERSONAL_EDITION
            string key=environment("GEMINI_API_KEY");
            if(string.IsNullOrWhiteSpace(key))key=environment("GOOGLE_API_KEY");
            return (key??"").Trim();
#else
            return "";
#endif
        }

        public static string Saved(string path){
            try{
                using(var key=Registry.CurrentUser.OpenSubKey(path))
                    return Unseal(key==null?null:key.GetValue(ValueName) as byte[]);
            }catch(SecurityException){return "";}
            catch(UnauthorizedAccessException){return "";}
            catch(CryptographicException){return "";}
        }

        public static void Save(string path,string value){
            if(value.Length==0){
                using(var key=Registry.CurrentUser.OpenSubKey(path,true))
                    if(key!=null)key.DeleteValue(ValueName,false);
                return;
            }
            byte[] encrypted=Seal(value);
            using(var key=Registry.CurrentUser.CreateSubKey(path))
                key.SetValue(ValueName,encrypted,RegistryValueKind.Binary);
        }

        internal static byte[] Seal(string value){
            byte[] bytes=Encoding.UTF8.GetBytes(value);
            try{return ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }

        internal static string Unseal(byte[] value){
            if(value==null||value.Length==0)return "";
            byte[] bytes=ProtectedData.Unprotect(value,null,DataProtectionScope.CurrentUser);
            try{return Encoding.UTF8.GetString(bytes);}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
    }
}
