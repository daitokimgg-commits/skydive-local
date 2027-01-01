using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using static Skydive.Paint;
using static System.Math;

namespace Skydive;

public enum Mood { Idle, Watch, Listen, Think, Work, Joy, Love, Sad, Sleep, Stop, Speak, Surprise, Drag, Dance, Cinema, Pause, Peek, Stretch }

public sealed class Companion : FrameworkElement
{
    internal Mood? Playback {get;set;}
    double velocityX,velocityY;
    long motionAt;
    public Mood State { get; set; }
    public bool Follow { get; set; } = true;
    public bool Reduced { get; set; }
    public float Level { get; set; }
    private double lookX, lookY;
    private Mood fleeting;
    private long until, lastMove = Environment.TickCount64;
    private Point lastPt;
    private Mood lastMood;
    private int lastVariant=-1;
    private bool painted;
    private readonly DispatcherTimer timer;
    private readonly Stopwatch time = Stopwatch.StartNew();

    public Companion()
    {
        timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) => { if (IsVisible) { Tick(); timer.Start(); } else timer.Stop(); };
        Unloaded += (_,_) => timer.Stop();
        MouseEnter += (_, _) => React(Mood.Watch, 750);
    }

    public void React(Mood mood, int ms = 1300)
    {
        fleeting = mood;
        until = Environment.TickCount64 + ms;
        InvalidateVisual();
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (PresentationSource.FromVisual(this) == null) return;
        var pos = System.Windows.Forms.Cursor.Position;
        var at = PointFromScreen(new Point(pos.X, pos.Y));
        if ((lastPt - at).LengthSquared > 4)
        {
            if (Follow && (lastPt - at).LengthSquared > 90000 && now - lastMove < 250 && State == Mood.Idle && now > until)
                React(Mood.Surprise, 780);
            lastMove = now;
            lastPt = at;
        }
        double x = at.X - ActualWidth * .5, y = at.Y - ActualHeight * .54;
        var d = Sqrt(x * x + y * y) + 60;
        var k = Reduced || !Follow ? 0 : 1;
        double dt=Clamp((now-motionAt)/1000d,.009,.06);motionAt=now;
        void FollowSpring(ref double pos,ref double speed,double desired)
        {
            double diff=pos-desired,sy=speed+diff*11,decay=Exp(-11*dt);
            speed=(speed-sy*11*dt)*decay;pos=desired+(diff+sy*dt)*decay;
        }
        FollowSpring(ref lookX,ref velocityX,k*x/d);FollowSpring(ref lookY,ref velocityY,k*y/d);
        bool resting=Playback==null&&State==Mood.Idle&&now>until&&!IsMouseOver;
        bool still=resting&&(!Follow||now-lastMove>2500);
        // A reduced, fixed dock icon has no animation. Keep state/skin changes
        // live without re-rasterising its 3D model on every timer pulse.
        var interval=TimeSpan.FromMilliseconds(Reduced?(Follow?180:450):still?(now-lastMove>56000?240:110):resting?36:24);
        if(timer.Interval!=interval)timer.Interval=interval;
        var pose=now<until?fleeting:Playback??State;
        if(Reduced&&painted&&lastHat==WinterScene.Hats&&pose==lastMood&&SkySculpture.Choice==lastVariant&&resting)return;
        painted=true;lastMood=pose;lastVariant=SkySculpture.Choice;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        lastHat=WinterScene.Hats;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var now = Environment.TickCount64;
        var mood = now < until && State is not (Mood.Work or Mood.Listen or Mood.Think or Mood.Drag) ? fleeting : State;
        if (mood == Mood.Idle)
        {
            if(Playback is Mood playing)mood=playing;
            else if (IsMouseOver) mood = Mood.Watch;
            else if(now-lastMove>56000)mood=Mood.Sleep;
            else if(now-lastMove>5000&&time.Elapsed.TotalSeconds%23 is >16 and <19)mood=Mood.Stretch;
            else if(now-lastMove>2000&&time.Elapsed.TotalSeconds%17 is >7 and <9.5)mood=Mood.Peek;
        }
        double d = Min(ActualWidth, ActualHeight);
        dc.PushTransform(new TranslateTransform((ActualWidth - d) / 2, (ActualHeight - d) / 2));
        dc.PushTransform(new ScaleTransform(d / 128, d / 128));
        Draw(dc, mood, Reduced ? 1.4 : time.Elapsed.TotalSeconds, lookX, lookY, Level, renderer);
        dc.Pop(); dc.Pop();
    }

    static readonly Brush Shade = Glow(.5, .5, .5, (0,"A00E1747"), (1,"0012224F"));
    static readonly Brush Star = Mix(55, (0, "FFFDD2"), (.52, "FFE076"), (1, "FF9A54"));
    static readonly Geometry Spark = Shape("M0,-11 C2,-3 3,-2 10,0 C3,2 2,3 0,11 C-2,3 -3,2 -10,0 C-3,-2 -2,-3 0,-11Z");
    static readonly Geometry Heart = Shape("M0,8 C-18,-3 -5,-14 0,-6 C5,-14 18,-3 0,8Z");

    static void Trinket(DrawingContext dc, Geometry geometry, Brush brush, double x, double y, double scale, double angle = 0)
    {
        dc.PushTransform(new TranslateTransform(x, y)); dc.PushTransform(new RotateTransform(angle));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(brush, Line("AFFFFFFF", 1.0), geometry);
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    bool lastHat;
    private readonly SkySculpture renderer = new(156);
    public static void Draw(DrawingContext dc, Mood mood, double t, double gazeX = 0, double gazeY = 0, double level = 0, SkySculpture? instance = null)
    {
        bool work = mood == Mood.Work, focus = work || mood == Mood.Think;
        bool happy = mood is Mood.Joy or Mood.Love, sleep = mood == Mood.Sleep;
        bool listen = mood == Mood.Listen, sad = mood == Mood.Sad;
        double pulse = Sin(t * (sleep ? 2 : 3.2));
        double tap = Sin(t * 18);
        double hop = happy ? -4.5*(1-Cos(t*7.5))*.5 : mood==Mood.Dance? -2.7*(1-Cos(t*6.2))-2*level:work?.82*Sin(t*12):sleep?4:-2.2*pulse;
        if(instance!=null)hop=instance.EaseHop(hop,t);
        Ellipse(dc, Shade, 64, 117, 43 + hop, 8);
        var bmp = (instance ?? new SkySculpture(320)).Frame(mood,(float)t,(float)gazeX,(float)gazeY,(float)level,instance!=null);
        dc.DrawImage(bmp, new Rect(0,hop,128,128));
        if(WinterScene.Hats)WinterScene.Hat(dc,hop,t);
        if(mood==Mood.Dance){for(int i=0;i<2;i++)Trinket(dc,Spark,Star,15+i*97,28+7*Sin(t*3+i*2),.4+.22*level,t*23);}
        else if (work)
        {
            Trinket(dc, Spark, Star,112,30,.56+.16*tap);
        }
        else if (mood == Mood.Think || sleep)
        {
            for (int j = 0; j < 3; j++)
            {
                var q = Sin(t*5-j*1.6);
                if (sleep)
                {
                    dc.PushTransform(new TranslateTransform(95 + j * 9, 28 - j * 9 + 1.5 * q));
                    dc.PushTransform(new ScaleTransform(.64+j*.23,.64+j*.23));
                    Icon(dc,"M-4,-4 L4,-4 L-4,4 L4,4","C4F1FF",2.5);
                    dc.Pop(); dc.Pop();
                }
                else Ellipse(dc, Ink("F5FFFF"), 91+j*11, 15-3*q, 3.2+.65*q,3.2+.65*q);
            }
        }
        else if (happy || mood == Mood.Watch)
        {
            Trinket(dc, happy ? Heart : Spark, happy ? Ink("FF82AE") : Star, 16, 28 + 4*pulse, .82+.1*pulse,-15);
            Trinket(dc, Spark, Star,110,23-2*pulse,.68-.1*pulse,12);
        }
        else if (listen)
        {
            foreach (int i in new[] { -1, 1 })
                for (int j=0; j<2; ++j)
                {
                    double x=64+i*(53+j*6), s=7+level*5+j*3;
                    Curve(dc,Line("D6FAFF",2.7),new(x,60-s),new(x+6*i,60),new(x,60+s));
                }
        }
        else if (sad) Ellipse(dc, Ink("BBF8FFFF"), 38, 81+5*pulse, 3, 5);
    }
}
