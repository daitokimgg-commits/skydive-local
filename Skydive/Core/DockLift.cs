using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static System.Math;

namespace Skydive;

// A short-lived, input-transparent surface local to the launching icon.
// No screenshot, reparenting, or modification of an application's own HWND.
internal sealed class DockLift:Window
{
    readonly Grid scene=new(){IsHitTestVisible=false};
    readonly System.Windows.Shapes.Path drop=new(){
        Stretch=Stretch.None,Width=276,Height=194,
        Fill=Paint.Mix(108,(0,"7099C5ED"),(.45,"573B465B"),(1,"40FFFFFF")),
        Stroke=Crystal.Rim(),StrokeThickness=1.6};
    readonly ScaleTransform scale=new();
    readonly TranslateTransform move=new();
    readonly DispatcherTimer stop=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(850)};
    TimeSpan? last;
    double elapsed;
    internal DockLift(AppEntry app,Point source)
    {
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        ShowActivated=false;Focusable=false;ShowInTaskbar=false;Topmost=true;IsHitTestVisible=false;
        WindowStartupLocation=WindowStartupLocation.Manual;Background=Brushes.Transparent;
        Width=276;Height=194;Left=source.X-138;Top=source.Y-172;
        var icon=DockVisuals.Icon(app,62);icon.Width=icon.Height=62;
        icon.RenderTransformOrigin=new Point(.5,.5);
        icon.RenderTransform=new TransformGroup{Children={scale,move}};
        scene.Children.Add(drop);scene.Children.Add(icon);Content=scene;
        SourceInitialized+=(_,_)=>TaskbarLease.Tool(this,true,true);
        Draw(0);
        Loaded+=(_,_)=>{CompositionTarget.Rendering+=Frame;stop.Start();};
        stop.Tick+=(_,_)=>Close();
        Closed+=(_,_)=>{stop.Stop();CompositionTarget.Rendering-=Frame;};
    }
    internal static Geometry Shape(double p,out double centre)
    {
        double f=1-Pow(1-Min(1,p),3);
        centre=172-106*f;
        double rx=17+107*f*f,ry=17+44*f;
        double throat=Max(.3,16*(1-f*f));
        double end=Min(188,centre+ry+Sin(p*PI)*64);
        double y=centre+ry*.75;
        var g=new StreamGeometry();
        using(var path=g.Open()){
            path.BeginFigure(new(138-rx,centre),true,true);
            path.BezierTo(new(138-rx,centre-ry),new(138-rx*.8,centre-ry),new(138,centre-ry),true,true);
            path.BezierTo(new(138+rx*.8,centre-ry),new(138+rx,centre-ry),new(138+rx,centre),true,true);
            path.BezierTo(new(138+rx,y),new(138+rx*.85,centre+ry),new(138+rx*.5,centre+ry),true,true);
            path.BezierTo(new(138+throat,centre+ry),new(138+throat,end),new(138,end),true,true);
            path.BezierTo(new(138-throat,end),new(138-throat,centre+ry),new(138-rx*.5,centre+ry),true,true);
            path.BezierTo(new(138-rx*.85,centre+ry),new(138-rx,y),new(138-rx,centre),true,true);
        }
        g.Freeze();return g;
    }
    void Draw(double p)
    {
        drop.Data=Shape(p,out double y);
        move.Y=y-97;
        scale.ScaleX=scale.ScaleY=.62+.5*Sin(p*PI*.84);
        double fade=Clamp((p-.46)/.54,0,1);
        scene.Opacity=(1-fade*fade*(3-2*fade))*Min(1,p*8);
    }
    void Frame(object? s,EventArgs e)
    {
        var time=((RenderingEventArgs)e).RenderingTime;
        elapsed+=Clamp((time-(last??time)).TotalMilliseconds,0,42);
        last=time;
        if(elapsed>=380||Motion.CalmNow){Close();return;}
        Draw(elapsed/380);
    }
}

internal sealed partial class SkyDock
{
    DockLift? lift;
    void Lift(AppEntry app,FrameworkElement? mark=null)
    {
        if(disposed||preview||Motion.CalmNow||!IsVisible)return;
        try{
            mark??=anchors.GetValueOrDefault("app/"+app.Key)??anchors.GetValueOrDefault("apps");
            if(mark==null||!mark.IsVisible||PresentationSource.FromVisual(mark) is not {} src)return;
            var at=mark.PointToScreen(new Point(mark.ActualWidth*.5,mark.ActualHeight*.5));
            var pos=src.CompositionTarget.TransformFromDevice.Transform(at);
            lift?.Close();
            var flight=lift=new DockLift(app,pos);
            flight.Closed+=(_,_)=>{if(ReferenceEquals(lift,flight))lift=null;};
            flight.Show();
        }catch(Exception e){Paths.Log("dock-lift",e);}
    }
}
