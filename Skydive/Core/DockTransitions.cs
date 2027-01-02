using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Skydive;

internal sealed partial class SkyDock
{
    // Track geometry only. Closing a window must never require storing the desktop.
    readonly Dictionary<nint,(Target window,Rect bounds)> windowsInView=[];
    delegate void EventSink(nint hook,uint kind,nint hwnd,int objectId,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint module,
        EventSink handler,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    EventSink? exitSink;
    nint exitEvent,minimizeEvent;
    readonly Dictionary<nint,Target> managedWindows=[];
    readonly Dictionary<nint,long> inTransition=[];
    readonly Dictionary<string,long> announced=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<nint> minimized=[];
    long handoff;
    internal void OwnTransition(nint h){
        if(inTransition.Count>96)inTransition.Clear();
        inTransition[h]=Environment.TickCount64+950;
    }
    void OwnLaunch(AppEntry app){
        if(announced.Count>48)announced.Clear();
        announced[app.ProcessKey]=Environment.TickCount64+5500;
        handoff=Environment.TickCount64+750;
    }
    void EnableMotion(Target target){
        var h=target.Hwnd;
        if(managedWindows.TryGetValue(h,out var old)&&old.Pid==target.Pid)return;
        if(!target.Alive||target.Sensitive||target.Console||!DockInventory.Closable(target))return;
        int off=1;
        if(DwmSetWindowAttribute(h,DisableTransitions,ref off,4)==0)managedWindows[h]=target;
    }
    void ReleaseMotion(nint h){
        if(managedWindows.Remove(h,out var t)&&t.Alive){
            int on=0;DwmSetWindowAttribute(h,DisableTransitions,ref on,4);
        }
    }
    void WindowEvent(nint hook,uint kind,nint h,int id,int child,uint thread,uint time){
        if(disposed||id!=0||child!=0||h==0)return;
        try{
            if(kind is 0x8001 or 0x8003){
                if(!windowsInView.ContainsKey(h)&&!managedWindows.ContainsKey(h))return;
                Dispatcher.InvokeAsync(()=>{
                    if(!Win.IsWindowVisible(h)){
                        ReleaseMotion(h);minimized.Remove(h);inTransition.Remove(h);WindowGone(h);
                    }
                },DispatcherPriority.Input);
                return;
            }
            if(prefs.SessionPaused||Motion.CalmNow||!IsVisible||hiding||foregroundGame||
               Win.GetAncestor(h,2)!=h||Win.Pid(h)==Environment.ProcessId)return;
            long now=Environment.TickCount64;
            if(unchecked((uint)now-time)>130)return;
            if(kind==0x8002&&windowsInView.ContainsKey(h))return;
            if(Win.Inspect(h) is not {Sensitive:false,Console:false} t||!DockInventory.Closable(t))return;
            if(kind==0x8002){
                if(Win.IsIconic(h)||t.Bounds.Width<145||t.Bounds.Height<85)return;
                EnableMotion(t);RememberExit(t);nextScan=0;
                if(now<handoff||announced.GetValueOrDefault(Catalog.Key(t.Exe))>now||
                   launching.Count!=0||flight!=null||!managedWindows.ContainsKey(h))return;
                // For an independently launched window the OS may have finished showing it already.
                // Only animate the tail between its lower rim and the icon. Never replay the window.
                if(unchecked((uint)now-time)>55)return;
                var app=ForWindow(t);
                if(FlightOrigin(app.Key) is not {} start||PresentationSource.FromVisual(this) is not {} src)return;
                var tr=src.CompositionTarget.TransformFromDevice;
                var actual=new Rect(tr.Transform(t.Bounds.TopLeft),tr.Transform(t.Bounds.BottomRight));
                var area=DockArea;actual.Intersect(area);
                if(actual.IsEmpty)return;
                double bottom=Math.Min(start.Y-14,actual.Bottom);
                var edge=new Rect(actual.Left,Math.Min(bottom-18,actual.Top+actual.Height*.68),actual.Width,1);
                edge.Height=Math.Max(18,bottom-edge.Top);
                PulseApp(app.Key,false);
                Present(new DockFlight(app,start,edge,false,0));
                return;
            }
            if(kind==0x16){
                if(!minimized.Add(h))return;
                if(inTransition.GetValueOrDefault(h)>now||flight!=null)return;
                if(windowsInView.Remove(h,out var existing)&&PresentationSource.FromVisual(this) is {} source){
                    var mat=source.CompositionTarget.TransformFromDevice;
                    var rect=new Rect(mat.Transform(existing.bounds.TopLeft),mat.Transform(existing.bounds.BottomRight));
                    rect.Intersect(DockArea);
                    var item=ForWindow(t);
                    if(rect.Width>=100&&rect.Height>=70&&FlightOrigin(item.Key) is {} start)
                        Present(new DockFlight(item,start,rect,true,h));
                }
            }else if(kind==0x17){
                minimized.Remove(h);
                if(inTransition.GetValueOrDefault(h)>now||flight!=null)return;
                if(Win.IsIconic(h)&&PrepareFlight(t,false,null) is {} view){
                    Present(view);_=ReleaseRestore(view);
                }else{RememberExit(t);PulseApp(ForWindow(t).Key,false);}
            }
        }catch(Exception e){Paths.Log("dock-event",e);}
    }
    static async Task ReleaseRestore(DockFlight view){
        await view.Ready;
        if(view.IsVisible)view.Close();
    }
    long lastExit;
    Point? FlightOrigin(string key,FrameworkElement? mark=null){
        if(disposed||preview||Motion.CalmNow||!IsVisible||hiding)return null;
        mark??=anchors.GetValueOrDefault("app/"+key)??anchors.GetValueOrDefault("apps");
        if(mark is not {IsVisible:true,ActualWidth:>0}||PresentationSource.FromVisual(mark) is not {} src)return null;
        return src.CompositionTarget.TransformFromDevice.Transform(mark.PointToScreen(new Point(mark.ActualWidth/2,mark.ActualHeight/2)));
    }
    void Present(DockFlight view){
        flight?.Close();
        flight=view;
        view.Closed+=(sender,_)=>{if(ReferenceEquals(flight,sender))flight=null;};
        view.Show();
    }
    internal async Task LaunchMotion(AppEntry app,CancellationToken cancel,Point? origin=null){
        if(disposed||preview||Motion.CalmNow||!IsVisible||prefs.SessionPaused)return;
        DockFlight? view=null;
        try{
            cancel.ThrowIfCancellationRequested();
            OwnLaunch(app);PulseApp(app.Key,false);
            if((origin??FlightOrigin(app.Key)) is not {} start)return;
            var work=DockArea;
            double w=Math.Min(work.Width*.57,780),h=Math.Min(work.Height*.54,492);
            var end=new Rect(work.Left+(work.Width-w)*.5,work.Top+(work.Height-h)*.46,w,h);
            view=new DockFlight(app,start,end,false,0);
            Present(view);
            await view.Ready.WaitAsync(cancel);
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){Paths.Log("dock-lift",ex);}
        finally{if(view is {IsVisible:true})view.Close();}
    }
    void RememberExit(Target t){
        if(disposed||preview||Motion.CalmNow||!IsVisible||t.Sensitive||!t.Alive||Win.IsIconic(t.Hwnd)||
            !Win.GetWindowRect(t.Hwnd,out var r)||r.Right-r.Left<105||r.Bottom-r.Top<70)return;
        windowsInView[t.Hwnd]=(t,new Rect(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top));
    }
    internal void TrackExit(List<Target> windows){
        if(preview||disposed)return;
        if(Motion.CalmNow||prefs.SessionPaused){StopExitTracking();return;}
        if(exitEvent==0){
            exitSink??=WindowEvent;
            exitEvent=SetWinEventHook(0x8001,0x8003,0,exitSink,0,0,2);
            if(minimizeEvent==0)minimizeEvent=SetWinEventHook(0x16,0x17,0,exitSink,0,0,2);
        }
        foreach(var h in managedWindows.Keys.ToArray())
            if(!windows.Any(t=>t.Hwnd==h&&t.Pid==managedWindows[h].Pid)){
                ReleaseMotion(h);minimized.Remove(h);inTransition.Remove(h);
            }
        foreach(var h in windowsInView.Keys.ToArray()){
            if(!windows.Any(t=>t.Hwnd==h&&t.Pid==windowsInView[h].window.Pid)||Win.IsIconic(h))
                windowsInView.Remove(h);
        }
        foreach(var t in windows){EnableMotion(t);RememberExit(t);}
    }
    void WindowGone(nint hwnd){
        if(!windowsInView.TryGetValue(hwnd,out var saved))return;
        if(saved.window.Alive&&Win.IsWindowVisible(hwnd))return;
        windowsInView.Remove(hwnd);
        nextScan=0;
        if(disposed||preview||!IsVisible||hiding||prefs.SessionPaused||Motion.CalmNow||flight!=null||
            Environment.TickCount64-lastExit<200||PresentationSource.FromVisual(this) is not {} src)return;
        try{
            var app=ForWindow(saved.window);
            if(FlightOrigin(app.Key) is not {} point)return;
            var tr=src.CompositionTarget.TransformFromDevice;
            var rect=new Rect(tr.Transform(saved.bounds.TopLeft),tr.Transform(saved.bounds.BottomRight));
            rect.Intersect(DockArea);
            if(rect.Width<96||rect.Height<48)return;
            lastExit=Environment.TickCount64;
            Present(new DockFlight(app,point,rect,true,0));
            PulseApp(app.Key,true);
        }catch(Exception e){Paths.Log("dock-exit-motion",e);}
    }
    void StopExitTracking(){
        if(exitEvent!=0)UnhookWinEvent(exitEvent);
        if(minimizeEvent!=0)UnhookWinEvent(minimizeEvent);
        foreach(var h in managedWindows.Keys.ToArray())ReleaseMotion(h);
        exitEvent=minimizeEvent=0;exitSink=null;windowsInView.Clear();minimized.Clear();inTransition.Clear();announced.Clear();
    }
}
