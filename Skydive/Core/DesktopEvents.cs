using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Skydive;

// WinEvent runs on the dispatcher which installed the hooks. UIA registration
// and removal live on one separate MTA thread. Neither callback inspects text.
internal sealed class DesktopEvents:IDisposable
{
    delegate void Callback(nint hook,uint kind,nint window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]static extern nint SetWinEventHook(uint first,uint last,nint module,Callback callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(nint hook);
    readonly Callback callback;
    readonly nint foreground,destroy;
    readonly AutoResetEvent signal=new(false);
    readonly Thread listener;
    volatile bool disposed,enabled;
    nint watch;
    long firstAt,lastAt,checkAt;
    int changed;
    internal bool Native=>foreground!=0;
    internal volatile bool Uia;
    internal DesktopEvents()
    {
        callback=(_,kind,hwnd,obj,child,_,_)=>{
            if(kind==3||hwnd==Volatile.Read(ref watch)&&obj==0&&child==0)Dirty();
        };
        foreground=SetWinEventHook(3,3,0,callback,0,0,2);
        destroy=SetWinEventHook(0x8001,0x8001,0,callback,0,0,2);
        listener=new Thread(Listen){Name="Sky focus events",IsBackground=true};
        listener.SetApartmentState(ApartmentState.MTA);
        listener.Start();
    }
    internal void Track(nint hwnd,bool active)
    {
        if(disposed||enabled==active&&Volatile.Read(ref watch)==hwnd)return;
        enabled=active;
        Volatile.Write(ref watch,hwnd);
        signal.Set();
    }
    internal void Dirty()
    {
        if(disposed)return;
        long now=Environment.TickCount64;
        Interlocked.Exchange(ref lastAt,now);
        if(Interlocked.Exchange(ref changed,1)==0)Interlocked.Exchange(ref firstAt,now);
    }
    internal bool Due(long now,out bool invalidate)
    {
        invalidate=Volatile.Read(ref changed)!=0&&(now-Interlocked.Read(ref lastAt)>=85||now-Interlocked.Read(ref firstAt)>=350);
        if(!invalidate&&now<checkAt)return false;
        if(invalidate)Interlocked.Exchange(ref changed,0);
        checkAt=now+(Native?3500:1200);
        return true;
    }
    void Listen()
    {
        AutomationFocusChangedEventHandler onFocus=(_,_)=>Dirty();
        StructureChangedEventHandler onStructure=(_,_)=>Dirty();
        AutomationElement? root=null;
        while(true)
        {
            signal.WaitOne();
            if(root!=null)
            {
                try{Automation.RemoveStructureChangedEventHandler(root,onStructure);}catch(Exception e){Paths.Log("uia-remove",e);}
                root=null;
            }
            if(Uia&&(!enabled||disposed))
            {
                try{Automation.RemoveAutomationFocusChangedEventHandler(onFocus);}catch(Exception e){Paths.Log("uia-focus-remove",e);}
                Uia=false;
            }
            if(disposed)break;
            if(!enabled)continue;
            try
            {
                if(!Uia){Automation.AddAutomationFocusChangedEventHandler(onFocus);Uia=true;}
                nint hwnd=Volatile.Read(ref watch);
                if(hwnd!=0&&Win.GetForegroundWindow()==hwnd&&Win.Inspect(hwnd) is {Sensitive:false,Console:false})
                {
                    root=AutomationElement.FromHandle(hwnd);
                    if(enabled&&!disposed)Automation.AddStructureChangedEventHandler(root,TreeScope.Subtree,onStructure);
                }
            }
            catch(Exception e){Paths.Log("uia-events",e);}
        }
        signal.Dispose();
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        if(foreground!=0)UnhookWinEvent(foreground);
        if(destroy!=0)UnhookWinEvent(destroy);
        signal.Set();
        GC.KeepAlive(callback);
    }
}
