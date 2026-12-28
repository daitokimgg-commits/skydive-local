using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;
using static Skydive.Paint;

namespace Skydive;

public partial class Island
{
    internal Action? WeatherSettings;
    private void OnWeather(object sender,RoutedEventArgs e){e.Handled=true;WeatherSettings?.Invoke();}
    const int Aside=166;
    bool battery,recording,stale;
    bool showClock=true,showWeather=true,twelveHour,weekday,localZone;
    bool HasTime=>showClock||timeLeft!="";
    bool HasDial=>HasTime||showWeather;
    double RestWidth(bool small)
    {
        int dial=(HasTime?55:0)+(showWeather?68:0)+(showClock&&twelveHour?21:0)+(showClock&&weekday?24:0);
        return (small?73:149)+(small?Math.Max(49,dial):Math.Max(86,dial))+(battery?76:0);
    }
    internal void DialSettings(Settings prefs)
    {
        showClock=prefs.ShowClock;showWeather=prefs.ShowWeather;
        twelveHour=prefs.TwelveHour;weekday=prefs.ShowWeekday;localZone=prefs.UsesLocation;
        dialAt=0;ClockTick(Environment.TickCount64);
        if(!replying&&!recording&&notice==null&&!showingTrack)ResizeDial();
    }
    void ResizeDial()
    {
        Width=RestWidth(mini);
        if(mini)Pet.Margin=new Thickness((Width-Pet.Width)*.5,Pet.Margin.Top,0,0);
        Heading.Visibility=mini&&!HasDial&&!battery?Visibility.Visible:Visibility.Collapsed;
    }
    internal DateTimeOffset DialTime()=>localZone&&skyData!=null?skyData.Local(DateTimeOffset.UtcNow):DateTimeOffset.Now;
    internal double RestLeft=>notice!=null||recording?anchorX:showingTrack?dockLeft:replying?oldLeft:Left;
    internal double RestTop=>notice!=null||recording?anchorY:showingTrack?dockTop:replying?oldTop:Top;
    double anchorX,anchorY;
    long dialAt,startedSpeaking;
    string skyHint="Настроить погоду · геолокация только с твоего разрешения";
    Net.Observation? skyData;
    internal void UpdateWeather(Net.Observation? observation,string hint,bool old=false)
    {
        skyHint=hint;skyData=observation;stale=old;dialAt=0;ClockTick(Environment.TickCount64);
    }
    const string Cloud="M5,15 A4.5,4.5 0 0 1 4.7,6 A6,6 0 0 1 16,5.8 A4.6,4.6 0 0 1 16,15 Z";
    static string WeatherPath(int? code)=>code switch{
        null=>Cloud+" M10,7 V12 M7.5,9.5 H12.5",
        0 or 1=>"M16,11 A5,5 0 1 1 6,11 A5,5 0 1 1 16,11 M11,1 V3 M11,19 V21 M1,11 H3 M19,11 H21 M4,4 L5.5,5.5 M16.5,16.5 L18,18 M4,18 L5.5,16.5 M16.5,5.5 L18,4",
        45 or 48=>Cloud+" M1,18 H18 M4,21 H16",
        >=95=>Cloud+" M12,11 L9,17 H13 L10,22",
        >=71 and <=77 or 85 or 86=>Cloud+" M11,17 V23 M8,18 L14,22 M8,22 L14,18",
        >=51=>Cloud+" M6,18 L5,21 M12,18 L11,21 M18,18 L17,21",
        _=>Cloud
    };
    void ClockTick(long now)
    {
        if(dialAt>now)return;
        var local=DialTime();
        var ru=CultureInfo.GetCultureInfo("ru-RU");
        string clock=(weekday?local.ToString("ddd",ru)+" · ":"")+local.ToString(twelveHour?"h:mm tt":"HH:mm",CultureInfo.InvariantCulture);
        dialAt=now+Math.Min(12000,60030-local.Second*1000-local.Millisecond);
        var power=Forms.SystemInformation.PowerStatus;
        float charge=power.BatteryLifePercent;
        bool hasBattery=!power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery)&&charge is >=0 and <=1;
        bool changed=battery!=hasBattery;
        battery=hasBattery;
        var degrees=skyData==null?"—":skyData.Temperature+"°";
        object Dial(bool full)=>new {
            Counter=timeLeft, CounterVisible=timeLeft==""?Visibility.Collapsed:Visibility.Visible, ClockSize=timeLeft==""?16d:13d,
            ClockVisible=showClock?Visibility.Visible:Visibility.Collapsed,
            WeatherVisible=showWeather?Visibility.Visible:Visibility.Collapsed,
            Separator=HasTime&&showWeather?Visibility.Visible:Visibility.Collapsed,
                Clock=clock,Date=local.ToString("dddd, d MMMM",ru)+(localZone&&skyData!=null?" · "+skyData.Zone:" · Windows"),
            Sky=Geometry.Parse(WeatherPath(skyData?.Code)),Hint=skyHint,Degrees=degrees,
            Tone=Ink(stale?"92A6BB":skyData==null?"ABCEED":skyData.Code<2?"FFDC85":"A1E3FF"),
            Power=full&&battery?Visibility.Visible:Visibility.Collapsed,ChargeColor=Ink(charge<.17?"FF907B":"8AF6CD"),
            ChargeWidth=Math.Clamp(charge*14,0,14),ChargeText=$"{charge*100:0}%"
        };
        InlineDial.Content=Dial(true);SideDial.Content=Dial(false);
        if(!replying&&!recording&&notice==null&&!showingTrack){
            if(changed||Width!=RestWidth(mini))ResizeDial();
        }else if(!HasDial)Satellite.Visibility=Visibility.Collapsed;
    }
    void Expanded(double width,double height,double x,double y,double top=10,double bottom=13)
    {
        double left=SystemParameters.VirtualScreenLeft,right=left+SystemParameters.VirtualScreenWidth;
        bool side=HasDial&&(SystemParameters.WorkArea.Width>width+Aside+8||SystemParameters.WorkArea.Width>=680);
        Width=Math.Max(300,Math.Min(width+(side?Aside:0),SystemParameters.WorkArea.Width-10));Height=height;
        if(!double.IsNaN(x))Left=Math.Clamp(x+(RestWidth(mini)-Width)*.5,left,Math.Max(left,right-Width));
        if(!double.IsNaN(y))Top=Math.Clamp(y,SystemParameters.VirtualScreenTop,Math.Max(SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-Height));
        Optic.Margin=new Thickness(12,top,12+(side?Aside:0),bottom);
        Satellite.ActiveGlass=Optic.ActiveGlass;Satellite.TestSource=Optic.TestSource;
        Satellite.Visibility=side?Visibility.Visible:Visibility.Collapsed;
        Satellite.Margin=new Thickness(0,top+Math.Min(14,(Height-top-bottom-46)/2),12,0);
        Optic.Schedule();if(side)Satellite.Schedule();
    }

    readonly List<Rectangle> levelBars=[];
    void InitCapsule()
    {
        ClockTick(Environment.TickCount64);
        foreach(var line in new[]{VoiceStripe,VoiceLine})
        for(int i=0;i<27;i++){
            var rect=new Rectangle{Fill=Ink(i%4==0?"75DAFF":"489EFF"),RadiusX=2,RadiusY=2,Width=3.6,Height=4,Margin=new Thickness(1.6,0,1.6,0),VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(rect);levelBars.Add(rect);
        }
        EndCapture.Click+=(_,_)=>CancelJob?.Invoke();
        MovieMore.Click+=(_,_)=>Pick("ещё варианты");MovieClose.Click+=(_,_)=>Pick("");
        InitNotices();
    }
    internal void Recording(bool on)
    {
        if(on==recording||notice!=null)return;
        if(on){
            if(showingTrack)DismissTrack();
            if(replying)Compact(mini);
            anchorX=Left;anchorY=Top;transientUntil=0;startedSpeaking=Environment.TickCount64;
            recording=true;
            Body.Visibility=Pet.Visibility=Visibility.Collapsed;
            RecordingPane.Visibility=Visibility.Visible;TimeSpoken.Text="0:00";
            Expanded(343,78,anchorX,anchorY);Motion.Reveal(Root,new Point(.5,.4));
        }else{
            recording=false;RecordingPane.Visibility=Visibility.Collapsed;
            RestoreDock();
        }
    }
    void RestoreDock()
    {
        Body.Visibility=Pet.Visibility=Visibility.Visible;
        Left=anchorX;Top=anchorY;transientUntil=0;
        Compact(mini);Sub.Text=hint;Motion.Appear(Body);
    }
    void LevelTick(long now,float level)
    {
        if(recording)TimeSpoken.Text=TimeLabel((now-startedSpeaking)/1000d);
        if(!recording&&!dictating)return;
        int offset=recording?27:0;
        for(int i=0;i<27;i++){
            var r=levelBars[offset+i];
            double target=3+Math.Clamp(level*1.35,0,1)*(5+18*Math.Abs(Math.Sin(i*2.7-now*.009)*Math.Cos(i*.84+now*.002)));
            r.Height=LiquidGlass.Calm?target:r.Height*.5+target*.5;
        }
    }
}
