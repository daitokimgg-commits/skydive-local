using System.Runtime.InteropServices;
using System.Windows.Automation;
namespace Skydive;

// WinEvent runs on the dispatcher which installed the hooks. Only the current
// explicitly enabled window gets a UIA tree subscription. Callbacks carry no text.
internal sealed class DesktopEvents:IDisposable
{
    delegate void Callback(nint hook,uint kind,nint window,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]static extern nint SetWinEventHook(uint first,uint last,nint module,Callback callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(nint hook);
    readonly Callback callback;
    readonly nint foreground,destroy;
    readonly ScopedAutomation automation;
    nint watch,focus;
    int process;
    long firstAt,lastAt,checkAt;
    int changed;
    bool disposed;
    internal bool Native=>foreground!=0;
    internal bool Uia=>automation.Attached;
    internal string Status=>automation.Status;
    internal DesktopEvents()
    {
        callback=(_,kind,hwnd,obj,child,_,_)=>{
            if(kind==3||kind==0x8005&&watch!=0&&Win.GetForegroundWindow()==watch||
               kind==0x8001&&hwnd==watch&&obj==0&&child==0)Dirty();
        };
        foreground=SetWinEventHook(3,3,0,callback,0,0,2);
        destroy=SetWinEventHook(0x8001,0x8001,0,callback,0,0,2);
        automation=new ScopedAutomation(Dirty);
    }
    internal void Track(nint hwnd,bool active)
    {
        if(disposed)return;
        if(!active||hwnd==0||Win.GetForegroundWindow()!=hwnd||
           Win.Inspect(hwnd) is not {Sensitive:false,Console:false} current)
        {
            if(watch==0)return;
            watch=0;process=0;
            automation.Set(null);
            if(focus!=0){UnhookWinEvent(focus);focus=0;}
            return;
        }
        if(watch==hwnd&&process==current.Pid)return;
        watch=hwnd;process=current.Pid;
        if(focus!=0)UnhookWinEvent(focus);
        focus=SetWinEventHook(0x8005,0x8005,0,callback,(uint)process,0,2);
        automation.Set(current);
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
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        automation.Dispose();
        if(focus!=0)UnhookWinEvent(focus);
        if(foreground!=0)UnhookWinEvent(foreground);
        if(destroy!=0)UnhookWinEvent(destroy);
        GC.KeepAlive(callback);
    }
}

// One MTA owns both registration and unregistration. Superseding a request
// invalidates all its callbacks synchronously, even while COM is busy.
// Only the latest target is queued, never a backlog of previously visited windows.
internal sealed class ScopedAutomation:IDisposable
{
    internal delegate Action Subscribe(Target target,Action changed);
    sealed record Binding(Target Target,long Since);
    readonly object gate=new();
    readonly AutoResetEvent signal=new(false);
    readonly Action dirty;
    readonly Subscribe subscribe;
    readonly Thread listener;
    Binding? desired,actual;
    bool disposed,failed;
    internal bool Attached {get{lock(gate)return desired!=null&&ReferenceEquals(actual,desired);}}
    internal string Status
    {
        get
        {
            lock(gate)
            {
                if(desired==null)return "Фоновый доступ выключен";
                if(ReferenceEquals(actual,desired))return "Элементы окна подключены";
                if(failed||Environment.TickCount64-desired.Since>1500)return "UI Automation недоступна · редкая проверка";
                return "Подключаю окно…";
            }
        }
    }
    internal ScopedAutomation(Action dirty,Subscribe? subscribe=null)
    {
        this.dirty=dirty;this.subscribe=subscribe??Bind;
        listener=new Thread(Listen){Name="Sky scoped UIA events",IsBackground=true};
        listener.SetApartmentState(ApartmentState.MTA);
        listener.Start();
    }
    internal static Action Bind(Target target,Action changed)
    {
        if(!target.Alive||target.Console||target.Sensitive||
            (target.Pid!=Environment.ProcessId&&(Win.GetForegroundWindow()!=target.Hwnd||
             Win.Inspect(target.Hwnd) is not {Sensitive:false,Console:false})))
            throw new InvalidOperationException("Окно изменилось.");
        var root=AutomationElement.FromHandle(target.Hwnd);
        StructureChangedEventHandler structure=(_,_)=>changed();
        AutomationPropertyChangedEventHandler focus=(_,_)=>changed();
        Automation.AddStructureChangedEventHandler(root,TreeScope.Subtree,structure);
        try{
            Automation.AddAutomationPropertyChangedEventHandler(root,TreeScope.Subtree,focus,
                AutomationElement.HasKeyboardFocusProperty,AutomationElement.IsEnabledProperty);
        }
        catch{Automation.RemoveStructureChangedEventHandler(root,structure);throw;}
        return ()=>{
            try{Automation.RemoveAutomationPropertyChangedEventHandler(root,focus);}
            finally{Automation.RemoveStructureChangedEventHandler(root,structure);}
        };
    }
    internal void Set(Target? target)
    {
        lock(gate)
        {
            if(disposed)return;
            desired=target==null?null:new(target,Environment.TickCount64);
            actual=null;failed=false;
            signal.Set();
        }
    }
    void Listen()
    {
        Action? remove=null;
        while(true)
        {
            signal.WaitOne();
            try{remove?.Invoke();}catch(Exception e){Paths.Log("uia-remove",e);}
            remove=null;
            Binding? request;
            lock(gate)
            {
                if(disposed)break;
                request=desired;
                if(request==null)continue;
                // Discard a signal already accounted for when removal was slow.
                signal.Reset();
            }
            try
            {
                var current=request;
                remove=subscribe(current.Target,()=>{
                    lock(gate)if(!disposed&&ReferenceEquals(desired,current)&&ReferenceEquals(actual,current))dirty();
                });
                lock(gate)if(ReferenceEquals(desired,current)&&!disposed)actual=current;
            }
            catch(Exception e)
            {
                lock(gate)if(ReferenceEquals(desired,request))failed=true;
                Paths.Log("uia-scope",e);
            }
        }
        signal.Dispose();
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;
            disposed=true;actual=desired=null;
            signal.Set();
        }
    }
}
