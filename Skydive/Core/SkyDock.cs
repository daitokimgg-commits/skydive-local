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
    readonly DispatcherTimer pulse=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(350)};
    internal readonly Grid Bar;
    readonly LiquidGlass lens;
    readonly StackPanel strip=Row();
    readonly TextBlock clock=Text("",14,true),day=Text("",11,false,true);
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
    string signature="";
    static readonly CultureInfo Russian=CultureInfo.GetCultureInfo("ru-RU");

    internal SkyDock(Controller owner,bool preview=false)
    {
        sky=owner;prefs=sky.Settings;this.preview=preview;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;ShowInTaskbar=false;ShowActivated=false;Topmost=!preview;
        Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.Manual;
        Title="Sky · Док";FontFamily=Face;Height=112;
        strip.Margin=new(10,6,10,6);strip.VerticalAlignment=VerticalAlignment.Center;
        Bar=Surface(prefs.Glass,25,strip,out lens);lens.SlowWhenIdle=true;
        Bar.Height=68;Bar.VerticalAlignment=VerticalAlignment.Bottom;Bar.Margin=new(14,0,14,10);
        Content=Bar;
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

    internal void Sync()
    {
        if(disposed||preview)return;
        lens.ActiveGlass=prefs.Glass;
        Magnify(-1000);
        if(!prefs.DockReplacesBar||Paths.Trial){lease?.Dispose();lease=null;}
        pulse.Start();Tick();
    }
    async void ReplaceBar()
    {
        if(lease!=null||waitingBar||!prefs.DockReplacesBar||Paths.Trial||disposed)return;
        waitingBar=true;
        var attempt=lease=new TaskbarLease();
        try{
            bool activeBar=await attempt.Acquire();
            if(disposed||lease!=attempt)return;
            if(!activeBar){
                attempt.Dispose();lease=null;
                prefs.DockReplacesBar=false;sky.Studio.ReplaceBar.IsChecked=false;prefs.Save();
                sky.Studio.DockHint.Text="Windows оставила системную панель на месте. Док расположен над ней.";
            }
            PositionDock();
        }finally{waitingBar=false;}
    }
    void Tick()
    {
        if(disposed)return;
        if(prefs.SessionPaused||TaskbarLease.Fullscreen()){
            if(IsVisible){CloseMenu(false);Hide();}
            return;
        }
        UpdateTime(DateTime.Now);
        PositionDock();
        if(!IsVisible)Show();
        ReplaceBar();
        if(!busyScan&&Environment.TickCount64>=nextScan&&popup==null&&!IsMouseOver)_=ScanWindows();
        refreshPanel?.Invoke();
    }
    internal void UpdateTime(DateTime now)
    {
        if(lastMinute==now.Minute&&clock.Text==now.ToString("HH:mm"))return;
        lastMinute=now.Minute;
        clock.Text=now.ToString("HH:mm");
        day.Text=now.ToString("ddd, d MMM",Russian).TrimEnd('.');
    }
    void PositionDock()
    {
        if(preview||disposed)return;
        Rect area=SystemParameters.WorkArea;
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
        if(areaWidth>0)Rebuild(areaWidth);
    }
    internal static List<AppEntry> ResolvePins(AppEntry[] apps,string[]? saved)
    {
        var list=new List<AppEntry>();
        void AddPin(AppEntry? app){if(app!=null&&!list.Any(a=>a.Key==app.Key))list.Add(app);}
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
            var results=await Task.Run(()=>Win.Windows().Where(w=>w.Bounds.Width>=40&&w.Bounds.Height>=24)
                .Where(w=>!w.Exe.Equals("Skydive",StringComparison.OrdinalIgnoreCase)).Take(80).ToList());
            if(disposed)return;
            string current=string.Join(",",results.Select(x=>x.Hwnd).Order());
            Running=results;
            if(current!=signature){
                signature=current;Rebuild(areaWidth);
            }
        }catch(Exception e){Paths.Log("dock-windows",e);}
        finally{busyScan=false;}
    }
    void Release()
    {
        if(disposed)return;
        disposed=true;pulse.Stop();CloseMenu(false);
        lease?.Dispose();lease=null;
    }
    public void Dispose()
    {
        if(disposed)return;
        Release();Close();
    }
}
