using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using static Skydive.Paint;
using static System.Math;

namespace Skydive;

internal enum PointerState { Idle, Listen, Think, Move, Press, Paused, Error, Done, Guide }

internal sealed class SkyPointer : Window
{
    const int AnchorX = 84, AnchorY = 76;
    private readonly Queue<(Point point, long time)> trail = new();
    private Point current;
    private double dpi=1;
    private nint handle;
    private PointerState state;
    private string caption="";
    private double phase;
    private int sequence;
    public double Speed {get;set;}=1;
    public Point Hotspot => current;
    public bool InFlight { get; private set; }

    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint order,int x,int y,int width,int height,uint flags);

    public SkyPointer()
    {
        WindowStyle=WindowStyle.None;
        AllowsTransparency=true;
        ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;
        IsHitTestVisible=false;Focusable=false;ShowInTaskbar=false;Topmost=true;ShowActivated=false;
        Width=246;Height=165;
        SourceInitialized+=(_,_) =>
        {
            handle=new WindowInteropHelper(this).Handle;
            SetWindowLongPtrW(handle,-20,GetWindowLongPtrW(handle,-20)|0x08000000|0x80|0x20);
        };
        DpiChanged+=(_,e)=>dpi=e.NewDpi.DpiScaleX;
    }
    private void Locate(Point pt)
    {
        current=pt;
        if(!IsVisible){ Left=-30000; Top=-30000; Show(); dpi=VisualTreeHelper.GetDpi(this).DpiScaleX; }
        SetWindowPos(handle,-1,(int)Round(pt.X-dpi*AnchorX),(int)Round(pt.Y-dpi*AnchorY),0,0,0x0011);
        InvalidateVisual();
    }

    private static Point Lerp(Point a,Point b,double t) => a+(b-a)*t;
    internal static Point Flight(Point a,Point b,double t)
    {
        double f=t*t*t*(t*(6*t-15)+10);
        var normal=new Vector(b.Y-a.Y,a.X-b.X);
        if(normal.Length>0)normal.Normalize();
        var arc=Min(56,(b-a).Length*.115);
        return Lerp(a,b,f)+normal*(arc*4*f*(1-f));
    }

    internal async Task MoveAsync(Point origin,Point target,string text,bool guide, CancellationToken token, Action<Point>? drive = null,bool reduce=false)
    {
        int job=++sequence;
        var start=IsVisible?current:origin;
        state=guide?PointerState.Guide:PointerState.Move;caption=text;
        trail.Clear();InFlight=true;
        double duration=reduce?0:Clamp(80+(.148*(target-start).Length),105,350)/Math.Clamp(Speed,.35,2.1);
        var clock=Stopwatch.StartNew();
        try
        {
            while(true)
            {
                token.ThrowIfCancellationRequested();
                if(job!=sequence)throw new OperationCanceledException();
                double progress=duration<=0?1:Min(1,clock.Elapsed.TotalMilliseconds/duration);
                Point pos=Flight(start,target,progress);
                long now=Environment.TickCount64;
                while(trail.TryPeek(out var item) && now-item.time>130)trail.Dequeue();
                trail.Enqueue((pos,now));
                phase=progress;
                Locate(pos);drive?.Invoke(pos);
                if(progress>=1)break;
                await Task.Delay(10,token);
            }
            trail.Clear();
            if(guide) await Pulse(PointerState.Guide, text, 1350,token);
        }
        finally { InFlight=false; }
    }

    internal async Task Pulse(PointerState next,string text,int ms,CancellationToken token)
    {
        var job=++sequence;
        state=next;caption=text;
        var tm=Stopwatch.StartNew();
        do
        {
            if(job!=sequence)return;
            token.ThrowIfCancellationRequested();
            phase=Min(1,tm.Elapsed.TotalMilliseconds/ms);
            InvalidateVisual();
            await Task.Delay(16,token);
        }while(tm.ElapsedMilliseconds<ms);
    }
    internal void Finish(bool ok,string label)
    {
        if(!IsVisible)return;
        _=CloseAfter(ok?PointerState.Done:PointerState.Error,label);
    }
    private async Task CloseAfter(PointerState next,string text)
    {
        var job=sequence+1;
        await Pulse(next,text,600,CancellationToken.None);
        if(job==sequence)Dismiss();
    }
    internal void BrushAt(Point at)
    {
        ++sequence;state=PointerState.Move;phase=Environment.TickCount64%800/800d;caption="";trail.Clear();Locate(at);
    }
    internal void Dismiss(){++sequence;trail.Clear();Hide();}

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.PushTransform(new TranslateTransform(AnchorX,AnchorY));
        int i=0;
        foreach(var sample in trail)
        {
            var diff=(sample.point-current)/dpi;
            double f=++i/(double)trail.Count;
            dc.PushOpacity(.4*f*f);
            Ellipse(dc,Ink("81E7FF"),diff.X+13,diff.Y+16,8*f,8*f);
            dc.Pop();
        }
        var bounds=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)current.X,(int)current.Y)).Bounds;
        Draw(dc,state,phase,caption,current.Y>bounds.Bottom-dpi*80,current.X>bounds.Right-dpi*140);
        dc.Pop();
    }

    internal static void Draw(DrawingContext dc, PointerState state,double p,string title="",bool above=false,bool left=false)
    {
        var (light,dark,hot) = state switch
        {
            PointerState.Done=>("73FFDC","009871","20DEAA"),
            PointerState.Error=>("FF96A6","DF144C","FF396E"),
            PointerState.Paused=>("FFE193","EE8A15","FFBA44"),
            PointerState.Guide=>("9AE1FF","506AF5","6BD7FF"),
            _=>("CCFFFF","8E67FB","38C8FF")
        };
        bool press=state==PointerState.Press;
        double travel=state==PointerState.Move?Sin(PI*p):0;
        double scale=press?1-.26*Sin(p*PI)+.05*Sin(p*PI*3):state==PointerState.Done?1+.18*Sin(p*PI*2)*Exp(-p*3):1;
        if(LiquidGlass.Calm){scale=1;travel=0;}
        if(state==PointerState.Guide || press || state==PointerState.Listen)
        {
            for(int j=0;j<2;j++)
            {
                double h=(p+j*.44)%1, r=press?6+28*h:13+21*h;
                dc.PushOpacity((1-h)*.79);
                dc.DrawEllipse(null,Line(hot,2.4*(1-h)+.6),new(0,0),r,r);
                dc.Pop();
            }
            if(press)Ellipse(dc,Ink("FFFFFF"),0,0,2.6,2.6);
        }
        dc.PushTransform(new RotateTransform(LiquidGlass.Calm?0:state==PointerState.Error?Sin(p*PI*6)*10*(1-p):-9*travel));
        dc.PushTransform(new ScaleTransform(scale*(1+.1*travel),scale*(1-.085*travel)));
        Ellipse(dc,Glow(.5,.5,.5,(0,"AE"+hot),(.46,"63"+hot),(1,"00"+hot)),15,18,31,31);
        var drop=Shape("M0,0 C6.4,1.1 22.8,4.7 28,10.7 C33.7,17.4 30.2,28.3 22.3,30.5 C16.8,32 11.6,30.4 8.6,25.9 C5,20.6 1.6,6 0,0 Z");
        dc.PushTransform(new TranslateTransform(.6,2.4));
        dc.DrawGeometry(Ink("43122146"),Line("29162234",4),drop);
        dc.Pop();
        dc.DrawGeometry(Mix(63,(0,light),(.5,hot),(1,dark)),Line("FFFFFF",2.35),drop);
        dc.DrawGeometry(Mix(86,(0,"DDFFFFFF"),(.47,"30FFFFFF"),(1,"04FFFFFF")),null,
            Shape("M2.4,2.3 Q25,6 27.5,13 C18,9 11,16 7,18 Q4,8 2.4,2.3 Z"));
        Curve(dc,Line("8CFFF4E8",1.3),new(13,27),new(21,33),new(28,22));
        if(state is PointerState.Done or PointerState.Error or PointerState.Paused)
        {
            Icon(dc,state==PointerState.Done?"M12.5,19 L17,23.5 L25.5,14":state==PointerState.Error?"M18.5,12 L18.5,19.5 M18.5,24 L18.5,24.3":"M15,14 L15,23 M22,14 L22,23","FFFFFF",3);
        }
        else
        {
            dc.PushTransform(new RotateTransform(32,13.3,11.9));
            Ellipse(dc,Ink("DDFFFFFF"),13.3,11.9,2.85,4.9);
            dc.Pop();
            Ellipse(dc,Ink("CEFFFFFF"),21,9.3,1.55,1.35);
            if(state is PointerState.Think or PointerState.Move && !LiquidGlass.Calm)
            {
                dc.PushClip(drop);
                dc.PushTransform(new TranslateTransform(-15+p*58,0));
                dc.DrawGeometry(Mix(0,(0,"00FFFFFF"),(.52,"DAFFFFFF"),(1,"00FFFFFF")),null,Shape("M-8,34 L5,-4 L16,-4 L3,34Z"));
                dc.Pop();dc.Pop();
            }
        }
        dc.Pop();dc.Pop();
        if(title.Length!=0)
        {
            var ft=new FormattedText(title, CultureInfo.GetCultureInfo("ru-RU"),FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),12.5,Brushes.White,1)
                {MaxTextWidth=119, MaxLineCount=1, Trimming=TextTrimming.CharacterEllipsis};
            double x=left?-Min(78,ft.Width+8):11,y=above?-36:37;
            dc.DrawRoundedRectangle(Ink("ED142035"),Line("78"+hot,1.3),new Rect(x,y,ft.Width+21,25),12.5,12.5);
            dc.DrawText(ft,new Point(x+10.5,y+3));
        }
    }
}
