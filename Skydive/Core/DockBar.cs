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
        strip.Children.Clear();tiles.Clear();anchors.Clear();
        foreach(var t in new[]{clock,day})if(t.Parent is Panel old)old.Children.Remove(t);
        const int pitch=53;
        bool narrow=width<640;
        void Add(string id,string label,UIElement mark,Action action,bool running=false,Action? more=null){
            var grid=new Grid();
            grid.Children.Add(mark);
            if(running)grid.Children.Add(new Ellipse{Width=4,Height=4,VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new(0,0,0,-1),Fill=Ink("FFF7F9FF"),Stroke=Ink("65000000"),StrokeThickness=.6});
            var tile=Key(label,grid,action,pitch,54);
            tile.RenderTransformOrigin=new Point(.5,.91);
            tile.RenderTransform=new TransformGroup{Children={new ScaleTransform(),new TranslateTransform()}};
            tile.HorizontalContentAlignment=HorizontalAlignment.Center;
            if(more!=null)tile.PreviewMouseRightButtonUp+=(_,e)=>{e.Handled=true;more();};
            anchors[id]=tile;tiles.Add(tile);strip.Children.Add(tile);
        }
        Add("apps","Приложения и устройства",Dots(42),()=>Toggle("apps"));
        Add("sky","Открыть Sky",new Companion{Width=38,Height=38,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,3,0,0),Reduced=true,Follow=false},
            ()=>{CloseMenu(false);sky.Open("home");},false,()=>{CloseMenu(false);sky.Open("settings");});
        if(!narrow)Add("search","Поиск приложений",Glyph("\uE721",21),()=>Toggle("search"),false,()=>SystemKey(0x53));
        if(!narrow)Add("view","Представление задач",Glyph("\uE7C4",21),()=>SystemKey(0x09),false,()=>Toggle("windows"));
        int extra=(narrow?2:4)*pitch+28+20+15+53+79;
        int available=Math.Max(0,Math.Min(14,(int)(width-extra-16)/pitch));
        var included=new HashSet<nint>();
        void App(AppEntry item,List<Target> windows){
            string id="app/"+item.Key;
            foreach(var t in windows)included.Add(t.Hwnd);
            Add(id,item.Name,Icon(item,43),()=>{
                if(windows.Count>1){AppActions(item,windows,id);return;}
                if(windows.Count==1&&windows[0].Alive){SelectWindow(windows[0]);return;}
                Launch(item);
            },windows.Count>0,()=>AppActions(item,windows,id));
        }
        var groups=Running.GroupBy(w=>w.Exe,StringComparer.OrdinalIgnoreCase).ToList();
        var loose=groups.Where(g=>!Pins.Any(a=>Catalog.Matches(a,g.First()))).ToArray();
        bool overflow=Pins.Count+loose.Length>available;
        int capacity=Math.Max(0,available-(overflow?1:0));
        foreach(var app in Pins.Take(capacity))App(app,Running.Where(w=>Catalog.Matches(app,w)).ToList());
        foreach(var group in loose.Take(Math.Max(0,capacity-Pins.Count))){
            var list=group.Where(w=>!included.Contains(w.Hwnd)).ToList();
            if(list.Count>0)App(ForWindow(list[0]),list);
        }
        if(overflow||narrow&&available>0)Add("windows","Все окна и закреплённые",Glyph("\uE712",20),()=>Toggle("windows"));
        strip.Children.Add(Rule(true));
        Add("controls","Центр управления",Glyph("\uE9E9",22),()=>Toggle("controls"),false,()=>SystemKey(0x41));
        clock.TextAlignment=day.TextAlignment=TextAlignment.Center;
        var date=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={clock,day}};
        var time=Key("Календарь",date,()=>Toggle("calendar"),79,50);
        time.PreviewMouseRightButtonUp+=(_,e)=>{e.Handled=true;SystemKey(0x4E);};
        strip.Children.Add(time);anchors["calendar"]=time;
        strip.Measure(new Size(double.PositiveInfinity,68));
        double full=strip.DesiredSize.Width+28;
        Width=Math.Min(width,full);
        if(full>width)Bar.LayoutTransform=new ScaleTransform(width/full,width/full);else Bar.LayoutTransform=Transform.Identity;
        hoverX=double.NaN;
    }
    internal AppEntry ForWindow(Target target)
    {
        var known=All.FirstOrDefault(x=>x.ProcessKey==Catalog.Key(target.Exe));
        if(known!=null)return known;
        string file="";
        try{using var p=Process.GetProcessById(target.Pid);file=p.MainModule?.FileName??"";}catch{}
        return new(target.Exe,"",target.Exe,SourceKind.Running,file);
    }

    double hoverX=double.NaN;
    internal void Magnify(double x,bool instant=false)
    {
        if(Motion.CalmNow||!prefs.DockMagnify||popup!=null)x=-1000;
        if(!instant&&Math.Abs(x-hoverX)<2)return;
        hoverX=x;
        foreach(var b in tiles){
            if(b.RenderTransform is not TransformGroup group)continue;
            var scale=(ScaleTransform)group.Children[0];var translate=(TranslateTransform)group.Children[1];
            // Layout slots, rather than animated bounds, prevent a hover feedback loop.
            double center=System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(b).Left+b.ActualWidth*.5;
            double distance=(center-x)/64;
            double weight=Math.Exp(-distance*distance);
            double slide=11.5*distance*Math.Exp(-distance*distance*.41);
            void To(Animatable transform,DependencyProperty property,double target){
                if(instant||Motion.CalmNow){
                    transform.BeginAnimation(property,null);transform.SetValue(property,target);return;
                }
                var next=new DoubleAnimation(target,TimeSpan.FromMilliseconds(x<0?196:106)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
                transform.BeginAnimation(property,next);
            }
            To(scale,ScaleTransform.ScaleXProperty,1+weight*.29);
            To(scale,ScaleTransform.ScaleYProperty,1+weight*.29);
            To(translate,TranslateTransform.YProperty,-8*weight);
            To(translate,TranslateTransform.XProperty,slide);
            Panel.SetZIndex(b,(int)(100*weight));
        }
    }

    internal void SelectWindow(Target target)
    {
        CloseMenu(false);
        if(preview||!target.Alive)return;
        if(Win.GetForegroundWindow()==target.Hwnd&&!Win.IsIconic(target.Hwnd))Win.ShowWindowAsync(target.Hwnd,6);
        else Win.Activate(target);
    }
    async void Launch(AppEntry app)
    {
        if(preview)return;
        CloseMenu(false);
        try{
            if(app.Source==SourceKind.Running||string.IsNullOrEmpty(app.Launch))return;
            await Catalog.Start(app,default,false);
        }catch(Exception e){Paths.Log("dock-launch",e);sky.Island.Toast("Не удалось открыть «"+app.Name+"»");}
    }
    void SystemKey(ushort key,ushort modifier=0x5B)
    {
        if(preview)return;
        CloseMenu(false);
        try{
            if(key==0)Win.Send(new Win.Input{Type=1,Virtual=modifier},new Win.Input{Type=1,Virtual=modifier,KeyFlags=2});
            else Win.Send(new Win.Input{Type=1,Virtual=modifier},new Win.Input{Type=1,Virtual=key},
                new Win.Input{Type=1,Virtual=key,KeyFlags=2},new Win.Input{Type=1,Virtual=modifier,KeyFlags=2});
        }catch(Exception e){Paths.Log("dock-system",e);sky.Island.Toast("Windows не открыла панель");}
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
