using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using static Skydive.Paint;
namespace Skydive;

internal static partial class Diagnostics
{
    static IEnumerable<T> DockChildren<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T item)yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in DockChildren<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
    }

    static async Task DockChecks()
    {
        Paths.Trial=true;LiquidGlass.Calm=true;
        var monitor=new System.Drawing.Rectangle(0,0,1920,1080);
        Require(!TaskbarLease.CoversMonitor(monitor,new Win.R{Left=-7,Top=-7,Right=1927,Bottom=1087},true,0x15070000),"maximized frameless desktop app leaves dock visible");
        Require(TaskbarLease.CoversMonitor(monitor,new Win.R{Right=1920,Bottom=1080},false,0x90000000),"hide dock for borderless fullscreen");
        Require(!TaskbarLease.CoversMonitor(monitor,new Win.R{Right=1720,Bottom=1000},false,0x90000000),"windowed game keeps desktop available");
        var devices=DockDevices.Merge([
            new("buds","Наушники",false,20),new("buds","Наушники",true,0),
            new("mouse","Мышь",true,100),new("kbd","Клавиатура",false,80),
            new("empty","Без уровня",true,255),new("unknown","",false,null)]);
        Require(devices.Length==4&&devices.Count(x=>x.Connected)==3,"merge classic/BLE endpoints");
        Require(devices.Single(x=>x.Key=="buds").Detail=="0%"&&devices.Single(x=>x.Key=="mouse").Detail=="100%","real boundary charge levels");
        Require(devices.Single(x=>x.Key=="kbd").Charge==null&&devices.Single(x=>x.Key=="empty").Charge==null,"no stale or out-of-range charge");
        Require(DockDevices.Percent((byte)30)==30&&DockDevices.Percent(101)==null&&DockDevices.Percent(-1)==null&&DockDevices.Percent(null)==null,"battery input");
        var live=await Task.Run(()=>DockDevices.Read(default,false)).WaitAsync(TimeSpan.FromSeconds(12));
        Note("BT summary radios="+live.Count(x=>x.Link=="Bluetooth")+" connected="+live.Count(x=>x.Connected&&x.Link=="Bluetooth")+" charge="+live.Count(x=>x.Charge!=null)+" lastKnown="+live.Count(x=>x.Previous!=null)+" receivers="+live.Count(x=>x.Link=="Приёмник USB")+" keyboards="+live.Count(x=>x.Icon=="\uE765"));
        Require(live.All(x=>x.Charge is null or >=0 and <=100),"read Windows Bluetooth inventory");
        var start=Motion.Drop(800,490,new(.05,1),30,0);
        var half=Motion.Drop(800,490,new(.05,1),30,.4);
        var end=Motion.Drop(800,490,new(.05,1),30,1);
        Require(start.Bounds.Width<46&&half.Bounds.Width>200&&half.Bounds.Width<750&&end.Bounds.Width>798,"liquid contour grows from trigger");
        Require(start.Bounds.Bottom>489&&end.Bounds.Top<1,"contour stays anchored");
        var empty=Application.Current.Windows.Count;
        using var controller=new Controller(true);
        var dock=new SkyDock(controller,true){ExampleDevices=[
            new("a","Наушники",true,84),new("b","Клавиатура",true,62),
            new("c","Мышь",true,16),new("d","Геймпад",false,null)]};
        try{
            LiquidGlass.Calm=true;
            Require(!controller.Settings.DockEnabled&&!controller.Settings.DockReplacesBar,"portable profile leaves desktop settings alone");
            await Win.Sta(()=>{controller.Agent.Apps.Refresh();return true;});
            dock.CatalogChanged();
            var chosen=new List<AppEntry>();
            foreach(string k in new[]{"explorer","msedge","chrome","telegram","discord","notepad","calc","paint","steam","word","photos","code","spotify","robloxplayer","calculator","settings","excel","powerpoint","clock","outlook","obs","кодекс","capcut"}){
                var app=dock.All.FirstOrDefault(x=>x.ProcessKey==k||x.Key==k);
                if(app!=null&&!chosen.Contains(app))chosen.Add(app);
            }
            Note("Dock catalog="+dock.All.Length+" chosen="+chosen.Count+" pins="+dock.Pins.Count);
            Require(dock.All.Length>0,"installed apps for dock");
            Require(SkyDock.Filter(dock.All,dock.All[0].Name).Length>0,"search installed app");
            var list=chosen.Concat(dock.All).DistinctBy(x=>x.Key).Take(20).ToArray();
            dock.Pins=list.Take(6).ToList();dock.All=list;
            Require(SkyDock.ResolvePins(list,dock.Pins.Select(a=>a.Key).ToArray()).SequenceEqual(dock.Pins),"pin order preserved");
            foreach(int width in new[]{360,640,1024,1366,1920}){
                dock.Rebuild(width);Require(dock.Width<=width&&dock.Width>0,"fits "+width);
            }
            dock.UpdateTime(new DateTime(2026,12,30,16,30,0));
            dock.Running=dock.Pins.Take(3).Select((app,i)=>new Target(0,200+i,
                app.ProcessKey.Length>0?app.ProcessKey:app.Key,app.Name)).ToList();
            dock.Parked=dock.Pins.Skip(3).Take(2).Select((app,i)=>new ParkedApp(app,400+i,0,app.Exe,0)).ToList();
            dock.Rebuild(1920);
            var windows=DockVisuals.Surface(true,31,dock.WindowList(default),out _);
            var launcher=dock.Launcher(864,526,default);
            var input=dock.queryBox!;
            input.Text=list.First().Name;
            launcher.Measure(new Size(864,526));
            launcher.Arrange(new Rect(0,0,864,526));launcher.UpdateLayout();
            Require(DockChildren<Button>(launcher).Any(x=>AutomationProperties.GetName(x)==list[0].Name),"launcher filters tiles");
            input.Clear();
            var control=DockVisuals.Surface(true,31,dock.Controls(),out _);
            var calendar=DockVisuals.Surface(true,31,dock.Calendar(new DateTime(2026,12,30,16,30,0)),out _);
            var small=dock.Launcher(465,410,default);
            await Task.Delay(750);
            var studio=controller.Studio.PanelRoot;
            var alert=controller.Island;
            alert.Left=100;alert.Top=20;alert.Compact(true);
            alert.Display(new("test","Telegram","Алина","Смотрим кино сегодня вечером?",true,true));
            foreach(bool light in new[]{false,true}){
                RenderDock("apps",light,launcher,864,526,dock);
                RenderDock("windows",light,windows,456,500,dock);
                RenderDock("control",light,control,374,546,dock,calendar,alert);
                RenderDock("studio",light,studio,454,636,dock,small);
            }
            Require(DockChildren<TextBlock>(launcher).Any(t=>t.Text=="84%"),"charge shown in side pane");
            Require(DockChildren<Slider>(control).Count()==2,"two level controls");
            Require(DockChildren<Button>(control).Any(b=>AutomationProperties.GetName(b)=="Громкость по приложениям"),"dock opens audio sessions");
            Require(controller.Studio.MixerToggle!=null,"studio exposes app mixer");
            void Press(FrameworkElement root,string label){
                var button=DockChildren<Button>(root).First(b=>AutomationProperties.GetName(b)==label);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                root.UpdateLayout();
            }
            Require(DockChildren<Button>(launcher).Any(b=>AutomationProperties.GetName(b)=="Говорить со Sky"),"voice command from dock");
            Press(windows,"Показать фоновые приложения");
            Require(!DockChildren<Button>(windows).Any(b=>AutomationProperties.GetName(b).StartsWith("Закрыть окно")),"background filter hides open windows");
            Require(DockChildren<Button>(windows).Count(b=>AutomationProperties.GetName(b).StartsWith("Закрыть фоновое приложение"))==dock.Parked.Count,"each background row offers close");
            Press(windows,"Показать фоновые приложения");
            foreach(var op in new[]{"Выйти из Sky","Сон","Перезапуск","Выключить"}){
                Press(control,op);
                Require(DockChildren<Button>(control).Any(b=>AutomationProperties.GetName(b)=="Подтвердить"),op+" waits for confirmation");
                Press(control,"Отмена");
                Require(!DockChildren<Button>(control).Any(b=>AutomationProperties.GetName(b)=="Подтвердить"),op+" cancelled");
            }
            Press(calendar,"Следующий месяц");
            Require(DockChildren<TextBlock>(calendar).Any(b=>b.Text.Contains("2027")),"month rolls into next year");
            Press(calendar,"Сегодня");
            Require(DockChildren<TextBlock>(calendar).Any(b=>b.Text.Contains("2026")),"return to today");
            Require(DockChildren<Button>(calendar).Any(b=>AutomationProperties.GetName(b)=="Следующий месяц"),"calendar navigation");
            Require(DockChildren<Image>(launcher).Any(b=>b.Source!=null),"loaded real Windows icons");
            Require(!dock.IsVisible&&!controller.Studio.IsVisible&&!controller.Island.IsVisible,"no foreground UI");
        }finally{
            dock.Dispose();controller.Studio.ClosingNow=true;controller.Studio.Close();controller.Island.Close();controller.Pointer.Close();
        }
        if(Application.Current.Windows.Count>empty)Note("Remaining windows: "+string.Join(",",Application.Current.Windows.Cast<Window>().Select(w=>w.GetType().Name)));
        Require(Application.Current.Windows.Count<=empty,"no leaked windows");
    }

    static void RenderDock(string title,bool light,Grid panel,int w,int h,SkyDock dock,Grid? right=null,Island? alert=null)
    {
        const int W=1180;
        int H=Math.Max(784,h+136);
        var scene=new DrawingVisual();
        using(var dc=scene.RenderOpen()){
            dc.DrawRectangle(light?Mix(90,(0,"E7F5FF"),(.68,"DEE6F5"),(1,"F3D0C3")):Mix(100,(0,"0C0D11"),(.61,"17181B"),(1,"100F12")),null,new Rect(0,0,W,H));
            dc.DrawEllipse(light?Mix(90,(0,"FFC271"),(1,"ED704A")):Mix(90,(0,"FFAF4C"),(1,"AF2511")),null,new Point(678,361),287,287);
            for(int i=0;i<6;i++){
                int y=323+i*53;
                var shape=Geometry.Parse(FormattableString.Invariant($"M 0,{y} C 202,{y-170} 404,{y+198} 680,{y+88} S 1060,{y-150} 1180,{y-30} V {H} H 0 Z"));
                dc.DrawGeometry(light?Mix(78,(0,"FBFBFF"),(.46,"C5D4E7"),(1,"E2E9F1")):Mix(85,(0,"39393A"),(.25,"19191B"),(1,"060607")),Line(light?"47FFFFFF":"1DFFFFFF",1),shape);
            }
        }
        var image=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        image.Render(scene);
        void Draw(Grid view,int x,int y,int width,int height)
        {
            view.Measure(new Size(width,height));
            view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
            foreach(var optic in DockChildren<LiquidGlass>(view)){
                var at=optic.TranslatePoint(new Point(),view);
                int pw=(int)optic.ActualWidth,ph=(int)optic.ActualHeight;
                if(pw<=0||ph<=0)continue;
                int[] raw=new int[pw*ph];
                image.CopyPixels(new Int32Rect(x+(int)at.X,y+(int)at.Y,pw,ph),raw,pw*4,0);
                if(!optic.Accelerated)raw=new Lens().Render(0,0,pw,ph,optic.Corner,(_,_,_,_)=>raw,optic.InkTarget!=null).pixels;
                optic.Present(raw,true,pw,ph,optic.Accelerated);
            }
            view.UpdateLayout();
            var figure=new DrawingVisual();
            using(var dc=figure.RenderOpen()){
                var brush=new VisualBrush(view){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(-10,-10,width+20,height+20),Stretch=Stretch.Fill,AutoLayoutContent=false};
                dc.DrawRectangle(brush,null,new Rect(x-10,y-10,width+20,height+20));
            }
            image.Render(figure);
        }
        int start=right==null?(W-w)/2:title=="control"?208:104;
        Draw(panel,start,H-h-118,w,h);
        if(right!=null){
            if(title=="control")Draw(right,start+w+14,H-456-118,358,456);
            else Draw(right,start+w+14,H-410-118,465,410);
        }
        if(alert!=null)Draw(alert.Root,(W-(int)alert.Width)/2,12,(int)alert.Width,(int)alert.Height);
        Draw(dock.Bar,(W-(int)dock.Width)/2,H-101,(int)dock.Width,78);
        SavePng(title+(light?"-light":"-dark")+".png",image);
    }
}
