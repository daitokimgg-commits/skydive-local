using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static Skydive.DockVisuals;
using static Skydive.Paint;

namespace Skydive;

internal sealed partial class SkyDock
{
    CancellationTokenSource? showing;
    Point source;
    Window? retiring;
    void FinishClosing(){
        var last=retiring;retiring=null;
        if(last?.Content is Grid grid)Motion.StopBloom(grid);
        last?.Close();
    }
    internal void Toggle(string id)
    {
        if(preview||disposed||prefs.SessionPaused||!IsVisible)return;
        ++activation;
        if(active==id){CloseMenu();return;}
        CloseMenu();
        var area=DockArea;
        double maxW=Math.Max(260,area.Width-32),maxH=Math.Max(240,area.Height-118);
        double width=id switch{"orbit"=>384,"controls" or "mixer"=>374,"calendar"=>358,"windows" or "background"=>456,"notices"=>375,"devices"=>349,
            _=>maxW>=812?Math.Min(maxW,864):Math.Min(maxW,542)};
        double height=id switch{"orbit"=>535,"controls"=>546,"mixer"=>437,"calendar"=>456,"windows"=>500,"background"=>Math.Clamp(170+Parked.Count*46,315,500),"notices"=>404,"devices"=>414,_=>526};
        width=Math.Min(maxW,width);height=Math.Min(maxH,height);
        showing=new();
        Grid body=id switch{
            "orbit"=>Surface(prefs.Glass,31,Orbit(),out _),
            "mixer"=>Surface(prefs.Glass,31,new DockPanel{Margin=new(20),Children={
                Header("Звук приложений",Tool("К управлению","\uE72B",()=>Toggle("controls"),34)),Scroll(new MixerPane(prefs))}},out _),
            "controls"=>Surface(prefs.Glass,31,Controls(),out _),
            "calendar"=>Surface(prefs.Glass,31,Calendar(DateTime.Now),out _),
            "windows" or "background"=>Surface(prefs.Glass,31,WindowList(showing.Token,id=="background"),out _),
            "notices"=>Surface(prefs.Glass,31,Notices(),out _),
            "devices"=>Surface(prefs.Glass,31,Devices(showing.Token),out _),
            _=>Launcher(width,height,showing.Token)
        };
        ShowPage(id,body,width,height,id switch{"mixer"=>"controls","windows"=>"view","notices"=>"calendar",_=>id});
    }

    void ShowPage(string id,Grid panel,double w,double h,string anchor)
    {
        var area=DockArea;
        var at=anchors.GetValueOrDefault(anchor)??anchors["apps"];
        double x=Left+at.TranslatePoint(new Point(at.ActualWidth*.5,0),this).X;
        double left=Math.Clamp(x-w*.5,area.Left+12,Math.Max(area.Left+12,area.Right-w-12));
        source=new Point(Math.Clamp((x-left)/w,.04,.96),1);
        active=id;bubble=panel;
        panel.Margin=new(12);
        var page=popup=new Window{
            Title="Sky · "+(id switch{"orbit"=>"Орбита","calendar"=>"Календарь","controls"=>"Центр управления","mixer"=>"Звук приложений","devices"=>"Устройства","windows"=>"Окна","background"=>"В фоне","notices"=>"Уведомления",_=>"Приложения"}),
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,
            ShowInTaskbar=false,Topmost=true,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.Manual,
            Left=left-12,Top=area.Bottom-76-h-12,Width=w+24,Height=h+24,Content=panel,FontFamily=Face
        };
        Magnify(-1000);
        page.SourceInitialized+=(_,_)=>TaskbarLease.Tool(page);
        page.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Tab&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
                e.Handled=true;
                string[] sections=["apps","windows","background","orbit","controls","calendar"];
                int idx=Math.Max(0,Array.IndexOf(sections,id));
                int step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?-1:1;
                Toggle(sections[(idx+step+sections.Length)%sections.Length]);return;
            }
            if(e.Key==System.Windows.Input.Key.F&&Keyboard.Modifiers==ModifierKeys.Control){
                e.Handled=true;
                if(queryBox!=null){queryBox.Focus();queryBox.SelectAll();}else Toggle("search");
                return;
            }
            if(e.Key==System.Windows.Input.Key.Escape){
                if(queryBox is { Text.Length: > 0 })queryBox.Clear();else CloseMenu();
                e.Handled=true;
            }
        };
        KeyboardNavigation.SetTabNavigation(page,KeyboardNavigationMode.Cycle);
        page.Deactivated+=(_,_)=>{
            if(ReferenceEquals(page,popup)&&!IsMouseOver)CloseMenu();
        };
        page.Closed+=(_,_)=>{
            Motion.StopBloom(panel);
            if(ReferenceEquals(popup,page))ForgetPage();
            if(ReferenceEquals(retiring,page))retiring=null;
        };
        Motion.Attach(page);
        panel.Opacity=0;
        page.Show();page.UpdateLayout();
        if(popup!=page)return;
        Motion.Bloom(panel,source,null);
        panel.Opacity=1;
        page.Activate();
        if(id is "apps" or "search")queryBox?.Focus();
    }
    void ForgetPage()
    {
        showing?.Cancel();showing?.Dispose();showing=null;
        refreshPanel=null;popup=null;active="";bubble=null;queryBox=null;
    }
    void CloseMenu(bool animate=true)
    {
        FinishClosing();
        var page=popup;var body=bubble;
        ForgetPage();
        if(page==null)return;
        if(animate&&body!=null&&page.IsVisible&&!disposed){
            retiring=page;
            page.IsHitTestVisible=false;
            TaskbarLease.Tool(page,true,true);
            Motion.Bloom(body,source,()=>page.Close());
        }else{if(body!=null)Motion.StopBloom(body);page.Close();}
    }
    static DockPanel Header(string title,params Button[] actions)
    {
        var top=new DockPanel{Margin=new(0,0,0,12)};
        foreach(var b in actions.Reverse()){
            DockPanel.SetDock(b,Dock.Right);b.Margin=new(6,0,0,0);top.Children.Add(b);
        }
        top.Children.Add(Text(title,19,true));DockPanel.SetDock(top,Dock.Top);return top;
    }
    static Button MenuRow(string label,string symbol,Action action,FrameworkElement? mark=null)
    {
        var line=new DockPanel{Margin=new(8,0,8,0)};
        var icon=mark??Glyph(symbol,17);
        icon.Width=30;icon.Margin=new(0,0,9,0);
        line.Children.Add(icon);line.Children.Add(Text(label,14));
        var b=Key(label,line,action,double.NaN,42);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;return b;
    }
    void AppActions(AppEntry app,List<Target> windows,string anchor)
    {
        if(preview)return;
        CloseMenu(false);
        var list=new StackPanel();
        foreach(var t in windows)list.Children.Add(WindowRow(t));
        bool parked=windows.Count==0&&Parked.FirstOrDefault(b=>b.App.Key==app.Key)!=null;
        if(parked){
            showing=new();
            var entry=Parked.First(b=>b.App.Key==app.Key);
            var status=Text("В фоне",12,false,true);status.TextWrapping=TextWrapping.Wrap;
            list.Children.Add(status);
            list.Children.Add(ParkedRow(entry,()=>{
                nextScan=0;Parked.Clear();CloseMenu(false);
            },status,showing.Token));
        }
        if(windows.Count>0)list.Children.Add(Rule());
        if(app.CanRun&&app.Launch.Length>0){
            if(!parked)list.Children.Add(MenuRow(windows.Count==0?"Открыть":"Открыть ещё","\uE8A7",()=>Launch(app,windows.Count!=0)));
            if(Path.IsPathFullyQualified(app.Exe)&&!app.Exe.StartsWith(@"\\")&&File.Exists(app.Exe)){
                list.Children.Add(MenuRow("Показать в папке","\uE8B7",()=>{
                    CloseMenu();
                    try{
                        using var folder=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
                            UseShellExecute=false,ArgumentList={"/select,",app.Exe}});
                    }catch{sky.Island.Toast("Не удалось открыть папку");}
                }));
            }
            int index=Pins.FindIndex(a=>DockSearch.Id(a)==DockSearch.Id(app));
            list.Children.Add(MenuRow(index<0?"Закрепить в доке":"Убрать из дока",index<0?"\uE718":"\uE77A",()=>{
                if(index<0)Pins.Add(app);else Pins.RemoveAt(index);CloseMenu(false);SavePins();
            }));
            void Move(int dest){
                Pins.RemoveAt(index);Pins.Insert(dest,app);CloseMenu(false);SavePins();
            }
            if(index>0)list.Children.Add(MenuRow("Передвинуть влево","\uE72B",()=>Move(index-1)));
            if(index>=0&&index+1<Pins.Count)list.Children.Add(MenuRow("Передвинуть вправо","\uE72A",()=>Move(index+1)));
        }
        var body=new DockPanel{Margin=new(15)};
        body.Children.Add(Header(app.Name,Tool("Закрыть","\uE711",()=>CloseMenu(),32)));
        body.Children.Add(Scroll(list));
        var surface=Surface(prefs.Glass,26,body,out _);
        double h=Math.Clamp(85+(parked?70:0)+list.Children.Count*43,124,Math.Max(128,SystemParameters.WorkArea.Height-125));
        ShowPage("actions",surface,Math.Min(345,SystemParameters.WorkArea.Width-36),h,anchor);
    }
}
