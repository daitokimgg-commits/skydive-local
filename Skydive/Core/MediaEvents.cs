using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
namespace Skydive;

internal sealed partial class MediaHub
{
    void Sessions(Manager sender,SessionsChangedEventArgs args)=>signals.Changed();
    void Current(Manager sender,CurrentSessionChangedEventArgs args)=>signals.Changed();
    void Metadata(Session sender,MediaPropertiesChangedEventArgs args)=>signals.Changed();
    void PlaybackState(Session sender,PlaybackInfoChangedEventArgs args)=>signals.Changed();
    void Timeline(Session sender,TimelinePropertiesChangedEventArgs args)=>signals.Changed();

    static void Remove(Action remove){try{remove();}catch(Exception e){Paths.Log("media-release",e);}}
    void SetManager(Manager? value)
    {
        if(manager is {} old)
        {
            Remove(()=>old.SessionsChanged-=Sessions);
            Remove(()=>old.CurrentSessionChanged-=Current);
        }
        manager=value;managerEvents=false;
        if(value==null)return;
        try{
            value.SessionsChanged+=Sessions;
            value.CurrentSessionChanged+=Current;
            managerEvents=true;
        }catch(Exception e){Paths.Log("media-manager-events",e);}
    }

    void SelectSession(Session? value)
    {
        if(ReferenceEquals(session,value))return;
        if(session is {} old)
        {
            Remove(()=>old.MediaPropertiesChanged-=Metadata);
            Remove(()=>old.PlaybackInfoChanged-=PlaybackState);
            Remove(()=>old.TimelinePropertiesChanged-=Timeline);
        }
        session=value;sessionEvents=false;lastTitle="";Now=null;
        if(value==null)return;
        try{
            value.MediaPropertiesChanged+=Metadata;
            value.PlaybackInfoChanged+=PlaybackState;
            value.TimelinePropertiesChanged+=Timeline;
            sessionEvents=true;
        }catch(Exception e){Paths.Log("media-session-events",e);}
    }
}
