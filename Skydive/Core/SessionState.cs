using System.Runtime.InteropServices;
namespace Skydive;

internal sealed partial class Controller
{
    [DllImport("wtsapi32.dll")]static extern bool WTSRegisterSessionNotification(nint window,uint flags);
    [DllImport("wtsapi32.dll")]static extern bool WTSUnRegisterSessionNotification(nint window);
    bool sessionEvents,sessionLocked,suspended,disconnected;
    void BeginSessionEvents()
    {
        sessionEvents=WTSRegisterSessionNotification(hwnd,0);
        if(!sessionEvents)Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
    }
    void EndSessionEvents()
    {
        if(sessionEvents)WTSUnRegisterSessionNotification(hwnd);
        else if(!testing&&hwnd!=0)Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged;
    }
    void SessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e)=>Dispatch(()=>UpdateSession(0x2b1,(int)e.Reason));
    internal void UpdateSession(int message,int change)
    {
        if(disposed)return;
        if(message==0x2b1)
        {
            switch(change)
            {
                case 7:case 6:sessionLocked=true;break;
                case 8:case 5:sessionLocked=false;break;
                case 2:case 4:disconnected=true;break;
                case 1:case 3:disconnected=false;break;
                default:return;
            }
        }
        else if(message==0x218)
        {
            if(change==4)suspended=true;
            else if(change is 7 or 18)suspended=false;
            else return;
        }
        else return;
        bool pause=sessionLocked||suspended||disconnected;
        if(Settings.SessionPaused==pause)return;
        Settings.SessionPaused=pause;dock?.Sync();
        Agent.Link.Suspend(pause);
        if(pause)
        {
            desktopEvents?.Track(0,false);
            Agent.InvalidateSources();Agent.CloseFeed();Agent.Selected=Agent.LastWindow=null;
            fore=0;voiceTarget=null;inbox.Clear();listener=new();
            Stop();Island.HideNotice();Studio.RefreshTitle();
            if(!testing)Resume();
        }
        else
        {
            desktopEvents?.Dirty();
            if(!testing)Resume();
        }
    }
}
