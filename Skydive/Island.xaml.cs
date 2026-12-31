using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using static Skydive.Paint;

namespace Skydive;
public partial class Island:Window
{
    private readonly Rectangle[] bars=new Rectangle[5];
    private readonly DispatcherTimer timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(57)};
    private Point? drag;
    private double startX,startY;
    private bool moving,mini,replying;
    private double oldLeft,oldTop;
    private long transientUntil;
    private string hint="Слушаю «Скай»";
    private bool active=true;
    internal Action? OpenPanel,SpeakNow,Popup,Moved,CancelJob;
    internal Func<float>? Meter {get;set;}
    internal bool Busy { get; set; }
    public Island()
    {
        InitializeComponent();Optic.InkTarget=this;Optic.SlowWhenIdle=true;Satellite.SlowWhenIdle=true;BindMedia();InitCapsule();
        for(int i=0;i<bars.Length;i++)
        {
            var b=bars[i]=new Rectangle { Width=3.1,RadiusX=1.6,RadiusY=1.6,Fill=Brushes.White };
            Bars.Children.Add(b);Canvas.SetLeft(b,2+5.25*i);
        }
        timer.Tick+=(_,_)=>Tick();
        IsVisibleChanged+=(_,_)=>{if(IsVisible)timer.Start();else timer.Stop();};
        Loaded+=(_,_)=>Tick();
        MicButton.Click+=(_,_)=>{if(Busy)CancelJob?.Invoke();else SpeakNow?.Invoke();};
        MouseRightButtonUp+=(_,e)=>{Popup?.Invoke();e.Handled=true;};
        MouseLeftButtonDown+=(_,e)=>
        {
            if(e.Handled||notice!=null||recording)return;
            drag=Win.Mouse;startX=Left;startY=Top;moving=false;CaptureMouse();e.Handled=true;
        };
        MouseMove+=(_,e)=>
        {
            if(!drag.HasValue || e.LeftButton!=MouseButtonState.Pressed)return;
            var diff=Win.Mouse-drag.Value;
            if(!moving&&diff.Length<5)return;
            var dpi=VisualTreeHelper.GetDpi(this);
            moving=true;Pet.State=Mood.Drag;
            Left=startX+diff.X/dpi.DpiScaleX;Top=startY+diff.Y/dpi.DpiScaleY;
            Optic.Schedule();
        };
        MouseLeftButtonUp+=(_,e)=>
        {
            if(!drag.HasValue)return;
            var dy=Win.Mouse.Y-drag.Value.Y;var dx=Win.Mouse.X-drag.Value.X;
            ReleaseMouseCapture();drag=null;
            if(moving)
            {
                Pet.State=Mood.Idle;Pet.React(Mood.Watch);
                if(dy>80&&Math.Abs(dx)<45){Left=startX;Top=startY;OpenPanel?.Invoke();}
                else Moved?.Invoke();
            }
            else{Pet.React(Mood.Love);OpenPanel?.Invoke();}
            e.Handled=true;
        };
    }

    internal void Compact(bool on)
    {
        if(notice!=null||recording){mini=on;return;}
        Satellite.Visibility=Visibility.Collapsed;
        if(showingTrack)DismissTrack();
        if(replying){HideMovies();replying=false;Left=oldLeft;Top=oldTop;ReplyScroll.Visibility=Visibility.Collapsed;Caption.Visibility=Visibility.Visible;}
        mini=on;
        ResizeDial();Height=on?109:82;
        Optic.Margin=on?new Thickness(11,8,11,62):new Thickness(11,10,11,11);
        Pet.Margin=on?new Thickness((Width-69)*.5,40,0,0):new Thickness(10,6,0,0);
        Pet.Width=Pet.Height=on?69:70;
        Heading.FontSize=on?14:19;
        Sub.MaxWidth=on?Math.Max(52,Width-92):Math.Max(62,Width-144);
        Sub.FontSize=!on&&Width<255?10.9:11.5;
        Bottom.Visibility=on?Visibility.Collapsed:Visibility.Visible;
        Body.ColumnDefinitions[0].Width=new GridLength(on?5:61);
        Body.ColumnDefinitions[2].Width=new GridLength(on?32:39);
        MicButton.Width=MicButton.Height=on?30:37;
        Bars.LayoutTransform=new ScaleTransform(on?.70:.86,on?.70:.86);
    }
    internal void ShowReply(string text)
    {
        if(!IsVisible||string.IsNullOrWhiteSpace(text)||notice!=null)return;
        if(recording)Recording(false);
        if(showingTrack)DismissTrack();
        if(!replying){oldLeft=Left;oldTop=Top;var save=mini;Compact(false);mini=save;replying=true;}
        if(PickList?.Invoke(text) is {Length:>0} picks){ShowMovies(text,picks);return;}
        HideMovies();Reply.Text=text;
        ReplyScroll.Visibility=Visibility.Visible;Caption.Visibility=Visibility.Collapsed;
        double target=Math.Clamp(374+Math.Ceiling(text.Length/42d)*62,390,Math.Max(390,Math.Min(796,SystemParameters.WorkArea.Width-24)));
        double actual=Math.Min(target,Math.Max(340,SystemParameters.WorkArea.Width-Aside-10));
        Reply.Measure(new Size(actual-163,double.PositiveInfinity));if(ReplyScroll.VerticalOffset>0&&!ReplyScroll.IsMouseOver)ReplyScroll.ScrollToTop();
        Expanded(actual,Math.Clamp(Reply.DesiredSize.Height+54,98,SystemParameters.WorkArea.Height*.68),oldLeft,oldTop,11);
        Pet.Margin=new Thickness(12,(Height-70)/2,0,0);
        transientUntil=Environment.TickCount64+Math.Clamp(5500+text.Length*68,6500,22000);
        Reply.ToolTip="Полный ответ в диалоге";
        Optic.Schedule();
    }
    internal void Toast(string label,int ms=3600)
    {
        if(notice!=null||recording)return;
        if(showingTrack)DismissTrack();
        if(replying)Compact(mini);
        transientUntil=Environment.TickCount64+ms;
        Heading.TextTrimming=TextTrimming.CharacterEllipsis;
        Sub.Text=label;
        if(mini){
            Height=128;Bottom.Visibility=Visibility.Visible;
            Pet.Margin=new Thickness((Width-69)*.5,59,0,0);
        }
        Caption.ToolTip=label;
    }
    internal void Activity(bool on,string text)
    {
        hint=text;active=on;
        Led.Fill=Ink(on?"7AFCDA":"FFC88B");
        if(Environment.TickCount64>transientUntil)Sub.Text=text;
        Bars.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        Muted.Visibility=on?Visibility.Collapsed:Visibility.Visible;
    }
    internal void MeterAt(double t,float level)
    {
        for(int i=0;i<5;i++)
        {
            double e=(.59+.40*Math.Sin(t*10+i*2));
            double h=(i==2?17:i==1?11:i==3?13:7)+level*e*11;
            if(Busy)h=4+e*16;
            bars[i].Height=h;
            Canvas.SetTop(bars[i],(28-h)/2);
        }
    }
    private void Tick()
    {
        long now=Environment.TickCount64;
        if(replying&&IsMouseOver)transientUntil=Math.Max(transientUntil,now+6500);
        if(transientUntil!=0 && now>transientUntil)
        {
            if(replying||mini)Compact(mini);
            Sub.Text=hint;Heading.Text="Sky";Caption.ToolTip=null;transientUntil=0;
        }
        var level=Meter?.Invoke()??0;
        Pet.Level=level;ClockTick(now);LevelTick(now,level);NoticeTick(now);
        MeterAt(now/1000d,level);
        if(Media!=null){_=Media.Refresh();TrackView(Media.Now);}
    }
}
