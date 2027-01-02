using System.Runtime.InteropServices;
namespace Skydive;

// One WM_CLOSE under the caller’s existing Windows token. No process termination.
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
}
