using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static System.Math;
namespace Skydive;

// A short-lived compositor preview of the selected window only. No pixel capture or resizing other apps.
internal sealed class DockFlight : Window
{
    const int Slices=18;
    [StructLayout(LayoutKind.Sequential)] struct Area{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct SizePx{public int W,H;}
    [StructLayout(LayoutKind.Sequential)] struct Thumbnail{
        public uint Flags;public Area Dest,Source;public byte Alpha;public int Visible,Client;
    }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(nint destination,nint source,out nint thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(nint thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(nint thumb,ref Thumbnail props);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(nint thumb,out SizePx size);
    readonly List<nint> handles=[];
    readonly System.Windows.Shapes.Path film=new(){Stretch=Stretch.None,Stroke=Crystal.Rim(),StrokeThickness=1.5,
        Fill=Paint.Mix(104,(0,"7097CEDD"),(.54,"512B3B50"),(1,"4664D4D3"))};
    readonly DispatcherTimer guard=new(){Interval=TimeSpan.FromMilliseconds(850)};
    readonly TranslateTransform offset=new();
    readonly ScaleTransform scale=new();
    readonly FrameworkElement icon;
    readonly Point start;
    readonly Rect frame;
    readonly bool reverse;
    SizePx pixels;
    double elapsed;
    TimeSpan? previous;
    internal int Streams=>handles.Count;

    internal DockFlight(AppEntry app,Point source,Rect destination,bool closing,nint hwnd)
    {
        reverse=closing;
        var bounds=Rect.Union(destination,new Rect(source.X-28,source.Y-28,56,56));
        Left=bounds.Left-5;Top=bounds.Top-5;Width=bounds.Width+10;Height=bounds.Height+10;
        start=new Point(source.X-Left,source.Y-Top);
        destination.Offset(-Left,-Top);frame=destination;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        WindowStartupLocation=WindowStartupLocation.Manual;Background=Brushes.Transparent;
        ShowActivated=false;Focusable=false;ShowInTaskbar=false;Topmost=true;IsHitTestVisible=false;
        icon=DockVisuals.Icon(app,56);icon.Width=icon.Height=56;
        icon.RenderTransformOrigin=new Point(.5,.5);
        icon.RenderTransform=new TransformGroup{Children={scale,offset}};
        Content=new Grid{Children={film,icon}};
        SourceInitialized+=(_,_)=>{
            TaskbarLease.Tool(this,true,true);
            if(hwnd==0)return;
            var dest=new WindowInteropHelper(this).Handle;
            for(int i=0;i<Slices;i++){
                if(DwmRegisterThumbnail(dest,hwnd,out var stream)!=0||stream==0){Release();break;}
                handles.Add(stream);
                if(i==0&&(DwmQueryThumbnailSourceSize(stream,out pixels)!=0||pixels.H<64||pixels.W<64)){Release();break;}
            }
        };
        Loaded+=(_,_)=>{Draw(reverse?1:0);CompositionTarget.Rendering+=Frame;guard.Start();};
        guard.Tick+=(_,_)=>Close();
        Closed+=(_,_)=>{guard.Stop();CompositionTarget.Rendering-=Frame;Release();};
    }
    void Release(){
        foreach(var h in handles)DwmUnregisterThumbnail(h);
        handles.Clear();
    }
    static double Ease(double t){t=Clamp(t,0,1);return t*t*(3-2*t);}
    internal static (double left,double right,double y) Band(Point start,Rect rect,double p,double v){
        double y=start.Y+(rect.Top-start.Y)*Ease(p*(1.15-.15*v));
        double span=rect.Height*Ease(p);
        double x=Ease(Clamp((p-.28*v)/.72,0,1));
        double cx=start.X+(rect.Left+.5*rect.Width-start.X)*x;
        double w=16+(.5*rect.Width-16)*x;
        return (cx-w,cx+w,y+v*span);
    }
    void Draw(double p){
        double opacity=Ease(p*9)*Ease((1-p)*6);
        var outline=new StreamGeometry();
        var dpi=VisualTreeHelper.GetDpi(this);
        using(var path=outline.Open()){
            var prev=Band(start,frame,p,0);
            path.BeginFigure(new(prev.left,prev.y),true,true);
            for(int i=0;i<Slices;i++){
                var next=Band(start,frame,p,(i+1d)/Slices);
                path.LineTo(new(next.left,next.y),true,true);
                if(handles.Count==Slices){
                    int y0=(int)Round(prev.y*dpi.DpiScaleY),y1=(int)Round(next.y*dpi.DpiScaleY);
                    var info=new Thumbnail{Flags=15,Visible=y1>y0?1:0,Alpha=(byte)(opacity*235),
                        Source=new(){Left=0,Right=pixels.W,Top=pixels.H*i/Slices,Bottom=pixels.H*(i+1)/Slices},
                        Dest=new(){Left=(int)Round((prev.left+next.left)*.5*dpi.DpiScaleX),Right=(int)Round((prev.right+next.right)*.5*dpi.DpiScaleX),
                            Top=y0,Bottom=Max(y0+1,y1)}};
                    if(DwmUpdateThumbnailProperties(handles[i],ref info)!=0)Release();
                }
                prev=next;
            }
            for(int i=Slices;i>=0;i--){
                var r=Band(start,frame,p,i/(double)Slices);
                path.LineTo(new(r.right,r.y),true,true);
            }
        }
        outline.Freeze();film.Data=outline;film.Opacity=opacity;
        var mid=Band(start,frame,p,.52);
        offset.X=(mid.left+mid.right-Width)*.5;offset.Y=mid.y-.5*Height;
        scale.ScaleX=scale.ScaleY=.62+.65*Sin(PI*p);
        icon.Opacity=Ease((1-p)*(handles.Count>0?1.25:2.5))*Ease(p*14);
    }
    void Frame(object? s,EventArgs e){
        var at=((RenderingEventArgs)e).RenderingTime;
        if(at==previous)return;
        elapsed+=previous.HasValue?Clamp((at-previous.Value).TotalMilliseconds,0,30):8;previous=at;
        double t=elapsed/(reverse?330:380);
        if(t>=1||Motion.CalmNow){Close();return;}
        Draw(reverse?1-t:t);
    }
}

internal sealed partial class SkyDock
{
    DockFlight? flight;
    void Fly(Target target,bool closing,AppEntry? item=null){
        if(disposed||preview||Motion.CalmNow||!IsVisible||PresentationSource.FromVisual(this) is not {} src)return;
        try{
            var app=item??ForWindow(target);
            var anchor=anchors.GetValueOrDefault("app/"+app.Key)??anchors.GetValueOrDefault("view");
            if(anchor?.IsVisible!=true)return;
            var tr=src.CompositionTarget.TransformFromDevice;
            var at=tr.Transform(anchor.PointToScreen(new Point(anchor.ActualWidth*.5,anchor.ActualHeight*.5)));
            var area=DockArea;
            Rect end=new(area.Left+area.Width*.21,area.Top+area.Height*.17,area.Width*.58,area.Height*.63);
            if(target.Alive&&!Win.IsIconic(target.Hwnd)&&Win.GetWindowRect(target.Hwnd,out var r)){
                var actual=new Rect(tr.Transform(new Point(r.Left,r.Top)),tr.Transform(new Point(r.Right,r.Bottom)));
                actual.Intersect(area);
                if(actual.Width>=160&&actual.Height>=100)end=actual;
            }
            if(end.Width*end.Height>3200000||end.Width<96||end.Height<48)return;
            lift?.Close();flight?.Close();
            var view=flight=new DockFlight(app,at,end,closing,
                target.Alive&&!target.Sensitive&&!Win.IsIconic(target.Hwnd)?target.Hwnd:0);
            view.Closed+=(_,_)=>{if(ReferenceEquals(view,flight))flight=null;};
            view.Show();
        }catch(Exception e){Paths.Log("dock-flight",e);}
    }
}
