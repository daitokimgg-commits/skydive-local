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
    const int Slices=36;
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
    readonly bool launch;
    internal int DrawnFrames{get;private set;}
    internal double MaxGapMs{get;private set;}
    internal double Fraction{get;private set;}
    internal bool ClosingFlight=>reverse;
    SizePx pixels;
    double elapsed;
    TimeSpan? previous;
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Ready=>ready.Task;
    internal int Streams=>handles.Count;

    internal DockFlight(AppEntry app,Point source,Rect destination,bool closing,nint hwnd)
    {
        reverse=closing;launch=hwnd==0&&!closing;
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
        icon.Opacity=film.Opacity=0;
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
        Loaded+=(_,_)=>{
            if(!IsVisible)return;
            Draw(reverse?1:0);CompositionTarget.Rendering+=Frame;guard.Start();
        };
        guard.Tick+=(_,_)=>Close();
        Closed+=(_,_)=>{guard.Stop();CompositionTarget.Rendering-=Frame;Release();ready.TrySetResult();};
    }
    void Release(){
        foreach(var h in handles)DwmUnregisterThumbnail(h);
        handles.Clear();
    }
    static double Ease(double t){t=Clamp(t,0,1);return t*t*(3-2*t);}
    internal static (double left,double right,double y) Band(Point start,Rect rect,double p,double v){
        // A leading broad edge unfurls first. The narrow end stays attached to the dock.
        double height=Ease(p);
        double wave=Ease((p-.31*v)/.69);
        double y=start.Y+(rect.Top-start.Y)*Ease(p*(1.17-.17*v))+rect.Height*height*v;
        double cx=start.X+(rect.Left+.5*rect.Width-start.X)*wave;
        double w=16+(.5*rect.Width-16)*wave;
        return (cx-w,cx+w,y);
    }
    void Draw(double p){
        Fraction=p;DrawnFrames++;
        double opacity=Ease(p*9);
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
                    var info=new Thumbnail{Flags=15,Visible=y1>y0?1:0,Alpha=(byte)(opacity*255),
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
        outline.Freeze();film.Data=outline;
        // A DWM stream can register successfully but stay transparent for an iconic window.
        // Keep the curved glass and the icon visible throughout that hand-off.
        double handoff=launch?Ease((1-p)*3.2):1;
        film.Opacity=opacity*handoff*(handles.Count>0?.68:1);
        var mid=Band(start,frame,p,.52);
        offset.X=(mid.left+mid.right-Width)*.5;offset.Y=mid.y-.5*Height;
        scale.ScaleX=scale.ScaleY=.58+1.04*Sin(PI*p*.78);
        icon.Opacity=Ease(p*11)*Ease((1-p)*(reverse?4:3));
    }
    void Frame(object? s,EventArgs e){
        var at=((RenderingEventArgs)e).RenderingTime;
        if(at==previous)return;
        var ms=previous.HasValue?(at-previous.Value).TotalMilliseconds:0;
        MaxGapMs=Max(MaxGapMs,ms);elapsed+=Clamp(ms,0,25);previous=at;
        double t=elapsed/(launch?214:reverse?278:305);
        if(t>=1||Motion.CalmNow){
            if(reverse||launch){Close();return;}
            Draw(1);CompositionTarget.Rendering-=Frame;ready.TrySetResult();return;
        }
        Draw(reverse?1-t:t);
    }
}

internal sealed partial class SkyDock
{
    DockFlight? flight;
    [StructLayout(LayoutKind.Sequential)] struct Placement{
        public int Length,Flags,Show,MinX,MinY,MaxX,MaxY,Left,Top,Right,Bottom;
    }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(nint h,ref Placement placement);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int id,out int value,int bytes);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h,int id,ref int value,int bytes);
    const int DisableTransitions=3;
    internal static Rect FlightDestination(nint hwnd,Matrix tr,Rect work){
        var r=new Placement{Length=Marshal.SizeOf<Placement>()};
        if(!GetWindowPlacement(hwnd,ref r))return Rect.Empty;
        if((r.Flags&2)!=0)return work;
        var rect=new Rect(tr.Transform(new Point(r.Left,r.Top)),tr.Transform(new Point(r.Right,r.Bottom)));
        rect.Offset(work.X,work.Y);
        return rect;
    }
    DockFlight? PrepareFlight(Target target,bool closing,AppEntry? item){
        if(disposed||preview||Motion.CalmNow||!IsVisible||!DockInventory.Closable(target)||
           PresentationSource.FromVisual(this) is not {} src)return null;
        var app=item??ForWindow(target);
        var anchor=anchors.GetValueOrDefault("app/"+app.Key)??anchors.GetValueOrDefault("view");
        if(anchor?.IsVisible!=true)return null;
        var tr=src.CompositionTarget.TransformFromDevice;
        var at=tr.Transform(anchor.PointToScreen(new Point(anchor.ActualWidth*.5,anchor.ActualHeight*.5)));
        var area=DockArea;
        Rect end;
        if(!closing)end=FlightDestination(target.Hwnd,tr,area);
        else if(Win.GetWindowRect(target.Hwnd,out var r))
            end=new Rect(tr.Transform(new Point(r.Left,r.Top)),tr.Transform(new Point(r.Right,r.Bottom)));
        else return null;
        end.Intersect(area);
        if(end.Width<96||end.Height<48)return null;
        return new DockFlight(app,at,end,closing,target.Hwnd);
    }
    async Task<bool> SwitchWindow(Target target,bool minimize,int ticket,CancellationToken cancel,AppEntry? app=null){
        flight?.Close();
        var h=target.Hwnd;
        var before=Win.GetForegroundWindow();
        bool restore=Win.IsIconic(h),collapse=!restore&&minimize&&before==h;
        if(!restore&&!collapse){
            if(before!=h)PulseApp((app??ForWindow(target)).Key,false);
            return await DockInventory.Activate(target,false,cancel);
        }
        OwnTransition(h);
        if(collapse)windowsInView.Remove(h);
        DockFlight? view=null;
        Task<bool> focus;
        bool changed=false;
        int original=0;
        try{
            try{
                view=PrepareFlight(target,collapse,app);
                if(view!=null){
                    new WindowInteropHelper(view).EnsureHandle();
                    int off=1;
                    // DWMWA_TRANSITIONS_FORCEDISABLED is write-only on Windows 11.
                    // Reset the per-window override in finally, never touch global animation settings.
                    var status=DwmGetWindowAttribute(h,DisableTransitions,out original,4);
                    if(status==unchecked((int)0x80070057)){status=0;original=0;}
                    if(managedWindows.TryGetValue(h,out var managed)&&managed.Pid==target.Pid){status=0;original=1;}
                    if(status!=0||!target.Alive||
                       (original==0&&DwmSetWindowAttribute(h,DisableTransitions,ref off,4)!=0)){
                        view.Close();view=null;
                    }else{
                        changed=original==0;
                        flight=view;
                        view.Closed+=(sender,_)=>{if(ReferenceEquals(sender,flight))flight=null;};
                        view.Show();
                    }
                }
            }catch(Exception e){view?.Close();view=null;Paths.Log("dock-flight",e);}
            // Hand the last frame to the real window. Never begin a second animation after Activate.
            if(restore&&view!=null)await view.Ready.WaitAsync(cancel);
            if(disposed||ticket!=activation||cancel.IsCancellationRequested||!target.Alive)return false;
            var current=Win.GetForegroundWindow();
            if(restore&&current!=0&&current!=before&&current!=h&&Win.Pid(current)!=Environment.ProcessId)return true;
            if(collapse&&current!=h)return false;
            if(restore&&!Win.IsIconic(h))return true;
            // Activate sends ShowWindowAsync immediately. Focus retries must not hold the final frame.
            focus=DockInventory.Activate(target,collapse,cancel);
            if(view!=null){
                for(int i=0;i<12&&target.Alive&&Win.IsIconic(h)!=collapse&&!cancel.IsCancellationRequested;i++)
                    await Task.Delay(10);
                if(collapse&&Win.IsIconic(h))view=null; // self-closes on its final frame
            }
        }finally{
            if(changed&&target.Alive)DwmSetWindowAttribute(h,DisableTransitions,ref original,4);
            if(view?.IsVisible==true)view.Close();
        }
        if(restore&&target.Alive&&!Win.IsIconic(h))RememberExit(target);
        return await focus;
    }
}
