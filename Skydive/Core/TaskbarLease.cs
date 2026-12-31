using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Skydive;

// Shell windows are only hidden while the independent lifetime guard owns the lease.
internal sealed class TaskbarLease : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]struct Data
    {
        public uint Size;
        public nint Window;
        public uint Message,Edge;
        public Win.R Rect;
        public nint Param;
    }
    [DllImport("shell32.dll")]static extern nuint SHAppBarMessage(uint message,ref Data data);
    static nint Shell=>Win.FindWindowExW(0,0,"Shell_TrayWnd",null);
    static Data Info(nint handle)=>new(){Size=(uint)Marshal.SizeOf<Data>(),Window=handle};
    internal static bool AutoHide{
        get{var data=Info(Shell);return (SHAppBarMessage(4,ref data)&1)!=0;}
    }
    static void SetHidden(bool hidden){
        var data=Info(Shell);
        if(data.Window==0)return;
        data.Param=hidden?3:2;
        SHAppBarMessage(10,ref data);
    }
    [DllImport("user32.dll")]static extern nint GetShellWindow();
    delegate void ShellEvent(nint hook,uint kind,nint window,int objectId,int child,uint thread,uint timestamp);
    [DllImport("user32.dll")]static extern nint SetWinEventHook(uint first,uint last,nint module,ShellEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(nint hook);
    static IEnumerable<nint> Bars()
    {
        int explorer=Win.Pid(GetShellWindow());
        if(explorer<=0)yield break;
        foreach(var name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            nint hwnd=0;
            for(int i=0;i<32&&(hwnd=Win.FindWindowExW(0,hwnd,name,null))!=0;i++)
                if(Win.Pid(hwnd)==explorer)yield return hwnd;
        }
    }
    static void Restore(bool previous)
    {
        foreach(var h in Bars())if(!Win.IsWindowVisible(h))Win.ShowWindowAsync(h,4);
        if(Shell!=0&&AutoHide!=previous)SetHidden(previous);
    }
    Process? watcher;
    EventWaitHandle? release,beat,tap;
    RegisteredWaitHandle? registration;
    bool previous,acquired,disposed;
    long sent;
    internal bool Live=>acquired&&!disposed&&watcher is {HasExited:false};

    internal async Task<bool> Acquire(Action pressed)
    {
        if(disposed||Paths.Trial)return false;
        // Explorer and the Run entry race at logon. Wait without blocking input.
        for(int i=0;i<48&&!disposed&&!Bars().Any();i++)await Task.Delay(250);
        if(disposed||!Bars().Any())return false;
        previous=AutoHide;
        string token=Guid.NewGuid().ToString("N");
        string key=@"Local\Skydive.Dock."+token;
        try{
            using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,key+".ready");
            release=new EventWaitHandle(false,EventResetMode.ManualReset,key+".release");
            beat=new EventWaitHandle(false,EventResetMode.AutoReset,key+".beat");
            tap=new EventWaitHandle(false,EventResetMode.AutoReset,key+".tap");
            var spec=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden,ArgumentList={"--dock-parent",Environment.ProcessId.ToString(),token}};
            watcher=Process.Start(spec);
            if(watcher==null||!await Task.Run(()=>ready.WaitOne(5000))||disposed||watcher.HasExited)return false;
            acquired=true;
            registration=ThreadPool.RegisterWaitForSingleObject(tap,(_,_)=>{if(!disposed)pressed();},null,-1,false);
            Pulse();
            return true;
        }catch(Exception e){Paths.Log("dock-taskbar",e);return false;}
    }
    internal void Pulse()
    {
        if(!disposed&&Environment.TickCount64-sent>700){sent=Environment.TickCount64;beat?.Set();}
    }

    // Child is started only by the installed app. It restores Explorer on exit,
    // a crash, or loss of the UI heartbeat. Never terminate/restart Explorer.
    internal static int Watch(string parentId,string token)
    {
        if(Paths.Trial||!int.TryParse(parentId,out int id)||!Guid.TryParseExact(token,"N",out _))return 2;
        string key=@"Local\Skydive.Dock."+token;
        try{
            using var parent=Process.GetProcessById(id);
            if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 3;
            using var ready=EventWaitHandle.OpenExisting(key+".ready");
            using var release=EventWaitHandle.OpenExisting(key+".release");
            using var beat=EventWaitHandle.OpenExisting(key+".beat");
            using var tap=EventWaitHandle.OpenExisting(key+".tap");
            using var owner=new Mutex(true,@"Local\Skydive.ShellLease",out bool primary);
            if(!primary||parent.HasExited||release.WaitOne(0))return 4;
            using var keys=new DockWinKey((uint)id,()=>tap.Set());
            if(!keys.Installed)return 5;
            bool previous=AutoHide,started=false;
            long last=Environment.TickCount64,nextInventory=0;
            nint[] bars=Bars().ToArray();
            if(bars.Length==0)return 6;
            // Explorer may reveal a hidden taskbar on a notification or an edge
            // gesture. Listen for SHOW only in Explorer and only act on its bars.
            uint shellPid=0;
            nint hook=0;
            ShellEvent onShow=(_,_,window,obj,child,_,_)=>{
                if(obj==0&&child==0&&Array.IndexOf(bars,window)>=0&&Win.Pid(window)==shellPid&&
                    (Win.Class(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")&&Win.IsWindowVisible(window))
                    Win.ShowWindowAsync(window,0);
            };
            void FollowExplorer(){
                uint current=(uint)Win.Pid(GetShellWindow());
                if(current==shellPid)return;
                if(hook!=0)UnhookWinEvent(hook);
                shellPid=current;
                hook=current==0?0:SetWinEventHook(0x8002,0x8002,0,onShow,current,0,0);
            }
            using var pump=new System.Windows.Forms.ApplicationContext();
            using var timer=new System.Windows.Forms.Timer{Interval=80};
            void Tick()
            {
                try{
                    long now=Environment.TickCount64;
                    if(beat.WaitOne(0))last=now;
                    if(release.WaitOne(0)||parent.HasExited||now-last>(started?10000:3900)){
                        pump.ExitThread();return;
                    }
                    if(now>=nextInventory||bars.Length>0&&!Win.IsWindow(bars[0])){
                        FollowExplorer();
                        bars=Bars().ToArray();nextInventory=now+(bars.Length==0?450:2000);
                    }
                    bool hidden=bars.Length>0;
                    foreach(var h in bars){
                        if(!Win.IsWindowVisible(h))continue;
                        if(Win.Pid(h)!=shellPid||Win.Class(h) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd"))continue;
                        hidden=false;Win.ShowWindowAsync(h,0);
                    }
                    if(!started&&hidden){started=true;ready.Set();timer.Interval=110;}
                }catch{pump.ExitThread();}
            }
            try{
                if(!previous)SetHidden(true);
                timer.Tick+=(_,_)=>Tick();timer.Start();
                System.Windows.Forms.Application.Run(pump);
                timer.Stop();
            }finally{
                if(hook!=0)UnhookWinEvent(hook);
                GC.KeepAlive(onShow);
                keys.Dispose();Restore(previous);
            }
            return started?0:7;
        }catch(Exception e){Paths.Log("dock-guard",e);return 8;}
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        registration?.Unregister(null);
        bool failed=acquired&&watcher is {HasExited:true};
        release?.Set();
        if(watcher!=null&&!watcher.HasExited)watcher.WaitForExit(650);
        if(failed)Restore(previous);
        tap?.Dispose();beat?.Dispose();release?.Dispose();watcher?.Dispose();watcher=null;
    }

    [DllImport("user32.dll")]static extern nint GetWindowLongPtrW(nint h,int index);
    [DllImport("user32.dll")]static extern nint SetWindowLongPtrW(nint h,int index,nint value);
    [DllImport("user32.dll")]static extern bool IsZoomed(nint h);
    internal static bool CoversMonitor(System.Drawing.Rectangle screen,Win.R bounds,bool maximized,long style)
    {
        // Maximized frameless apps may omit WS_CAPTION and extend a resize border
        // beyond all four edges. A borderless fullscreen surface fits the monitor.
        if(maximized&&((style&0x00C40000L)!=0||bounds.Left<screen.Left-1||bounds.Top<screen.Top-1||
            bounds.Right>screen.Right+1||bounds.Bottom>screen.Bottom+1))return false;
        return bounds.Left<=screen.Left+1&&bounds.Right>=screen.Right-1&&
            bounds.Top<=screen.Top+1&&bounds.Bottom>=screen.Bottom-1;
    }
    internal static void Tool(Window window,bool noFocus=false,bool clickThrough=false)
    {
        var handle=new WindowInteropHelper(window).Handle;
        var style=(long)GetWindowLongPtrW(handle,-20);
        SetWindowLongPtrW(handle,-20,(nint)(style|0x80L|(clickThrough?0x20L:0L)|(noFocus?0x08000000L:0)));
    }
    internal static bool Fullscreen()
    {
        var h=Win.GetForegroundWindow();
        if(h==0||Win.Pid(h)==Environment.ProcessId||Win.IsIconic(h)||
           Win.Class(h) is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return false;
        var monitor=System.Windows.Forms.Screen.FromHandle(h);
        if(!monitor.Primary)return false;
        return Win.GetWindowRect(h,out var r)&&CoversMonitor(monitor.Bounds,r,IsZoomed(h),(long)GetWindowLongPtrW(h,-16));
    }
}
