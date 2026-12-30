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
    internal void Toggle(string id)
    {
        if(preview||disposed||prefs.SessionPaused||TaskbarLease.Fullscreen())return;
        if(active==id){CloseMenu();return;}
        CloseMenu(false);
        var area=SystemParameters.WorkArea;
        double maxW=Math.Max(260,area.Width-32),maxH=Math.Max(240,area.Height-118);
        double width=id switch{"controls" or "mixer"=>374,"calendar"=>358,"windows"=>420,"devices"=>349,
            _=>maxW>=812?Math.Min(maxW,864):Math.Min(maxW,542)};
        double height=id switch{"controls"=>546,"mixer"=>437,"calendar"=>456,"windows"=>490,"devices"=>414,_=>526};
        width=Math.Min(maxW,width);height=Math.Min(maxH,height);
        showing=new();
        Grid body=id switch{
            "mixer"=>Surface(prefs.Glass,31,new DockPanel{Margin=new(20),Children={
                Header("Звук приложений",Tool("К управлению","\uE72B",()=>Toggle("controls"),34)),Scroll(new MixerPane(prefs))}},out _),
            "controls"=>Surface(prefs.Glass,31,Controls(),out _),
            "calendar"=>Surface(prefs.Glass,31,Calendar(DateTime.Now),out _),
            "windows"=>Surface(prefs.Glass,31,WindowList(),out _),
            "devices"=>Surface(prefs.Glass,31,Devices(showing.Token),out _),
            _=>Launcher(width,height,showing.Token)
        };
        ShowPage(id,body,width,height,id=="mixer"?"controls":id);
    }

    void ShowPage(string id,Grid panel,double w,double h,string anchor)
    {
        var area=SystemParameters.WorkArea;
        var at=anchors.GetValueOrDefault(anchor)??anchors["apps"];
        double x=Left+at.TranslatePoint(new Point(at.ActualWidth*.5,0),this).X;
        double left=Math.Clamp(x-w*.5,area.Left+12,Math.Max(area.Left+12,area.Right-w-12));
        source=new Point(Math.Clamp((x-left)/w,.04,.96),1);
        active=id;bubble=panel;
        panel.Margin=new(12);
        var page=popup=new Window{
            Title="Sky · "+(id switch{"calendar"=>"Календарь","controls"=>"Центр управления","mixer"=>"Звук приложений","devices"=>"Устройства","windows"=>"Окна",_=>"Приложения"}),
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,
            ShowInTaskbar=false,Topmost=true,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.Manual,
            Left=left-12,Top=area.Bottom-89-h-12,Width=w+24,Height=h+24,Content=panel,FontFamily=Face
        };
        Magnify(-1000);
        page.SourceInitialized+=(_,_)=>TaskbarLease.Tool(page);
        page.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Escape){
                if(queryBox is { Text.Length: > 0 })queryBox.Clear();else CloseMenu();
                e.Handled=true;
            }
        };
        KeyboardNavigation.SetTabNavigation(page,KeyboardNavigationMode.Cycle);
        page.Deactivated+=(_,_)=>{
            if(ReferenceEquals(page,popup)&&!IsMouseOver)CloseMenu();
        };
        page.Closed+=(_,_)=>{if(ReferenceEquals(popup,page))ForgetPage();};
        Motion.Attach(page);
        page.Show();page.Activate();page.UpdateLayout();
        Motion.Bloom(panel,source,null);
        if(id is "apps" or "search")queryBox?.Focus();
    }
    void ForgetPage()
    {
        showing?.Cancel();showing?.Dispose();showing=null;
        refreshPanel=null;popup=null;active="";bubble=null;queryBox=null;
    }
    void CloseMenu(bool animate=true)
    {
        var page=popup;var body=bubble;
        ForgetPage();
        if(page==null)return;
        if(animate&&body!=null&&page.IsVisible&&!disposed){
            page.IsHitTestVisible=false;
            Motion.Bloom(body,source,()=>page.Close());
        }else page.Close();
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
        foreach(var t in windows)list.Children.Add(MenuRow(t.Title,"\uE8A7",()=>SelectWindow(t)));
        if(windows.Count>0)list.Children.Add(Rule());
        if(app.CanRun&&app.Launch.Length>0){
            if(windows.Count==0)list.Children.Add(MenuRow("Открыть","\uE8A7",()=>Launch(app)));
            int index=Pins.FindIndex(a=>a.Key==app.Key);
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
        double h=Math.Clamp(85+list.Children.Count*43,124,Math.Max(128,SystemParameters.WorkArea.Height-125));
        ShowPage("actions",surface,Math.Min(345,SystemParameters.WorkArea.Width-36),h,anchor);
    }
    internal DockPanel WindowList()
    {
        var body=new DockPanel{Margin=new(22,20,22,18)};
        body.Children.Add(Header("Открытые окна",Tool("Представление задач","\uE7C4",()=>SystemKey(9)),Tool("Закрыть","\uE711",()=>CloseMenu())));
        var list=new StackPanel();
        if(Running.Count==0)list.Children.Add(Text("Открытых окон пока нет",14,false,true));
        foreach(var t in Running)list.Children.Add(MenuRow(t.Title,"",()=>SelectWindow(t),Icon(ForWindow(t),30)));
        if(Pins.Count>0){
            list.Children.Add(Rule());list.Children.Add(Text("Закреплено",15,true));
            foreach(var app in Pins)list.Children.Add(MenuRow(app.Name,"",()=>Launch(app),Icon(app,30)));
        }
        body.Children.Add(Scroll(list));return body;
    }
}
