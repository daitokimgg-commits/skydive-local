using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Skydive;

// Use Explorer's own reversible auto-hide. The edge, Win key, shortcuts and notification area stay native.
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
    static void Restore(){
        if(AutoHide)SetHidden(false);
    }
    Process? watcher;
    EventWaitHandle? release;
    bool changed,disposed;

    internal async Task<bool> Acquire()
    {
        if(disposed||Paths.Trial||Shell==0)return false;
        if(AutoHide)return true;
        string token=Guid.NewGuid().ToString("N");
        string key=@"Local\Skydive.Dock."+token;
        try{
            using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,key+".ready");
            release=new EventWaitHandle(false,EventResetMode.ManualReset,key+".release");
            var spec=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden,ArgumentList={"--dock-parent",Environment.ProcessId.ToString(),token}};
            watcher=Process.Start(spec);
            if(watcher==null||!await Task.Run(()=>ready.WaitOne(4500))||disposed||watcher.HasExited)return false;
            if(AutoHide){Dispose();return true;}
            changed=true;
            SetHidden(true);
            return AutoHide;
        }catch(Exception e){Paths.Log("dock-taskbar",e);return false;}
    }

    // Only the matching installed Sky can create the lifetime handle. A crash also releases the taskbar.
    internal static int Watch(string parentId,string token)
    {
        if(!int.TryParse(parentId,out int id)||!Guid.TryParseExact(token,"N",out _))return 2;
        string key=@"Local\Skydive.Dock."+token;
        try{
            using var parent=Process.GetProcessById(id);
            if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 3;
            using var ready=EventWaitHandle.OpenExisting(key+".ready");
            using var release=EventWaitHandle.OpenExisting(key+".release");
            using var died=new EventWaitHandle(false,EventResetMode.ManualReset);
            parent.EnableRaisingEvents=true;
            parent.Exited+=(_,_)=>{try{died.Set();}catch(ObjectDisposedException){}};
            ready.Set();
            if(parent.HasExited||WaitHandle.WaitAny([release,died])==1)Restore();
            return 0;
        }catch{return 4;}
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        try{if(changed)Restore();}
        finally{
            release?.Set();release?.Dispose();release=null;
            watcher?.Dispose();watcher=null;
        }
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
    internal static void Tool(Window window,bool noFocus=false)
    {
        var handle=new WindowInteropHelper(window).Handle;
        var style=(long)GetWindowLongPtrW(handle,-20);
        SetWindowLongPtrW(handle,-20,(nint)(style|0x80L|(noFocus?0x08000000L:0)));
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
