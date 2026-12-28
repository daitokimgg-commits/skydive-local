using System.Runtime.InteropServices;
using System.Windows;

namespace Skydive;

internal sealed record Target(nint Hwnd, int Pid, string Exe, string Title)
{
    internal bool Alive => Win.IsWindow(Hwnd) && Win.Pid(Hwnd)==Pid;
    internal bool Sensitive => Regex.IsMatch(Exe,@"^(?:consent|credentialui|logonui|winlogon|lockapp|credentialuibroker|keepass.*|bitwarden|1password|lsass)$", RegexOptions.IgnoreCase)
        || Regex.IsMatch(Title,@"(?:безопасность windows|windows security|password manager|менеджер паролей)",RegexOptions.IgnoreCase);
    internal bool Console => Regex.IsMatch(Exe,@"^(?:cmd|powershell(?:_ise)?|pwsh|windowsterminal|conhost|openconsole|regedit|mmc|wt|bash|wsl|python|putty|mintty|wezterm-gui)$",RegexOptions.IgnoreCase);
    internal Rect Bounds => Win.Bounds(Hwnd);
}

internal static class Win
{
    internal delegate bool EnumProc(nint handle,nint data);
    [StructLayout(LayoutKind.Sequential)] internal struct R { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct XY
    {
        public int X,Y;
        public XY(Point p){ X=(int)Math.Round(p.X);Y=(int)Math.Round(p.Y); }
        public Point Point=>new(X,Y);
    }
    [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(nint h,uint affinity);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc fn,nint data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint FindWindowExW(nint parent,nint prev,string className,string? title);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(nint h,int cmd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(nint h);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint h,out R rect);
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint h,uint kind);
    [DllImport("user32.dll")] internal static extern nint WindowFromPoint(XY xy);
    [DllImport("user32.dll")] internal static extern bool ScreenToClient(nint h,ref XY xy);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out XY p);
    [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowTextW(nint h,StringBuilder text,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetClassNameW(nint h,StringBuilder text,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool PostMessageW(nint h,uint msg,nint wp,nint lp);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint SendMessageTimeoutW(nint h,uint msg,nint wp,nint lp,uint flags,uint timeout,out nint value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint SendMessageTimeoutW(nint h,uint msg,nint wp,string lp,uint flags,uint timeout,out nint value);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("user32.dll")] internal static extern bool PrintWindow(nint h,nint dc,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out int value,int size);
    [DllImport("user32.dll")] internal static extern nint GetDesktopWindow();
    [DllImport("user32.dll")] internal static extern bool GetLastInputInfo(ref InputInfo info);
    [StructLayout(LayoutKind.Sequential)] internal struct InputInfo { public uint Size,Time; }
    [StructLayout(LayoutKind.Explicit,Size=40)] internal struct Input
    {
        [FieldOffset(0)]public uint Type;
        [FieldOffset(8)]public ushort Virtual;
        [FieldOffset(10)]public ushort Scan;
        [FieldOffset(12)]public uint KeyFlags;
        [FieldOffset(8)]public int MouseX;
        [FieldOffset(12)]public int MouseY;
        [FieldOffset(16)]public uint MouseData;
        [FieldOffset(20)]public uint MouseFlags;
    }
    [DllImport("user32.dll",SetLastError=true)] internal static extern uint SendInput(uint count, Input[] input,int size);
    internal static void Send(params Input[] inputs)
    {
        if(SendInput((uint)inputs.Length,inputs,40)!=inputs.Length)
            throw new InvalidOperationException("Windows отклонила ввод. Проверь права целевого окна.");
    }
    internal static uint LastInput { get { var x=new InputInfo{Size=8};GetLastInputInfo(ref x);return x.Time;} }
    internal static Point Mouse { get {GetCursorPos(out var p);return p.Point;} }
    internal static bool Down(int key) => (GetAsyncKeyState(key)&0x8000)!=0;
    internal static int Pid(nint h) { GetWindowThreadProcessId(h,out int pid);return pid; }
    internal static string Title(nint h){ var b=new StringBuilder(512);GetWindowTextW(h,b,b.Capacity);return b.ToString().Trim(); }
    internal static string Class(nint h){var b=new StringBuilder(160);GetClassNameW(h,b,b.Capacity);return b.ToString();}
    internal static Rect Bounds(nint h)
    {
        if(!GetWindowRect(h,out var r) || r.Right<=r.Left || r.Bottom<=r.Top)return Rect.Empty;
        return new Rect(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top);
    }
    internal static Point Center(Rect r)=>new(r.Left+r.Width/2,r.Top+r.Height/2);
    internal static Target? Inspect(nint h)
    {
        if(h==0||!IsWindowVisible(h))return null;
        int pid=Pid(h);
        if(pid==Environment.ProcessId||pid<=0)return null;
        string title=Title(h);
        if(title.Length==0 || Class(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" || DwmGetWindowAttribute(h,14,out var cloaked,4)==0 && cloaked!=0)return null;
        try
        {
            using var p=Process.GetProcessById(pid);
            var exe=p.ProcessName;
            if(exe=="ApplicationFrameHost")
            {
                var app=FindWindowExW(h,0,"Windows.UI.Core.CoreWindow",null);
                if(app!=0){using var inside=Process.GetProcessById(Pid(app));exe=inside.ProcessName;}
                else if(title is "Калькулятор" or "Calculator")exe="CalculatorApp";
            }
            if(exe is "TextInputHost" or "SearchHost" or "StartMenuExperienceHost" or "ShellExperienceHost" or "LockApp")return null;
            return new Target(h,pid,exe,title);
        }
        catch{return null;}
    }
    internal static List<Target> Windows()
    {
        var list=new List<Target>();
        EnumWindows((h,_)=>{if(Inspect(h) is Target w && !w.Sensitive)list.Add(w);return true;},0);
        return list;
    }
    internal static bool Exposed(Target t,Point p)=>GetAncestor(WindowFromPoint(new XY(p)),2)==t.Hwnd;
    internal static void Activate(Target w)
    {
        if(!w.Alive)return;
        if(IsIconic(w.Hwnd))ShowWindowAsync(w.Hwnd,9);
        SetForegroundWindow(w.Hwnd);
    }
    internal static async Task<T> Sta<T>(Func<T> body)
    {
        var tcs=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{try{tcs.TrySetResult(body());}catch(Exception e){tcs.TrySetException(e);}}){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        return await tcs.Task;
    }
}
