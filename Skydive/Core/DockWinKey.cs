using System.Runtime.InteropServices;
namespace Skydive;

// A two-bit state machine. Only the two Win keys have an identity here.
// Other physical key presses just cancel a pending tap. No text is read.
internal sealed class WinTap
{
    int held;
    bool chord;
    internal bool Change(int key,bool down,bool modifier=false)
    {
        int flag=key==0x5B?1:key==0x5C?2:0;
        if(flag==0){if(down&&held!=0)chord=true;return false;}
        if(down){
            if((held&flag)!=0)return false; // key repeat
            chord=held!=0||modifier;held|=flag;return false;
        }
        if((held&flag)==0)return false;
        held&=~flag;
        return held==0&&!chord&&!modifier;
    }
    internal void Reset(){held=0;chord=false;}
}

// Runs in the small lifetime guard's message loop. It has no dependency on
// rendering, catalog scanning or the main dispatcher being responsive.
internal sealed class DockWinKey:IDisposable
{
    delegate nint Keyboard(int code,nint message,nint info);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern nint GetModuleHandleW(string? module);
    [DllImport("user32.dll",SetLastError=true)]static extern nint SetWindowsHookExW(int type,Keyboard callback,nint module,uint thread);
    [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]static extern nint CallNextHookEx(nint hook,int code,nint message,nint info);
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint processId);
    readonly WinTap state=new();
    readonly Keyboard callback;
    readonly Action tap;
    readonly uint parent;
    nint hook;
    internal bool Installed=>hook!=0;
    internal DockWinKey(uint parentId,Action onTap)
    {
        parent=parentId;tap=onTap;
        callback=Filter;
        hook=SetWindowsHookExW(13,callback,GetModuleHandleW(null),0);
    }
    nint Filter(int code,nint message,nint info)
    {
        if(code==0&&info!=0){
            try{
                bool down=message is 0x100 or 0x104;
                int key=Marshal.ReadInt32(info);
                bool win=key is 0x5B or 0x5C;
                bool injected=(Marshal.ReadInt32(info,8)&0x10)!=0;
                if(!win&&down)state.Change(0,true);
                else if(win&&!injected&&state.Change(key,down,Win.Down(0x10)||Win.Down(0x11)||Win.Down(0x12))){
                    // Only a bare Win release needs masking. Deliver a balanced
                    // release even when Start is suppressed. All chords pass through.
                    Win.Input[] mask=[new(){Type=1,Virtual=0xE8},new(){Type=1,Virtual=0xE8,KeyFlags=2},
                        new(){Type=1,Virtual=(ushort)key,KeyFlags=3}];
                    if(Win.SendInput(3,mask,40)==3){AllowSetForegroundWindow(parent);tap();return 1;}
                }
            }catch{state.Reset();}
        }
        return CallNextHookEx(hook,code,message,info);
    }
    public void Dispose()
    {
        if(hook!=0)UnhookWindowsHookEx(hook);
        hook=0;GC.KeepAlive(callback);
    }
}
