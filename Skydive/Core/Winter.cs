using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static System.Math;
using static Skydive.Paint;
namespace Skydive;

internal sealed partial class Controller
{
    WinterScene? snow;
    internal void SetWinter(bool on)
    {
        Settings.Winter=on;
        WinterScene.Hats=on;
        if(!testing&&!Paths.Recovery)Settings.Save();
        if(!on){snow?.Stop();snow=null;}
        else if(!testing&&!Paths.Recovery&&snow==null){
            try{snow=new WinterScene(this,()=>dock?.Bar.IsHitTestVisible==true?dock.Bar:null);}
            catch(Exception e){Paths.Log("winter",e);}
        }
    }
}

// One small particle simulation. The transparent surface is never a mouse or focus target.
internal sealed class WinterScene : FrameworkElement
{
    internal static bool Hats;
    static readonly Geometry Fold=Geometry.Parse("M25,36 Q43,-2 73,1 C98,2 103,12 108,31 Q97,21 85,25 L85,33Z");
    static readonly Geometry Trim=Geometry.Parse("M23,34 C34,23 68,16 87,22 Q95,27 87,34 C62,32 42,39 31,44 Q20,44 23,34 Z");
    static readonly Geometry Seam=Geometry.Parse("M64,20 Q73,9 86,11 Q79,11 79,23Z");
    static readonly Brush Red=Mix(66,(0,"B30C38"),(.36,"F5474F"),(.71,"D6183A"),(1,"880C27"));
    static readonly Brush Wool=Mix(92,(0,"FFFFFF"),(.54,"F1FDFF"),(1,"BFD6EF"));
    static WinterScene(){Fold.Freeze();Trim.Freeze();Seam.Freeze();}
    internal static void Hat(DrawingContext dc,double hop,double time){
        dc.PushTransform(new TranslateTransform(0,4+hop));
        dc.PushTransform(new RotateTransform(Sin(time*3)*1.8,56,31));
        dc.DrawGeometry(Red,Line("A0B6102B",1.3),Fold);
        dc.DrawGeometry(Ink("7594052B"),null,Seam);
        dc.DrawGeometry(Wool,Line("EAFFFFFF",1.4),Trim);
        dc.DrawEllipse(Wool,Line("DAFFFFFF",1.3),new(106,31+1.6*Sin(time*3.4)),10,10);
        dc.DrawEllipse(Brushes.White,null,new(103,28),3,2);
        dc.Pop();dc.Pop();
    }

    struct Snowflake{public double X,Y,Speed,Size,Phase,Velocity;}
    struct Puff{public double X,Y,Vx,Vy,Life,Radius;}
    readonly Puff[] puffs=new Puff[72];
    int cursor;
    Point? lastMouse;
    internal double Depth(int surface)=>drifts[surface].Sum();
    internal int Flying=>puffs.Count(p=>p.Life>0);
    readonly Random random;
    readonly Snowflake[] flakes;
    readonly double[][] drifts=[new double[36],new double[86]];
    readonly Rect[] ledges=[Rect.Empty,Rect.Empty];
    readonly DispatcherTimer timer=new(DispatcherPriority.Background);
    readonly Func<FrameworkElement?>? bar;
    readonly Controller? sky;
    readonly Window? layer;
    double clock;
    long last;
    internal int Settled{get;private set;}
    internal WinterScene(int seed,double width,double height){
        Width=width;Height=height;IsHitTestVisible=false;
        random=new(seed);
        flakes=new Snowflake[Clamp((int)(width*height/22000),36,109)];
        for(int i=0;i<flakes.Length;i++)Spawn(ref flakes[i],true);
    }
    internal WinterScene(Controller owner,Func<FrameworkElement?> dock)
        :this(Environment.TickCount,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight){
        sky=owner;bar=dock;
        layer=new Window{ShowInTaskbar=false,ShowActivated=false,Topmost=true,WindowStyle=WindowStyle.None,
            Background=Brushes.Transparent,AllowsTransparency=true,Focusable=false,IsHitTestVisible=false,
            ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,
            Left=0,Top=0,Width=Width,Height=Height,Content=this,Title="Sky · Снег"};
        layer.SourceInitialized+=(_,_)=>TaskbarLease.Tool(layer,true,true);
        timer.Tick+=Tick;
        timer.Interval=TimeSpan.FromMilliseconds(90);
        timer.Start();
    }
    static bool Desktop(){
        var h=Win.GetForegroundWindow();
        if(h==0)return false;
        if(Win.Class(h) is "Progman" or "WorkerW" or "Shell_TrayWnd")return true;
        return Win.Pid(h)==Environment.ProcessId&&!TaskbarLease.Fullscreen();
    }
    void Tick(object? sender,EventArgs e){
        if(layer==null||sky==null)return;
        try{
            if(sky.Settings.SessionPaused||!Desktop()||sky.Studio.IsVisible){
                if(layer.IsVisible){
                    layer.Hide();lastMouse=null;
                    Array.Clear(puffs);
                    foreach(var drift in drifts)Array.Clear(drift);
                }
                last=0;
                timer.Interval=TimeSpan.FromMilliseconds(850);
                return;
            }
            double w=SystemParameters.PrimaryScreenWidth,h=SystemParameters.PrimaryScreenHeight;
            if(w!=Width||h!=Height){layer.Width=Width=w;layer.Height=Height=h;}
            if(!layer.IsVisible)layer.Show();
            var now=Environment.TickCount64;
            bool slow=sky.Settings.ReducedMotion||w*h>3300000;
            var interval=TimeSpan.FromMilliseconds(slow?95:52);
            if(timer.Interval!=interval)timer.Interval=interval;
            Step(last==0?.04:Clamp((now-last)/1000d,.001,.12),BoundsOf(sky.Island.Optic),BoundsOf(bar?.Invoke()),PointFromScreen(Win.Mouse));
            last=now;InvalidateVisual();
        }catch(Exception ex){Paths.Log("winter-frame",ex);Stop();}
    }
    Rect BoundsOf(FrameworkElement? item){
        if(item is not {IsVisible:true,ActualWidth:>28}||PresentationSource.FromVisual(item)==null||
           Window.GetWindow(item)?.Opacity<.01)return Rect.Empty;
        var origin=PointFromScreen(item.PointToScreen(new Point()));
        return new Rect(origin.X+14,origin.Y,item.ActualWidth-28,item.ActualHeight);
    }
    void Spawn(ref Snowflake f,bool first){
        f.Size=.8+1.65*random.NextDouble();
        f.X=random.NextDouble()*Width;
        f.Y=first?random.NextDouble()*Height:-random.NextDouble()*12;
        f.Velocity=0;f.Phase=random.NextDouble()*2*PI;f.Speed=22+f.Size*24;
    }
    void Sweep(int j,Rect next,Point? mouse,double dt){
        var old=ledges[j];ledges[j]=next;
        if(old.IsEmpty)return;
        var shift=next.IsEmpty?new Vector():next.TopLeft-old.TopLeft;
        bool shed=next.IsEmpty||shift.LengthSquared>=1||Abs(old.Width-next.Width)>1;
        var a=lastMouse.GetValueOrDefault();
        var delta=mouse.GetValueOrDefault()-a;
        double length=delta.LengthSquared;
        bool swipe=lastMouse.HasValue&&mouse.HasValue&&length>=4&&length<360000;
        if(!shed&&!swipe)return;
        var snow=drifts[j];
        double w=old.Width/snow.Length;
        for(int i=0;i<snow.Length;i++){
            double h=snow[i];if(h<=0)continue;
            Point pos=new(old.Left+(i+.5)*w,old.Top-h*.5);
            if(!shed){
                var closest=a+delta*Clamp(Vector.Multiply(pos-a,delta)/length,0,1);
                if((pos-closest).LengthSquared>22*22)continue;
            }
            snow[i]=0;
            if(h<.18)continue;
            ref var puff=ref puffs[cursor];
            cursor=(cursor+1)%puffs.Length;
            puff.X=pos.X;puff.Y=pos.Y;
            puff.Vx=Clamp((shed?-shift.X:delta.X)*.43/Max(.01,dt),-220,220)+random.Next(-64,65);
            puff.Vy=-random.Next(48,142)-Min(50,Abs(shift.Y)*3);
            puff.Radius=Min(2.8,.85+h*.42);puff.Life=.45+random.NextDouble()*.35;
        }
    }
    internal void Step(double dt,Rect island,Rect dock,Point? mouse=null){
        clock+=dt;
        Sweep(0,island,mouse,dt);Sweep(1,dock,mouse,dt);lastMouse=mouse;
        foreach(ref var p in puffs.AsSpan()){
            if(p.Life<=0)continue;
            p.Life-=dt;p.Vy+=410*dt;p.Vx*=Max(0,1-1.6*dt);
            p.X+=p.Vx*dt;p.Y+=p.Vy*dt;
        }
        double wind=Sin(clock*.67)*15+Sin(clock*.24)*9;
        for(int j=0;j<2;j++){
            var snow=drifts[j];
            for(int i=0;i<snow.Length;i++)snow[i]=Max(0,snow[i]-dt*.029);
        }
        foreach(ref var f in flakes.AsSpan()){
            f.Velocity+=(wind+Sin(clock*1.6+f.Phase)*14-f.Velocity)*Min(1,dt*2);
            f.X=(f.X+Width+f.Velocity*dt)%Width;
            double prior=f.Y;f.Y+=f.Speed*dt;
            bool hit=false;
            for(int j=0;j<2&&!hit;j++){
                var surface=ledges[j];
                if(surface.IsEmpty||f.X<surface.Left||f.X>surface.Right)continue;
                var snow=drifts[j];
                int bin=Clamp((int)((f.X-surface.Left)/surface.Width*snow.Length),0,snow.Length-1);
                double y=surface.Top-snow[bin];
                if(prior>y||f.Y<y)continue;
                for(int i=Max(0,bin-2);i<=Min(snow.Length-1,bin+2);i++)
                    snow[i]=Min(6.5,snow[i]+f.Size*(1-Abs(i-bin)*.32));
                hit=true;Settled++;
            }
            if(hit||f.Y>Height+5)Spawn(ref f,false);
        }
    }
    static readonly Brush[] shades=[Ink("88D8EEFF"),Ink("BDD9F3FF"),Ink("E9FFFFFF")];
    protected override void OnRender(DrawingContext dc){
        foreach(ref readonly var p in puffs.AsSpan()){
            if(p.Life<=0)continue;
            double size=p.Radius*Min(1,p.Life*4);
            dc.DrawEllipse(shades[Min(2,(int)(p.Life*7))],null,new(p.X,p.Y),size,size);
        }
        foreach(var f in flakes)dc.DrawEllipse(shades[Clamp((int)f.Size,0,2)],null,new(f.X,f.Y),f.Size,f.Size);
        for(int j=0;j<2;j++){
            var ledge=ledges[j];if(ledge.IsEmpty)continue;
            var snow=drifts[j];double width=ledge.Width/snow.Length;
            for(int i=0;i<snow.Length;i++){
                double n=snow[i];if(n<.18)continue;
                dc.DrawEllipse(shades[2],null,new(ledge.Left+(i+.5)*width,ledge.Top+.7-n*.43),width*.91,.72+n*.64);
            }
        }
    }
    internal void Stop(){timer.Stop();timer.Tick-=Tick;layer?.Close();}
}
