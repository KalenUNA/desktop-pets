using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Devices.Geolocation;
using Windows.Foundation;

namespace DeskTrio {
    enum WeatherIssue { None, Permission, NoLocation, UnknownCity, Network, Timeout, OldData }

    sealed class WeatherException : Exception {
        public readonly WeatherIssue Issue;
        public WeatherException(WeatherIssue issue){Issue=issue;}
    }

    sealed class Outdoor {
        public string Place;
        public double Temperature;
        public bool Snow;

        static Dictionary<string,object> Query(string url,CancellationToken token){
            token.ThrowIfCancellationRequested();
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Timeout=12000;
            request.ReadWriteTimeout=12000;
            using(token.Register(request.Abort))
            using(var response=request.GetResponse())
            using(var input=new StreamReader(response.GetResponseStream()))
                return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(input.ReadToEnd());
        }
        internal static bool SnowCode(int code){return code==71||code==73||code==75||code==77||code==85||code==86;}

        static async Task<T> AwaitWindows<T>(IAsyncOperation<T> operation,CancellationToken token){
            var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(token.Register(()=>{try{operation.Cancel();}catch(System.Runtime.InteropServices.COMException){}})){
                operation.Completed=(op,status)=>{
                    try{
                        if(status==AsyncStatus.Canceled)result.TrySetCanceled();
                        else result.TrySetResult(op.GetResults());
                    }catch(Exception error){result.TrySetException(error);}
                };
                try{return await result.Task.ConfigureAwait(false);}
                finally{operation.Close();}
            }
        }

        static async Task<BasicGeoposition> DevicePosition(bool requestAccess,CancellationToken token){
            try{
                if(requestAccess){
                    var access=await AwaitWindows(Geolocator.RequestAccessAsync(),token);
                    if(access==GeolocationAccessStatus.Denied)throw new WeatherException(WeatherIssue.Permission);
                    if(access!=GeolocationAccessStatus.Allowed)throw new WeatherException(WeatherIssue.NoLocation);
                }
                var locator=new Geolocator{DesiredAccuracy=PositionAccuracy.Default};
                var position=await AwaitWindows(locator.GetGeopositionAsync(TimeSpan.FromMinutes(30),TimeSpan.FromSeconds(20)),token);
                return position.Coordinate.Point.Position;
            }catch(UnauthorizedAccessException){throw new WeatherException(WeatherIssue.Permission);}
            catch(OperationCanceledException){throw;}
            catch(WeatherException){throw;}
            catch(Exception){throw new WeatherException(WeatherIssue.NoLocation);}
        }

        internal static async Task<Outdoor> Read(string source,bool requestAccess,bool english,CancellationToken token){
            double lat=0,lon=0;
            if(source=="@device"){
                var point=await DevicePosition(requestAccess,token);
                lat=point.Latitude;lon=point.Longitude;
            }
            return await Task.Run(()=>{
                string place="";
                if(source!="@device"){
                    string[] parts=source.Replace('，',',').Split(new[]{','},2);
                    string cityName=parts[0].Trim();
                    string country=parts.Length==2?parts[1].Trim():"";
                    string url="https://geocoding-api.open-meteo.com/v1/search?count=1&format=json&language="+(english?"en":"zh")+
                        "&name="+Uri.EscapeDataString(cityName);
                    if(country.Length!=0){
                        if(!System.Text.RegularExpressions.Regex.IsMatch(country,"^[A-Za-z]{2}$"))throw new WeatherException(WeatherIssue.UnknownCity);
                        url+="&countryCode="+country.ToUpperInvariant();
                    }
                    object rows;
                    if(!Query(url,token).TryGetValue("results",out rows)||!(rows is IList)||((IList)rows).Count==0)
                        throw new WeatherException(WeatherIssue.UnknownCity);
                    var city=(Dictionary<string,object>)((IList)rows)[0];
                    lat=Convert.ToDouble(city["latitude"]);lon=Convert.ToDouble(city["longitude"]);
                    place=city["name"]+(city.ContainsKey("country_code")?" · "+city["country_code"]:"");
                }
                string forecast=string.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0:F2}&longitude={1:F2}&current=temperature_2m,weather_code&timeformat=unixtime",lat,lon);
                var now=(Dictionary<string,object>)Query(forecast,token)["current"];
                var age=DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(Convert.ToInt64(now["time"]));
                if(age.TotalMinutes>90||age.TotalMinutes< -30)throw new WeatherException(WeatherIssue.OldData);
                return new Outdoor{Place=place,Temperature=Convert.ToDouble(now["temperature_2m"]),Snow=SnowCode(Convert.ToInt32(now["weather_code"]))};
            },token);
        }
    }

    sealed partial class Desktop {
        string weatherSource="";
        Outdoor outdoor;
        DateTime nextWeather;
        Task<Outdoor> reading;
        CancellationTokenSource weatherCancel;
        WeatherIssue weatherIssue;

        DateTime nextCalendarCheck, nextLinkCheck;
        bool monthlySnow, offline;

        void ApplyWeather(){
            bool snow=outdoor!=null?outdoor.Snow:monthlySnow;
            foreach(var pet in pets)pet.OutsideSnow=snow;
        }

        void UpdateCalendar(DateTime localDate){
            bool snow=Seasons.SnowDate(localDate);
            if(snow==monthlySnow)return;
            monthlySnow=snow;
            if(outdoor==null){ApplyWeather();RefreshWeatherStatus();}
        }

        void SetNetworkAvailable(bool available){
            if(offline==!available)return;
            offline=!available;
            EndWeatherRequest();
            outdoor=null;
            weatherIssue=WeatherIssue.None;
            nextWeather=DateTime.MinValue;
            ApplyWeather();
            RefreshWeatherStatus();
        }

        void CheckWeatherLink(DateTime now){
            nextLinkCheck=now.AddSeconds(15);
            try{SetNetworkAvailable(NetworkInterface.GetIsNetworkAvailable());}
            catch(NetworkInformationException){SetNetworkAvailable(true);} // Let the weather request test reachability.
        }

        string WeatherStatus(){
            string calendar=monthlySnow?L("按月份 · 冬季有雪","Seasonal · winter snow"):L("按月份 · 非雪季","Seasonal · no snow");
            if(weatherSource.Length==0)return calendar;
            if(offline)return L("离线","Offline")+" · "+calendar;
            string status=LiveWeatherStatus();
            return outdoor==null?status+" · "+calendar:status;
        }

        string LiveWeatherStatus(){
            if(outdoor!=null)return (outdoor.Place.Length==0?Lang.T("电脑位置"):outdoor.Place)+" · "+
                outdoor.Temperature.ToString("0.#")+" °C · "+Lang.T(outdoor.Snow?"下雪":"没有降雪");
            switch(weatherIssue){
                case WeatherIssue.Permission:return L("定位已关闭或未获授权，请检查位置设置","Location access is off. Check Windows settings.");
                case WeatherIssue.NoLocation:return L("Windows 未返回位置，可重试或设置城市","No Windows location. Retry or enter a city.");
                case WeatherIssue.UnknownCity:return L("找不到城市，请检查城市名或国家代码","City not found. Check the name or country code.");
                case WeatherIssue.Timeout:return L("查询超时，可以重试","Request timed out. Try again.");
                case WeatherIssue.OldData:return L("天气数据已过期，请稍后重试","Weather data is out of date. Try again later.");
                case WeatherIssue.Network:return L("无法获取天气，请检查网络后重试","Weather unavailable. Check your connection and retry.");
                default:return weatherSource=="@device"?L("正在查询电脑位置与天气…","Checking device location and weather…"):Lang.T("正在获取天气…");
            }
        }
        void RefreshWeatherStatus(){
            string status=WeatherStatus();
            foreach(var item in menu.Items.Find("weatherStatus",true))item.Text=status;
            if(commandBody!=null&&!commandBody.IsDisposed)
                foreach(Control row in commandBody.Controls.Find("weatherStatus",true))row.Text=status;
        }
        void EndWeatherRequest(){
            var task=reading;var cancel=weatherCancel;
            reading=null;weatherCancel=null;
            if(task==null)return;
            if(!task.IsCompleted)cancel.Cancel();
            task.ContinueWith(done=>{if(done.IsFaulted){var observed=done.Exception;}cancel.Dispose();},TaskScheduler.Default);
        }
        void BeginWeather(bool askPermission){
            weatherIssue=WeatherIssue.None;
            weatherCancel=new CancellationTokenSource(TimeSpan.FromSeconds(45));
            reading=Outdoor.Read(weatherSource,askPermission,Lang.English,weatherCancel.Token);
            RefreshWeatherStatus();
        }
        void UpdateWeather(){
            if(smoke)return;
            DateTime now=DateTime.UtcNow;
            if(now>=nextCalendarCheck){
                nextCalendarCheck=now.AddMinutes(1);
                UpdateCalendar(DateTime.Today);
            }
            if(weatherSource.Length==0)return;
            if(now>=nextLinkCheck)CheckWeatherLink(now);
            if(offline)return;
            if(reading==null){
                if(DateTime.UtcNow>=nextWeather)BeginWeather(false);
                return;
            }
            if(!reading.IsCompleted&&!weatherCancel.IsCancellationRequested)return;
            if(weatherCancel.IsCancellationRequested||reading.IsCanceled)weatherIssue=WeatherIssue.Timeout;
            else if(reading.IsFaulted){
                Exception error=reading.Exception.GetBaseException();
                var failure=error as WeatherException;
                var network=error as WebException;
                weatherIssue=failure!=null?failure.Issue:network!=null&&network.Status==WebExceptionStatus.Timeout?WeatherIssue.Timeout:WeatherIssue.Network;
            }
            outdoor=weatherIssue==WeatherIssue.None?reading.Result:null;
            ApplyWeather();
            nextWeather=DateTime.UtcNow.AddMinutes(outdoor==null?10:30);
            EndWeatherRequest();
            RefreshWeatherStatus();
        }
        void WeatherSource(string value){
            EndWeatherRequest();
            weatherSource=value;outdoor=null;weatherIssue=WeatherIssue.None;
            UpdateCalendar(DateTime.Today);
            ApplyWeather();
            if(value.Length>0&&!smoke)CheckWeatherLink(DateTime.UtcNow);
            if(!smoke)Registry.SetValue(Preferences,"OutdoorSource",value);
            if(!smoke&&value.Length>0&&!offline)BeginWeather(value=="@device");
            else RefreshWeatherStatus();
        }
        ToolStripMenuItem WeatherMenu(){
            var group=new ToolStripMenuItem(Lang.T("室外天气"));
            var status=group.DropDownItems.Add(WeatherStatus());status.Name="weatherStatus";status.Enabled=false;
            group.DropDownItems.Add("Open-Meteo").Enabled=false;
            group.DropDownItems.Add("使用 Windows 定位",null,(s,e)=>WeatherSource("@device")).ToolTipText=L("向 Open-Meteo 发送大致位置，查询室外天气","Send approximate coordinates to Open-Meteo");
            if(weatherSource=="@device")group.DropDownItems.Add(L("打开 Windows 位置设置","Windows location settings"),null,(s,e)=>
                Process.Start(new ProcessStartInfo("ms-settings:privacy-location"){UseShellExecute=true}));
            group.DropDownItems.Add("设置城市…",null,(s,e)=>{
                string name=Microsoft.VisualBasic.Interaction.InputBox(L("输入城市名，如「北京」或「New York, US」。","Enter a city, e.g. London or New York, US."),Lang.T("室外天气"),weatherSource=="@device"?"":weatherSource).Trim();
                if(name.Length>0&&name.Length<=120)WeatherSource(name);
            });
            if(weatherSource.Length>0)group.DropDownItems.Add(L("重新查询","Retry weather"),null,(s,e)=>WeatherSource(weatherSource));
            group.DropDownItems.Add(L("仅按月份","Use seasonal weather only"),null,(s,e)=>WeatherSource(""));
            return group;
        }
    }
}
