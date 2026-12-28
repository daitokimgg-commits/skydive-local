using System.Windows;
using Windows.Devices.Geolocation;

namespace Skydive;

internal sealed partial class Controller
{
    CancellationTokenSource? climate;
    DateTimeOffset checkWeather, observed;
    Net.Observation? latestWeather;
    Net.Place? approximate;
    bool fetchingWeather;
    internal static Net.Place Coarse(double latitude,double longitude)=>
        new("Рядом с тобой","",Math.Round(latitude,1),Math.Round(longitude,1));

    void BindWeather()
    {
        Studio.Travel.IsChecked=Settings.TravelWeather;
        Island.WeatherSettings=()=>{
            Open("settings");
            Studio.Dispatcher.InvokeAsync(()=>{Studio.UpdateLayout();Studio.SettingsPane.ScrollToVerticalOffset(Studio.SettingsPane.VerticalOffset+Studio.CapsuleSection.TranslatePoint(new Point(),Studio.SettingsPane).Y-18);},System.Windows.Threading.DispatcherPriority.Loaded);
        };
        Studio.ShowClock.IsChecked=Settings.ShowClock;
        Studio.ShowWeather.IsChecked=Settings.ShowWeather;
        Studio.TwelveHour.IsChecked=Settings.TwelveHour;
        Studio.ShowWeekday.IsChecked=Settings.ShowWeekday;
        Agent.DeviceTime=Island.DialTime;

        void Sync()
        {
            Studio.ShowWeekday.IsEnabled=Studio.TwelveHour.IsEnabled=Settings.ShowClock;
            Studio.Travel.IsEnabled=Settings.ShowClock||Settings.ShowWeather;
            Studio.RefreshDial.IsEnabled=Settings.ShowWeather||Settings.UsesLocation;
            Island.DialSettings(Settings);
            if(!testing&&Island.IsLoaded)SavePosition();
            if(!Settings.ShowWeather&&!Settings.UsesLocation)
                Studio.WeatherStatus.Text=Settings.ShowClock?"Время Windows. Прогноз выключен.":"Часы и погода скрыты.";
            else if(!Settings.UsesLocation)
                Studio.WeatherStatus.Text="Время Windows. Для выбора города скажи «Погода в Казани».";
        }
        Sync();
        void DisplayChanged(object sender,RoutedEventArgs e)
        {
            bool before=Settings.UsesLocation, visible=Settings.ShowWeather;
            Settings.ShowClock=Studio.ShowClock.IsChecked==true;
            Settings.ShowWeather=Studio.ShowWeather.IsChecked==true;
            Settings.TwelveHour=Studio.TwelveHour.IsChecked==true;
            Settings.ShowWeekday=Studio.ShowWeekday.IsChecked==true;
            if(!testing)Settings.Save();
            bool changed=before!=Settings.UsesLocation||visible!=Settings.ShowWeather;
            if(changed)ClearLocation();
            Sync();
            if(changed)_=RefreshWeather();
        }
        foreach(var box in new[]{Studio.ShowWeather,Studio.ShowClock,Studio.TwelveHour,Studio.ShowWeekday})
            box.Click+=DisplayChanged;
        Studio.Travel.Click+=(_,_)=>{
            Settings.TravelWeather=Studio.Travel.IsChecked==true;
            if(!testing)Settings.Save();
            ClearLocation();Sync();
            _=RefreshWeather(true);
        };
        Studio.RefreshDial.Click+=(_,_)=>{
            if(!fetchingWeather)_=RefreshWeather(true);
        };
        Agent.CityChanged=(place,info)=>{
            if(Settings.ShowWeather&&!Settings.TravelWeather&&!disposed){
                ClearLocation();
                SetWeather(place,info);
            }
        };
        Agent.Here=async(day,ct)=>{
            if(!Settings.UsesLocation)return null;
            if(checkWeather<=DateTimeOffset.UtcNow||approximate==null)await RefreshWeather();
            for(int i=0;i<75&&fetchingWeather;i++)await Task.Delay(150,ct);
            ct.ThrowIfCancellationRequested();
            if(approximate is not {} p||!Settings.TravelWeather||DateTimeOffset.UtcNow-observed>TimeSpan.FromMinutes(25))
                return "Пока нет свежей погоды рядом. "+Studio.WeatherStatus.Text;
            if(day==0&&latestWeather!=null)return latestWeather.Report;
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct,climate?.Token??default);
            try{return await Net.Forecast(p,day,linked.Token);}
            catch(OperationCanceledException)when(!ct.IsCancellationRequested){return "Геолокация отключена.";}
        };
    }

    void ClearLocation()
    {
        climate?.Cancel();climate?.Dispose();climate=null;approximate=null;latestWeather=null;
        fetchingWeather=false;checkWeather=default;observed=default;
        Island.UpdateWeather(null,"Настроить погоду");
    }
    void SetWeather(Net.Place p,Net.Observation data)
    {
        observed=DateTimeOffset.UtcNow;checkWeather=observed.AddMinutes(12);
        latestWeather=data;approximate=p;
        var stamp=Settings.UsesLocation?data.Local(observed):observed.ToLocalTime();
        string status=(Settings.ShowWeather?$"{p.Name} · {data.Temperature}° · ":"")+
            (Settings.UsesLocation?$"UTC{stamp:zzz} · ":"")+$"обновлено в {stamp:HH:mm}";
        Island.UpdateWeather(data,data.Report+"\n"+status);
        Studio.WeatherStatus.Text=status;
    }
    async Task RefreshWeather(bool requestAccess=false)
    {
        if(disposed||testing||fetchingWeather)return;
        if(!Settings.UsesLocation&&!Settings.ShowWeather){checkWeather=DateTimeOffset.MaxValue;return;}
        Studio.RefreshDial.IsEnabled=false;
        checkWeather=DateTimeOffset.UtcNow.AddMinutes(3);
        fetchingWeather=true;
        climate?.Dispose();
        var ticket=climate=new CancellationTokenSource();
        var ct=ticket.Token;
        try{
            Net.Place? p;
            if(Settings.UsesLocation){
                if(latestWeather==null)Studio.WeatherStatus.Text="Уточняю погоду рядом…";
                if(requestAccess){
                    var access=await Geolocator.RequestAccessAsync().AsTask(ct);
                    ct.ThrowIfCancellationRequested();
                    if(access!=GeolocationAccessStatus.Allowed)throw new UnauthorizedAccessException();
                }
                var locator=new Geolocator{DesiredAccuracy=PositionAccuracy.Default};
                var geo=await locator.GetGeopositionAsync(TimeSpan.FromMinutes(3),TimeSpan.FromSeconds(15)).AsTask(ct);
                var pos=geo.Coordinate.Point.Position;
                if(DateTimeOffset.UtcNow-geo.Coordinate.Timestamp>TimeSpan.FromMinutes(15))throw new TimeoutException();
                ct.ThrowIfCancellationRequested();
                p=Coarse(pos.Latitude,pos.Longitude);
                if(approximate!=null&&approximate!=p){
                    approximate=null;latestWeather=null;Island.UpdateWeather(null,"Обновляю местный прогноз…");
                }
            }else p=Paths.Read<Net.Place?>("city.json",null);
            if(p==null){Studio.WeatherStatus.Text="Включи геолокацию или скажи «Погода в Казани».";checkWeather=DateTimeOffset.UtcNow.AddMinutes(12);return;}
            var data=await Net.Observe(p,0,ct);
            if(!ct.IsCancellationRequested&&!disposed)SetWeather(p,data);
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(UnauthorizedAccessException){
            if(ct.IsCancellationRequested||disposed)return;
            approximate=null;latestWeather=null;observed=default;
            Island.UpdateWeather(null,"Нет доступа к местоположению · часы Windows");
            Studio.WeatherStatus.Text="Нет доступа к геолокации. Разреши её в параметрах Windows и нажми «Обновить сейчас». Пока показываю время Windows.";
        }
        catch(Exception){
            if(ct.IsCancellationRequested||disposed)return;
            string reason=Settings.TravelWeather?"Не удалось обновить точку или прогноз. Проверь геолокацию Windows и подключение.":"Сервис погоды не ответил.";
            if(DateTimeOffset.UtcNow-observed>TimeSpan.FromMinutes(25))latestWeather=null;
            string stale=latestWeather==null?"":$" Последние данные на {observed.LocalDateTime:HH:mm}.";
            Studio.WeatherStatus.Text=reason+stale+" Повторю через 3 минуты.";
            Island.UpdateWeather(latestWeather,Studio.WeatherStatus.Text,true);
        }
        finally{if(climate==ticket){fetchingWeather=false;if(!disposed)Studio.RefreshDial.IsEnabled=true;}}
    }
}
