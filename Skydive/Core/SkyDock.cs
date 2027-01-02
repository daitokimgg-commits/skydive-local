using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static Skydive.Paint;
using static Skydive.DockVisuals;

namespace Skydive;

internal sealed partial class SkyDock : Window,IDisposable
{
    readonly Controller sky;
    readonly Settings prefs;
    readonly DispatcherTimer pulse=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(220)};
    internal readonly Grid Bar;
    readonly LiquidGlass lens;
    readonly StackPanel strip=Row();
    readonly TextBlock clock=Text("",13,true),day=Text("",10.5,false,true);
    readonly List<Button> tiles=[];
    readonly Dictionary<string,Button> anchors=new();
    readonly bool preview;
    TaskbarLease? lease;
    Window? popup;
    Grid? bubble;
    Action? refreshPanel;
    string active="";
    bool disposed,busyScan,waitingBar;
    long nextScan;
    int lastMinute=-1;
    double areaWidth;
    internal AppEntry[] All=[];
    internal List<AppEntry> Pins=[];
    internal List<Target> Running=[];
    internal List<ParkedApp> Parked=[];
    readonly List<string> displayOrder=[];
    string signature="";
    static readonly CultureInfo Russian=CultureInfo.GetCultureInfo("ru-RU");

    internal SkyDock(Controller owner,bool preview=false)
    {
        sky=owner;prefs=sky.Settings;this.preview=preview;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;ShowInTaskbar=false;ShowActivated=false;Topmost=!preview;
        Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.Manual;
        Title="Sky · Док";FontFamily=Face;Height=88;
        strip.Margin=new(8,4,8,4);strip.VerticalAlignment=VerticalAlignment.Center;
        Bar=Surface(prefs.Glass,22,strip,out lens);lens.SlowWhenIdle=true;
        Bar.Height=57;Bar.VerticalAlignment=VerticalAlignment.Bottom;Bar.Margin=new(12,0,12,8);
        Content=Bar;
        RowGlide.Attach(this);
        SourceInitialized+=(_,_)=>TaskbarLease.Tool(this,true);
        pulse.Tick+=(_,_)=>Tick();
        PreviewMouseMove+=(_,e)=>Magnify(e.GetPosition(strip).X);
        MouseLeave+=(_,_)=>Magnify(-1000);
        MouseRightButtonUp+=(_,e)=>{if(!e.Handled){Toggle("controls");e.Handled=true;}};
        Loaded+=(_,_)=>PositionDock();
        // A routed DPI event can come from every icon added by Rebuild. Enqueuing
        // another rebuild for each child starves input, rendering and even timers.
        // PositionDock already compares the work area on the next pulse.
        DpiChanged+=(_,e)=>{if(ReferenceEquals(e.OriginalSource,this))lens.Schedule();};
        Closed+=(_,_)=>Release();
        if(!preview)CatalogChanged();
    }

    readonly DockVisibility visibility=new();
    bool unavailable,foregroundGame;
    int retries;
    long retryAt,healthySince;
    nint foreground;
    long nextGameCheck;
    internal void Sync()
    {
        if(disposed||preview)return;
        lens.ActiveGlass=prefs.Glass;
        Magnify(-1000,true);
        unavailable=false;retryAt=0;retries=0;
        if(!prefs.DockReplacesBar||Paths.Trial||prefs.SessionPaused){
            lease?.Dispose();lease=null;
        }
        if(prefs.SessionPaused){StopExitTracking();pulse.Stop();Dismiss();return;}
        visibility.Reset();pulse.Start();Tick();
    }
    readonly TranslateTransform slide=new();
    bool hiding;
    int motionId;
    void MoveDock(bool closing,bool animate)
    {
        int id=++motionId;
        double start=IsVisible?slide.Y:19,alpha=IsVisible?Bar.Opacity:0;
        hiding=closing;
        Bar.IsHitTestVisible=!closing;
        Bar.RenderTransform=slide;
        slide.BeginAnimation(TranslateTransform.YProperty,null);
        Bar.BeginAnimation(OpacityProperty,null);
        slide.Y=closing?19:0;Bar.Opacity=closing?0:1;
        if(!animate||Motion.CalmNow){
            if(closing){Hide();hiding=false;}else if(!IsVisible)Show();
            return;
        }
        var ease=new CubicEase{EasingMode=closing?EasingMode.EaseIn:EasingMode.EaseOut};
        var duration=TimeSpan.FromMilliseconds(closing?135:185);
        var fade=new DoubleAnimation(alpha,Bar.Opacity,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        if(closing)fade.Completed+=(_,_)=>{
            if(disposed||id!=motionId)return;
            Hide();hiding=false;
        };
        slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(start,slide.Y,duration){
            EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        Bar.BeginAnimation(OpacityProperty,fade);
        if(!closing&&!IsVisible)Show();
    }
    void Dismiss(bool animate=false)
    {
        if(popup!=null||!animate)CloseMenu(false);
        Magnify(-1000,true);
        if(IsVisible&&(!animate||!hiding))MoveDock(true,animate);
    }
    void Recover()
    {
        lease?.Dispose();lease=null;healthySince=0;
        Dismiss();
        if(!disposed&&prefs.DockReplacesBar&&retries<3){
            retryAt=Environment.TickCount64+(700L<<retries++);
            return;
        }
        unavailable=true;
        sky.Studio.DockHint.Text="Не удалось безопасно заменить панель. Windows восстановлена. Выключи и включи док, чтобы повторить.";
        sky.Island.Toast("Панель Windows восстановлена");
    }
    async void ReplaceBar()
    {
        if(lease!=null||waitingBar||!prefs.DockReplacesBar||Paths.Trial||disposed||unavailable)return;
        waitingBar=true;
        var attempt=lease=new TaskbarLease();
        try{
            bool activeBar=await attempt.Acquire(()=>{
                if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(()=>{
                    if(!disposed&&lease==attempt)InvokeMenu();
                },DispatcherPriority.Input);
            });
            if(disposed||lease!=attempt)return;
            if(!activeBar){Recover();return;}
        }finally{waitingBar=false;}
        Tick();
    }
    bool Gaming(long now)
    {
        nint window=Win.GetForegroundWindow();
        if(window!=foreground||now>=nextGameCheck){
            bool changed=foreground!=window;
            foreground=window;nextGameCheck=now+1200;
            if(changed)nextScan=0;
            if(window==0||Win.Pid(window)!=Environment.ProcessId)
                foregroundGame=TaskbarLease.Fullscreen()||DockVisibility.Game(window,All);
        }
        return foregroundGame;
    }
    internal void InvokeMenu()
    {
        if(preview||disposed||unavailable||prefs.SessionPaused)return;
        if(popup!=null){
            CloseMenu();visibility.Reset();
            if(prefs.DockAutoHide||foregroundGame)Dismiss(true);
            return;
        }
        visibility.Invoke(Environment.TickCount64);
        Tick();
        if(IsVisible)Toggle("apps");
    }
    internal void SetAutoHide()
    {
        if(preview||disposed)return;
        prefs.DockAutoHide=!prefs.DockAutoHide;
        sky.Studio.DockHide.IsChecked=prefs.DockAutoHide;
        if(!Paths.Trial)prefs.Save();
        visibility.Reset();CloseMenu(false);
        if(prefs.DockAutoHide)Dismiss(true);
        Rebuild(areaWidth);
        if(!prefs.DockAutoHide)Tick();
    }
    void Tick()
    {
        if(disposed||prefs.SessionPaused||unavailable)return;
        if(prefs.DockReplacesBar&&!Paths.Trial){
            if(lease==null){if(Environment.TickCount64>=retryAt)ReplaceBar();return;}
            if(waitingBar)return;
            if(!lease.Live){Recover();return;}
            lease.Pulse();
            if(healthySince==0)healthySince=Environment.TickCount64;
            if(Environment.TickCount64-healthySince>=20000)retries=0;
        }
        long now=Environment.TickCount64;
        bool game=Gaming(now);
        bool edge=(game||prefs.DockAutoHide)&&DockVisibility.AtEdge(Win.Mouse,game);
        bool show=visibility.Visible(now,prefs.DockAutoHide,game,edge,IsVisible&&!hiding&&IsMouseOver,popup!=null);
        var interval=TimeSpan.FromMilliseconds(game?85:!show?72:220);
        if(pulse.Interval!=interval)pulse.Interval=interval;
        if(!show){
            if(exitEvent!=0)StopExitTracking();
            if(IsVisible||popup!=null)Dismiss(!game);
            return;
        }
        UpdateTime(DateTime.Now);
        PositionDock();
        if(!IsVisible||hiding)MoveDock(false,true);
        if(!busyScan&&now>=nextScan&&popup==null&&!IsMouseOver)_=ScanWindows();
        refreshPanel?.Invoke();
    }
    internal void UpdateTime(DateTime now)
    {
        if(lastMinute==now.Minute&&clock.Text==now.ToString("HH:mm"))return;
        lastMinute=now.Minute;
        clock.Text=now.ToString("HH:mm");
        day.Text=now.ToString("ddd, d MMM",Russian).TrimEnd('.');
    }
    Rect DockArea=>lease?.Live==true?new Rect(0,0,SystemParameters.PrimaryScreenWidth,SystemParameters.PrimaryScreenHeight):SystemParameters.WorkArea;
    void PositionDock()
    {
        if(preview||disposed)return;
        Rect area=DockArea;
        if(area.IsEmpty||area.Width<1)return;
        if(Math.Abs(areaWidth-area.Width)>.5){areaWidth=area.Width;Rebuild(areaWidth);}
        double left=Math.Round(area.Left+(area.Width-Width)/2),top=Math.Round(area.Bottom-Height);
        if(!double.IsFinite(Left)||Math.Abs(Left-left)>.5||Math.Abs(Top-top)>.5){
            Left=left;Top=top;lens.Schedule();
            if(popup!=null)CloseMenu(false);
        }
    }

    internal void CatalogChanged()
    {
        if(disposed)return;
        var installed=sky.Agent.Apps.Entries;
        All=installed.Where(a=>a.CanRun&&a.Launch.Length>0&&a.Source!=SourceKind.Running&&
                !Regex.IsMatch(a.Name,@"^(?:uninstall|удал(?:ить|ение)|deinstall|skydive local|sky link)(?:\s|$)",RegexOptions.IgnoreCase))
            .DistinctBy(a=>a.Key).OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        Pins=ResolvePins(All,prefs.DockPins);
        nextScan=0;
        if(areaWidth>0)Rebuild(areaWidth);
    }
    internal static List<AppEntry> ResolvePins(AppEntry[] apps,string[]? saved)
    {
        var list=new List<AppEntry>();
        void AddPin(AppEntry? app){if(app!=null&&!list.Any(a=>DockSearch.Id(a)==DockSearch.Id(app)))list.Add(app);}
        if(saved!=null){
            foreach(var key in saved.Take(30))AddPin(apps.FirstOrDefault(a=>a.Key==key));
            return list;
        }
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        try{
            if(Directory.Exists(folder))
                foreach(string file in Directory.EnumerateFiles(folder,"*.lnk").OrderBy(File.GetCreationTimeUtc).Take(12)){
                    string key=Catalog.Key(Path.GetFileNameWithoutExtension(file));
                    AddPin(apps.FirstOrDefault(a=>a.Key==key||(key=="fileexplorer"&&a.ProcessKey=="explorer")));
                }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        foreach(string key in new[]{"explorer","msedge","chrome","telegram","discord","notepad","calc"}){
            if(list.Count>=6)break;
            AddPin(apps.FirstOrDefault(a=>a.ProcessKey==key||a.Key==key));
        }
        return list;
    }
    async Task ScanWindows()
    {
        busyScan=true;nextScan=Environment.TickCount64+2000;
        try{
            var catalog=All;
            var token=lifetime.Token;
            var windows=await Task.Run(DockInventory.Windows,token);
            if(disposed||popup!=null||catalog!=All)return;
            AcceptWindows(windows);
        }catch(OperationCanceledException){}
        catch(Exception e){Paths.Log("dock-windows",e);}
        finally{busyScan=false;}
    }
    void AcceptWindows(List<Target> windows)
    {
        string current=DockInventory.LayoutKey(windows);
        // Bringing a window to the front changes EnumWindows order. Keep the
        // physical icons where they were even as other apps appear and close.
        var live=windows.Select(w=>Catalog.Key(w.Exe))
            .Distinct(StringComparer.Ordinal).ToArray();
        displayOrder.RemoveAll(key=>!live.Contains(key));
        foreach(var key in live)if(!displayOrder.Contains(key))displayOrder.Add(key);
        TrackExit(windows);
        Running=windows;
        if(current!=signature&&popup==null&&!IsMouseOver){
            signature=current;Rebuild(areaWidth);
        }
    }
    void Release()
    {
        if(disposed)return;
        disposed=true;StopExitTracking();orbitTick?.Stop();flight?.Close();lifetime.Cancel();lifetime.Dispose();pulse.Stop();StopZoom();CloseMenu(false);
        lease?.Dispose();lease=null;
    }
    public void Dispose()
    {
        if(disposed)return;
        Release();Close();
    }
}
