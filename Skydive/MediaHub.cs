using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using NAudio.CoreAudioApi;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Playback=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
namespace Skydive;

internal sealed record Track(string Title,string Artist,string App,bool Playing,bool Video,double Seconds,double Duration,BitmapSource? Cover,Color Tint);
internal sealed partial class MediaHub : IDisposable
{
    internal Track? Now {get;private set;}
    Manager? manager;
    Session? session;
    MMDeviceEnumerator? endpoints;MMDevice? output;
    long sampleAt,peakAt;
    double playbackRate=1;
    readonly MediaSignals signals=new();
    bool managerEvents,sessionEvents;
    bool updating,disposed;
    string lastTitle="",preferred="";
    long preferenceExpires;
    BitmapSource? art;
    Color tint=Color.FromRgb(115,172,255);
    float peak;
    internal bool VideoMusic;
    internal void Prefer(string app){preferred=app;preferenceExpires=Environment.TickCount64+30000;signals.Changed();}
    internal float Beat()
    {
        if(Now?.Playing!=true||disposed)return 0;
        if(Environment.TickCount64<peakAt)return peak;
        peakAt=Environment.TickCount64+45;
        try{
            endpoints??=new MMDeviceEnumerator();
            output??=endpoints.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            float level=Math.Clamp(output.AudioMeterInformation.MasterPeakValue*2,0,1);
            peak=Math.Max(peak*.78f,level);
        }catch{output?.Dispose();output=null;}
        return peak;
    }
    static string AppName(string s)
    {
        if(s.Contains("dotify"))return "Dotify";
        if(s.Contains("yandex")||s.Contains("music.yandex"))return "Яндекс Музыка";
        if(s.Contains("spotify"))return "Spotify";
        if(s.Contains("edge")||s.Contains("chrome")||s.Contains("browser")||s.Contains("firefox")||s.Contains("opera"))return "Браузер";
        return Path.GetFileNameWithoutExtension(s).Split('!').Last();
    }
    static bool Playing(Session session)=>session.GetPlaybackInfo()?.PlaybackStatus==Playback.Playing;
    async Task ReadCover(IRandomAccessStreamReference? source)
    {
        art=null;tint=Color.FromRgb(111,157,226);
        if(source==null)return;
        try{
            using var stream=await source.OpenReadAsync();
            if(stream.Size==0||stream.Size>16_000_000)return;
            using var data=stream.AsStreamForRead();
            var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=160;img.StreamSource=data;img.EndInit();img.Freeze();art=img;
            var bmp=new FormatConvertedBitmap(img,PixelFormats.Bgra32,null,0);
            var pixels=new byte[bmp.PixelWidth*bmp.PixelHeight*4];bmp.CopyPixels(pixels,bmp.PixelWidth*4,0);
            long r=0,g=0,b=0,w=0;
            for(int i=0;i<pixels.Length;i+=44){int k=1+Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]))-Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]));b+=k*pixels[i];g+=k*pixels[i+1];r+=k*pixels[i+2];w+=k;}
            if(w>0)tint=Color.FromRgb((byte)(r/w),(byte)(g/w),(byte)(b/w));
        }catch(Exception e){Paths.Log("cover",e);}
    }
    public async Task Refresh(bool force=false)
    {
        long time=Environment.TickCount64;
        if(disposed||updating)return;
        if(!signals.TryStart(time,force,session!=null,managerEvents&&(session==null||sessionEvents)))
        {
            if(Now is {Playing:true} track&&time-sampleAt>=250)
            {Now=MediaSignals.Advance(track,time-sampleAt,playbackRate);sampleAt=time;}
            return;
        }
        updating=true;
        try{
            if(manager==null)
            {
                var source=await Manager.RequestAsync();
                if(disposed)return;
                SetManager(source);
                if(manager==null)return;
            }
            var sessions=manager.GetSessions();
            var wanted=time<preferenceExpires?sessions.FirstOrDefault(x=>AppName(x.SourceAppUserModelId.ToLowerInvariant())==preferred):null;
            var main=manager.GetCurrentSession();
            SelectSession(wanted??(main!=null&&Playing(main)?main:sessions.FirstOrDefault(Playing)??main));
            if(session==null){Now=null;return;}
            var pi=session.GetPlaybackInfo();
            if(pi.PlaybackStatus is Playback.Closed or Playback.Stopped){Now=null;return;}
            var info=await session.TryGetMediaPropertiesAsync();
            if(disposed||session==null)return;
            var tl=session.GetTimelineProperties();
            var app=AppName(session.SourceAppUserModelId.ToLowerInvariant());
            bool playing=Playing(session);
            var title=info.Title?.Trim()??"";if(title==""){Now=null;return;}
            string artworkKey=string.Join("\n",app,title,info.Artist,info.AlbumTitle);
            if(lastTitle!=artworkKey){lastTitle=artworkKey;await ReadCover(info.Thumbnail);}
            if(disposed)return;
            sampleAt=Environment.TickCount64;
            playbackRate=pi.PlaybackRate??1;
            bool video=app=="Браузер"?!VideoMusic:info.PlaybackType==Windows.Media.MediaPlaybackType.Video;
            double seconds=tl.Position.TotalSeconds;
            if(playing)seconds+=Math.Clamp((DateTimeOffset.UtcNow-tl.LastUpdatedTime).TotalSeconds,0,1200)*(pi.PlaybackRate??1);
            double duration=tl.EndTime.TotalSeconds;
            if(duration<0||duration>86400)duration=0;
            Now=new Track(title,info.Artist?.Trim()??"",app,playing,video,Math.Max(0,duration>0?Math.Min(duration,seconds):seconds),duration,art,tint);
        }
        catch(Exception e){Now=null;SelectSession(null);SetManager(null);signals.Failed(time);Paths.Log("media-read",e);}
        finally{updating=false;}
    }
    internal async Task<bool> Send(string action,double value=0)
    {
        try{
            await Refresh(true);
            var target=session;
            if(disposed||updating||target==null)return false;
            bool ok=action switch{
                "play"=>Playing(target)||await target.TryPlayAsync(),
                "pause"=>!Playing(target)||await target.TryPauseAsync(),
                "next"=>await target.TrySkipNextAsync(),
                "previous"=>await target.TrySkipPreviousAsync(),
                "seek"=>await target.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(Math.Max(0,value)).Ticks),
                _=>await target.TryTogglePlayPauseAsync()
            };
            signals.Changed();await Task.Delay(130);await Refresh(true);
            return ok;
        }catch(Exception e){Paths.Log("media-command",e);return false;}
    }
    public void Dispose(){if(disposed)return;disposed=true;SelectSession(null);SetManager(null);output?.Dispose();endpoints?.Dispose();}
}
public partial class Island
{
    internal MediaHub? Media;
    bool showingTrack,hideTrack;
    double dockLeft,dockTop;
    string coverKey="";
    void BindMedia()
    {
        PlayerToggle.Click+=async(_,_)=>await ControlTrack("toggle");
        PlayerPrevious.Click+=async(_,_)=>await ControlTrack("previous");
        PlayerNext.Click+=async(_,_)=>await ControlTrack("next");
        PlayerClose.Click+=(_,_)=>{hideTrack=true;DismissTrack();};
        PlayerSeek.MouseLeftButtonDown+=async(_,e)=>{
            e.Handled=true;
            if(Media?.Now is {Duration:>0} tr)await ControlTrack("seek",Math.Clamp(e.GetPosition(PlayerSeek).X/PlayerSeek.ActualWidth,0,1)*tr.Duration);
        };
        PlayerCover.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;OpenPanel?.Invoke();};
    }
    async Task ControlTrack(string action,double value=0)
    {
        if(Media!=null&&!await Media.Send(action,value))ShowReply("Плеер не поддержал это действие.");
    }
    internal void BringPlayer(){hideTrack=false;transientUntil=0;if(replying)Compact(mini);}
    void DismissTrack()
    {
        if(!showingTrack)return;
        showingTrack=false;Player.Visibility=Visibility.Collapsed;Body.Visibility=Visibility.Visible;Left=dockLeft;Top=dockTop;
        Pet.Playback=null;Compact(mini);
    }
    internal static string TimeLabel(double value)=>TimeSpan.FromSeconds(Math.Clamp(value,0,86400)).ToString(value>=3600?@"h\:mm\:ss":@"m\:ss");
    internal void TrackView(Track? track)
    {
        if(notice!=null||recording)return;
        if(track==null){DismissTrack();hideTrack=false;return;}
        string key=track.Title+track.Artist;
        if(key!=coverKey)hideTrack=false;
        if(hideTrack||Busy||replying||transientUntil!=0||moving){if(!moving)DismissTrack();return;}
        if(!showingTrack)
        {
            dockLeft=Left;dockTop=Top;showingTrack=true;
            Expanded(504,143,dockLeft,dockTop);
            Optic.Corner=36;
            Pet.Margin=new Thickness(12,24,0,0);Pet.Width=Pet.Height=92;
            Body.Visibility=Visibility.Collapsed;Player.Visibility=Visibility.Visible;
            Player.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(225)));
            Optic.Schedule();
        }
        if(key!=coverKey)
        {
            coverKey=key;PlayerTitle.Text=track.Title;
            PlayerArtist.Text=track.Artist.Length>0?track.Artist+"   ·   "+track.App:track.App;
            PlayerArt.ImageSource=track.Cover;CoverGlyph.Visibility=track.Cover==null?Visibility.Visible:Visibility.Hidden;
            CoverGlyph.Text=track.Video?"\uE714":"\uE8D6";
            var c=track.Tint;
            PlayerGlow.Color=Color.FromArgb(153,c.R,c.G,c.B);
            PlayerProgress.Background=new SolidColorBrush(Color.FromRgb((byte)(155+c.R*.39),(byte)(155+c.G*.39),(byte)(155+c.B*.39)));
        }
        PlayerToggle.Content=track.Playing?"\uE769":"\uE768";
        PlayerToggle.ToolTip=track.Playing?"Пауза":"Продолжить";
        PlayerSeconds.Text=TimeLabel(track.Seconds);PlayerTotal.Text=track.Duration>0?TimeLabel(track.Duration):"LIVE";
        PlayerProgress.Width=Math.Max(2,PlayerSeek.ActualWidth*(track.Duration>0?Math.Clamp(track.Seconds/track.Duration,0,1):1));
        Pet.Playback=track.Playing?(track.Video?Mood.Cinema:Mood.Dance):Mood.Pause;
        Pet.Level=Media?.Beat()??.34f;
    }
}
