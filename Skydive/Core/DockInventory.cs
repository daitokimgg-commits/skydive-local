using System.Runtime.InteropServices;
namespace Skydive;

// Window identity is a pair (HWND, PID). A background program has no
// equivalent window, so keep its start time and executable as well.
internal sealed record ParkedApp(AppEntry App,int Pid,long Started,string Image,nint Window);
internal static class DockInventory
{
    [DllImport("user32.dll")]static extern nint GetWindowLongPtrW(nint h,int offset);
    [DllImport("user32.dll")]static extern nint GetWindow(nint h,uint cmd);
    [DllImport("user32.dll")]static extern nint GetLastActivePopup(nint h);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(nint h,uint attribute,out int value,int size);
    static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;

    internal static bool Matches(AppEntry app,Target target)
    {
        if(app.Source==SourceKind.Running)return Names.Equals(app.Exe,target.Exe);
        if(app.Exe.Length>0&&app.ProcessKey is "explorer" or "cmd" or "rundll32" or "powershell" or "msedgeproxy" or "applicationframehost")
            return app.ProcessKey=="explorer"&&(app.Key is "explorer" or "fileexplorer" or "проводник")&&Names.Equals(target.Exe,"explorer");
        return Catalog.Matches(app,target);
    }
    static bool AppWindow(nint h)
    {
        long ex=(long)GetWindowLongPtrW(h,-20);
        if((ex&0x40000)!=0)return true; // WS_EX_APPWINDOW
        if((ex&0x08000080)!=0)return false; // no-activate and tool windows
        var owner=GetWindow(h,4);
        return owner==0||!Win.IsWindowVisible(owner);
    }
    internal static bool Listable(bool iconic,double width,double height)=>iconic||width>=36&&height>=24;
    internal static List<Target> Windows()
    {
        var list=new List<Target>();
        Win.EnumWindows((h,_)=>{
            if(Win.Pid(h)==Environment.ProcessId||!Win.IsWindowVisible(h)||!AppWindow(h))return true;
            if(Win.Inspect(h) is not {Sensitive:false} target)return true;
            var bounds=target.Bounds;
            if(Listable(Win.IsIconic(h),bounds.Width,bounds.Height))list.Add(target);
            return list.Count<180;
        },0);
        return list;
    }
    internal static string LayoutKey(IEnumerable<Target> windows)=>
        string.Join(",",windows.Select(t=>(t.Hwnd,t.Pid)).OrderBy(t=>t.Hwnd).Select(t=>$"{t.Hwnd}/{t.Pid}"));

    internal static bool Closable(Target t)=>t.Alive&&!t.Sensitive&&t.Pid!=Environment.ProcessId&&
        Win.IsWindowVisible(t.Hwnd)&&AppWindow(t.Hwnd)&&Win.Class(t.Hwnd) is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "WorkerW" or "Progman");
    internal static bool RequestClose(Target t)=>Closable(t)&&Win.PostMessageW(t.Hwnd,0x10,0,0);
    internal static async Task<bool> Activate(Target target,bool minimize,CancellationToken cancel)
    {
        if(!Closable(target)||cancel.IsCancellationRequested)return false;
        var before=Win.GetForegroundWindow();
        if(minimize&&target.Hwnd==before&&!Win.IsIconic(target.Hwnd))
            return Win.ShowWindowAsync(target.Hwnd,6);
        if(Win.IsIconic(target.Hwnd))Win.ShowWindowAsync(target.Hwnd,9);
        // Some windows restore asynchronously or are waiting on a modal child.
        for(int i=0;i<6&&target.Alive;i++){
            if(cancel.IsCancellationRequested)return false;
            var dest=Win.IsWindowEnabled(target.Hwnd)?target.Hwnd:GetLastActivePopup(target.Hwnd);
            if(dest==0||Win.Pid(dest)!=target.Pid)dest=target.Hwnd;
            var current=Win.GetForegroundWindow();
            if(current==dest&&!Win.IsIconic(target.Hwnd))return true;
            if(i!=0&&current!=0&&before!=current&&current!=target.Hwnd&&Win.Pid(current)!=Environment.ProcessId)
                return false;
            if(i is 0 or 2)Win.SetForegroundWindow(dest);
            await Task.Delay(45);
        }
        return target.Alive&&Win.GetForegroundWindow()==target.Hwnd&&!Win.IsIconic(target.Hwnd);
    }

    static readonly HashSet<string> Exclude=new(StringComparer.OrdinalIgnoreCase){
        "skydive","explorer","applicationframehost","shellexperiencehost","startmenuexperiencehost","dllhost",
        "update","msedgewebview2","wscript","powershell","pwsh","conhost","cmd","runtimebroker","rundll32",
        "regedit","taskmgr","msiexec","svchost","searchhost","securityhealthsystray","systemsettings",
        "dotnet","python","pythonw","node","java","javaw","steamwebhelper","uninstall","system"
    };
    static bool SafeImage(string image)
    {
        if(!Path.IsPathFullyQualified(image)||image.StartsWith(@"\\")||!image.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return false;
        return !image.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\",StringComparison.OrdinalIgnoreCase)
            &&!Exclude.Contains(Path.GetFileNameWithoutExtension(image));
    }
    static Dictionary<int,nint> HiddenWindows()
    {
        var hidden=new Dictionary<int,nint>();
        Win.EnumWindows((h,_)=>{
            int pid=Win.Pid(h);
            if(pid<=0||pid==Environment.ProcessId||Win.IsWindowVisible(h)||!AppWindow(h)||hidden.ContainsKey(pid))return true;
            if(((long)GetWindowLongPtrW(h,-16)&0xC00000)==0)return true;
            if(DwmGetWindowAttribute(h,14,out var cloaked,4)==0&&cloaked!=0)return true;
            if(!Win.GetWindowRect(h,out var b)||b.Right-b.Left<180||b.Bottom-b.Top<100)return true;
            if(Win.Title(h).Length!=0)hidden[pid]=h;
            return true;
        },0);
        return hidden;
    }
    // The full process list is refreshed on demand, on window-set changes or at most twice a minute when idle.
    internal static List<ParkedApp> BackgroundApps(AppEntry[] catalog,List<Target> windows,CancellationToken cancel)
    {
        var byName=new Dictionary<string,AppEntry>(Names);
        foreach(var app in catalog){
            if(!app.CanRun||app.Source==SourceKind.Running||app.Launch.Length==0)continue;
            if(app.ProcessKey.Length>1)byName.TryAdd(app.ProcessKey,app);
            byName.TryAdd(app.Key,app);
        }
        var visible=windows.Select(t=>t.Exe).ToHashSet(Names);
        var hidden=HiddenWindows();
        var result=new Dictionary<string,ParkedApp>(Names);
        using var self=Process.GetCurrentProcess();
        int session=self.SessionId;
        var processes=Process.GetProcesses();
        try{
            foreach(var p in processes){
                cancel.ThrowIfCancellationRequested();
                try{
                    int pid=p.Id;
                    if(pid<=4||pid==Environment.ProcessId)continue;
                    var name=p.ProcessName;
                    if(visible.Contains(name)||Exclude.Contains(name)||!byName.TryGetValue(Catalog.Key(name),out var app))continue;
                    if(p.SessionId!=session||new Target(0,pid,name,"").Sensitive)continue;
                    string path=p.MainModule?.FileName??"";
                    if(!SafeImage(path))continue;
                    if(Path.IsPathFullyQualified(app.Exe)&&Names.Equals(Path.GetFileNameWithoutExtension(app.Exe),name)
                        &&!Names.Equals(path,app.Exe))continue;
                    var row=new ParkedApp(app,pid,p.StartTime.ToUniversalTime().Ticks,path,hidden.GetValueOrDefault(pid));
                    if(!result.TryGetValue(path,out var prior)||prior.Window==0&&row.Window!=0||
                        (prior.Window==0)==(row.Window==0)&&row.Started<prior.Started)result[path]=row;
                }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or ArgumentException){}
            }
        }finally{foreach(var p in processes)p.Dispose();}
        var open=visible.Select(n=>DockSearch.Canon(Catalog.Key(n))).ToHashSet(Names);
        return result.Values.Where(x=>!open.Contains(DockSearch.Id(x.App)))
            .OrderByDescending(x=>x.Window!=0).ThenBy(x=>x.Started).DistinctBy(x=>DockSearch.Id(x.App))
            .OrderBy(x=>x.App.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    internal static bool SameProcess(ParkedApp row,Process p)=>p.Id==row.Pid&&p.Id!=Environment.ProcessId&&
        !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==row.Started&&SafeImage(row.Image)&&Names.Equals(row.Image,p.MainModule?.FileName);
    internal static bool CloseParked(ParkedApp row,bool confirmed)
    {
        try{
            using var p=Process.GetProcessById(row.Pid);
            if(!SameProcess(row,p))return false;
            if(!confirmed)
                return row.Window!=0&&Win.Pid(row.Window)==row.Pid&&!Win.IsWindowVisible(row.Window)&&
                    AppWindow(row.Window)&&Win.PostMessageW(row.Window,0x10,0,0);
            // Never terminate a tree, a changed identity or a newly visible app.
            bool visible=false;
            Win.EnumWindows((h,_)=>{
                visible=Win.Pid(h)==row.Pid&&Win.IsWindowVisible(h)&&AppWindow(h);
                return !visible;
            },0);
            if(visible||!SameProcess(row,p))return false;
            p.Kill(false);
            return p.WaitForExit(1600);
        }catch{return false;}
    }
}
