using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using static Skydive.DockVisuals;
using static Skydive.Paint;
using Path=System.IO.Path;

namespace Skydive;

internal sealed partial class SkyDock
{
    internal void Rebuild(double width)
    {
        if(width<1)return;
        StopZoom();RowGlide.Clear(strip);strip.Children.Clear();tiles.Clear();anchors.Clear();
        foreach(var t in new[]{clock,day})if(t.Parent is Panel old)old.Children.Remove(t);
        const int pitch=45;
        bool narrow=width<640;
        void Add(string id,string label,UIElement mark,Action action,bool running=false,Action? more=null){
            var grid=new Grid();
            grid.Children.Add(mark);
            if(running)grid.Children.Add(new Ellipse{Width=4,Height=4,VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new(0,0,0,-1),Fill=Ink("FFF7F9FF"),Stroke=Ink("65000000"),StrokeThickness=.6});
            var tile=Key(label,grid,action,pitch,46);
            tile.RenderTransformOrigin=new Point(.5,.91);
            tile.RenderTransform=new TransformGroup{Children={new ScaleTransform(),new TranslateTransform()}};
            tile.HorizontalContentAlignment=HorizontalAlignment.Center;
            if(more!=null)tile.PreviewMouseRightButtonUp+=(_,e)=>{e.Handled=true;more();};
            anchors[id]=tile;tiles.Add(tile);strip.Children.Add(tile);
        }
        Add("apps","Приложения и устройства",Dots(36),()=>Toggle("apps"));
        Add("sky","Открыть Sky",new Companion{Width=34,Height=34,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,2,0,0),Reduced=true,Follow=false},
            ()=>{CloseMenu(false);sky.Open("home");},false,()=>{CloseMenu(false);sky.Open("settings");});
        anchors["sky"].PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton==MouseButton.Middle&&!preview){e.Handled=true;CloseMenu(false);sky.DockVoice();}
        };
        anchors["sky"].ToolTip="Sky · открыть  /  средняя кнопка — голос  /  правая — настройки";
        if(!narrow)Add("search","Поиск приложений",Glyph("\uE721",19),()=>Toggle("search"));
        Add("view","Окна и фоновые приложения",Glyph("\uE7C4",19),()=>Toggle("windows"),false,ToggleDesktop);
        anchors["view"].ToolTip="Окна и фон  /  правая кнопка — свернуть или вернуть окна";
        if(!narrow){
            Add("orbit","Орбита · таймер, заметка и файлы",OrbitIcon(),()=>Toggle("orbit"),false,()=>sky.SetWinter(!prefs.Winter));
            anchors["orbit"].ToolTip="Орбита  ·  правая кнопка — Новый год";
        }
        int extra=(narrow?3:5)*pitch+24+16+15+45+68+30+32;
        int available=Math.Max(0,Math.Min(11,(int)(width-extra-16)/pitch));
        void App(AppEntry item,List<Target> windows){
            string id="app/"+item.Key;
            Add(id,item.Name,Icon(item,39),()=>{
                var current=Running.Where(t=>windows.Any(w=>w.Pid==t.Pid&&w.Hwnd==t.Hwnd)&&t.Alive).ToList();
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&item.Launch.Length!=0){Launch(item,true);return;}
                if(current.Count>1){AppActions(item,current,id);return;}
                if(current.Count==1){

                    SelectWindow(current[0],true);return;
                }
                Launch(item);
            },windows.Count>0,()=>AppActions(item,Running.Where(t=>windows.Any(w=>w.Pid==t.Pid&&w.Hwnd==t.Hwnd)||DockInventory.Matches(item,t)).ToList(),id));
        }
        var entries=GroupApps(Pins,Running.OrderBy(w=>displayOrder.IndexOf(Catalog.Key(w.Exe))),ForWindow);
        bool overflow=entries.Count>available;
        int capacity=Math.Max(0,available-(overflow?1:0));
        foreach(var entry in entries.Take(capacity))App(entry.App,entry.Windows);
        if(overflow||narrow&&available>0)Add("windows","Все окна и закреплённые",Glyph("\uE712",20),()=>Toggle("windows"));
        strip.Children.Add(Rule(true));
        var background=Key("Фоновые приложения",Glyph("\uE70E",15),()=>Toggle("background"),32,42);
        strip.Children.Add(background);anchors["background"]=background;
        Add("controls","Центр управления",Glyph("\uE9E9",20),()=>Toggle("controls"),false,()=>Toggle("mixer"));
        var soundButton=anchors["controls"];
        soundButton.ToolTip="Управление · правая кнопка — микшер · колесо — громкость · средняя — без звука";
        soundButton.PreviewMouseWheel+=(_,e)=>{e.Handled=true;NudgeSound(Math.Sign(e.Delta)*2);};
        soundButton.PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton==MouseButton.Middle){e.Handled=true;NudgeSound(0);}
        };
        clock.TextAlignment=day.TextAlignment=TextAlignment.Center;
        var date=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={clock,day}};
        var time=Key("Календарь",date,()=>Toggle("calendar"),68,45);
        time.PreviewMouseRightButtonUp+=(_,e)=>{e.Handled=true;Toggle("notices");};
        strip.Children.Add(time);anchors["calendar"]=time;
        var pin=Key(prefs.DockAutoHide?"Оставить панель на экране":"Скрыть панель · показать клавишей Win",
            Glyph(prefs.DockAutoHide?"\uE718":"\uE70D",14),SetAutoHide,29,39);
        strip.Children.Add(pin);anchors["pin"]=pin;
        strip.Measure(new Size(double.PositiveInfinity,57));
        double full=strip.DesiredSize.Width+24;
        Width=Math.Min(width,full);
        if(full>width)Bar.LayoutTransform=new ScaleTransform(width/full,width/full);else Bar.LayoutTransform=Transform.Identity;
        hoverX=double.NaN;
        if(!preview&&IsVisible&&popup==null)PositionDock();
    }
    internal sealed record DockGroup(AppEntry App,List<Target> Windows);
    internal static List<DockGroup> GroupApps(IEnumerable<AppEntry> pins,IEnumerable<Target> running,Func<Target,AppEntry> resolve)
    {
        var groups=pins.DistinctBy(DockSearch.Id).Select(x=>new DockGroup(x,[])).ToList();
        var byId=groups.ToDictionary(x=>DockSearch.Id(x.App));
        foreach(var windows in running.DistinctBy(w=>(w.Hwnd,w.Pid)).GroupBy(w=>DockSearch.Canon(Catalog.Key(w.Exe)))){
            var first=windows.First();
            if(!byId.TryGetValue(windows.Key,out var group)){
                group=groups.FirstOrDefault(x=>DockInventory.Matches(x.App,first));
                if(group==null){
                    var app=resolve(first);
                    string key=DockSearch.Id(app);
                    if(!byId.TryGetValue(key,out group)){
                        group=new(app,[]);groups.Add(group);byId[key]=group;
                    }
                }
                byId[windows.Key]=group;
            }
            group.Windows.AddRange(windows);
        }
        return groups;
    }
    internal AppEntry ForWindow(Target target)
    {
        string key=Catalog.Key(target.Exe);
        var known=All.FirstOrDefault(x=>x.ProcessKey==key&&DockInventory.Matches(x,target))??All.FirstOrDefault(x=>x.Key==key);
        if(known!=null)return known;
        string file="";
        try{using var p=Process.GetProcessById(target.Pid);file=p.MainModule?.FileName??"";}catch{}
        return new(target.Exe,"",target.Exe,SourceKind.Running,file);
    }

    double hoverX=double.NaN;
    bool zooming;
    long lastFrame;
    void StopZoom()
    {
        if(zooming)CompositionTarget.Rendering-=ZoomFrame;
        zooming=false;
    }
    internal void Magnify(double x,bool instant=false)
    {
        if(Motion.CalmNow||!prefs.DockMagnify||popup!=null){x=-1000;instant=true;}
        if(!instant&&Math.Abs(x-hoverX)<.5)return;
        hoverX=x;
        if(instant||!IsVisible){
            StopZoom();UpdateZoom(1);return;
        }
        if(zooming)return;
        zooming=true;lastFrame=Stopwatch.GetTimestamp();
        CompositionTarget.Rendering+=ZoomFrame;
    }
    void ZoomFrame(object? sender,EventArgs e)
    {
        if(disposed||!IsVisible){StopZoom();return;}
        long frame=Stopwatch.GetTimestamp();
        double dt=Math.Clamp((frame-lastFrame)/(double)Stopwatch.Frequency,.001,.05);
        lastFrame=frame;
        if(!UpdateZoom(1-Math.Exp(-dt*(hoverX<0?22:30))))StopZoom();
    }
    bool UpdateZoom(double alpha)
    {
        bool moving=false;
        double Ease(double now,double to){
            if(Math.Abs(now-to)<.001||alpha>=1)return to;
            moving=true;return now+(to-now)*alpha;
        }
        foreach(var b in tiles){
            if(b.RenderTransform is not TransformGroup group)continue;
            var scale=(ScaleTransform)group.Children[0];var translate=(TranslateTransform)group.Children[1];
            double center=System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(b).Left+b.ActualWidth*.5;
            double distance=(center-hoverX)/55;
            double weight=hoverX<0?0:Math.Exp(-distance*distance);
            double slide=weight>.00001?10*distance*Math.Exp(-distance*distance*.41):0;
            scale.ScaleX=scale.ScaleY=Ease(scale.ScaleX,1+weight*.245);
            translate.Y=Ease(translate.Y,-6.5*weight);
            translate.X=Ease(translate.X,slide);
        }
        return moving;
    }

    void OpenSystem(string uri)
    {
        if(preview)return;
        CloseMenu(false);
        try{using var p=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
        catch(Exception ex){Paths.Log("dock-settings",ex);sky.Island.Toast("Эта функция Windows недоступна");}
    }
    void SavePins(){
        prefs.DockPins=Pins.Select(a=>a.Key).ToArray();
        if(!preview)prefs.Save();
        Rebuild(areaWidth);
    }
}
