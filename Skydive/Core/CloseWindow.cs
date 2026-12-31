using System.Runtime.InteropServices;
using System.Security.Principal;
namespace Skydive;

// A single ordinary WM_CLOSE, optionally in a short-lived UAC-approved process.
// The elevated entry point never starts Sky, executes a command, or kills a process.
internal static class CloseWindow
{
    [DllImport("user32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool PostMessageW(nint window,uint message,nint w,nint l);
    static bool Eligible(Target t)=>DockInventory.Closable(t)&&t.Exe.ToLowerInvariant() is not
        ("skydive" or "system" or "wininit" or "dwm" or "csrss" or "services" or "sihost" or "svchost" or "fontdrvhost" or "smss");
    internal static bool Try(Target target,out bool blocked)
    {
        blocked=false;
        if(!Eligible(target))return false;
        if(PostMessageW(target.Hwnd,0x10,0,0))return true;
        blocked=Marshal.GetLastWin32Error()==5;
        return false;
    }
    static bool Same(Target t,long started){
        try{
            using var self=Process.GetCurrentProcess();
            using var p=Process.GetProcessById(t.Pid);
            return p.SessionId==self.SessionId&&p.SessionId!=0&&!p.HasExited&&p.StartTime.ToUniversalTime().Ticks==started&&
                Eligible(t)&&Win.Inspect(t.Hwnd) is {Sensitive:false} current&&current.Pid==t.Pid;
        }catch{return false;}
    }
    internal static int Approved(string[] args)
    {
        if(args.Length!=4||args[0]!="--close-one-window"||!long.TryParse(args[1],out var hwnd)||hwnd<=0||
            !int.TryParse(args[2],out int pid)||pid<=4||!long.TryParse(args[3],out var started)||started<=0)return 2;
        try{
            using var token=WindowsIdentity.GetCurrent();
            if(!new WindowsPrincipal(token).IsInRole(WindowsBuiltInRole.Administrator))return 3;
            var target=Win.Inspect((nint)hwnd);
            if(target==null||target.Pid!=pid||!Same(target,started))return 4;
            return Try(target,out _)?0:5;
        }catch{return 6;}
    }
    internal static async Task<string> Ask(Target target)
    {
        try{
            using var process=Process.GetProcessById(target.Pid);
            long stamp=process.StartTime.ToUniversalTime().Ticks;
            if(!Same(target,stamp))return "Окно уже изменилось";
            var start=new ProcessStartInfo(Environment.ProcessPath!){
                Verb="runas",UseShellExecute=true,WorkingDirectory=AppContext.BaseDirectory,
                ArgumentList={"--close-one-window",target.Hwnd.ToInt64().ToString(),target.Pid.ToString(),stamp.ToString()}};
            using var helper=await Task.Run(()=>Process.Start(start));
            if(helper==null)return "Запрос не выполнен";
            await helper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            return helper.ExitCode==0?"Запрос закрытия передан":"Windows не разрешила закрытие";
        }catch(System.ComponentModel.Win32Exception e)when(e.NativeErrorCode==1223){return "Закрытие отменено";}
        catch{return "Не удалось запросить закрытие окна";}
    }
}
