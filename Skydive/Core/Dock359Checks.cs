using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
namespace Skydive;

internal static partial class Diagnostics
{
    static async Task Dock359Checks()
    {
        Paths.Trial=true;LiquidGlass.Calm=true;
        var examples=new (string,string,string)[]{
            ("Google Chrome","chrome","гугл хром"),("Telegram Desktop","Telegram","телега"),("Discord","Discord","дискорд"),
            ("Visual Studio Code","Code","вс код"),("Steam","steam","стим"),("CapCut","CapCut","кэп кат"),("ChatGPT","ChatGPT","чат джипити"),
            ("Counter-Strike 2","cs2","кс 2"),("OBS Studio","obs64","обс"),("Genshin Impact","genshin","геншин"),
            ("Microsoft Edge","msedge","эдж"),("Firefox","firefox","файрфокс"),("Microsoft Word","winword","ворд"),
            ("Roblox Player","RobloxPlayerBeta","роблокс"),("Spotify","spotify","спотифай"),("Notepad","notepad","блокнот")
        };
        var apps=examples.Select(x=>new AppEntry(x.Item1,"x",x.Item2+".exe",SourceKind.Menu)).ToArray();
        foreach(var (name,exe,query) in examples)
            Require(SkyDock.Filter(apps,query).FirstOrDefault()?.Name==name,"search "+query);
        Require(SkyDock.Filter(apps,"пщщпду").FirstOrDefault()==apps[0],"wrong layout google");
        var first=new Target(15,100,"chrome","Вкладка");
        var second=new Target(16,101,"chrome","Документы");
        var telegram=new Target(17,102,"Telegram","Чаты");
        var groups=SkyDock.GroupApps([apps[0],new("Chrome","chrome.lnk","chrome.exe",SourceKind.Desktop),apps[1]],
            [first,second,first,telegram],t=>apps[1]);
        Require(groups.Count==2&&groups.First().Windows.Count==2&&groups.Last().Windows.Count==1,"one tile per open application, multiple real windows");
        Require(SkyDock.GroupApps([],[],t=>apps[0]).Count==0,"no hidden-only tiles");
        Require(!CloseWindow.Try(new(0,0,"noop",""),out var blocked)&&!blocked,"reject missing target before elevation");
        Require(CloseWindow.Approved(["--close-one-window","12","1","0"])==2,"elevated helper rejects invalid request");
        Require(SkyDock.LevelAt(0,143)==100&&SkyDock.LevelAt(143,143)==0&&SkyDock.LevelAt(14.25,100)==85.75,"pixel precise volume");
        Require(SkyDock.LevelAt(-90,130)==100&&SkyDock.LevelAt(200,130)==0,"pointer outside captured slider");
        var parts=new DeviceInventory.Part[]{
            new("p","","2.4G Wireless Receiver",false,false,false,true,null),new("p","","",true,false,false,false,null),
            new("p","","",true,false,false,false,null),new("m","","USB Gaming Mouse",false,false,false,true,null),
            new("m","","",true,true,false,false,54),new("h","","HID",true,false,true,false,null)
        };
        var peripherals=DeviceInventory.Receivers(parts).ToArray();
        Require(peripherals.Length==2&&peripherals.Count(x=>x.Name=="Клавиатура")==1,"one keyboard for composite receiver; mouse media interface not a keyboard");
        Require(peripherals.Any(x=>x.Link=="Приёмник USB"&&!x.Charge.HasValue),"no invented USB battery");
        Require(DockDevices.Merge([new("one","Гарнитура",false,42)]).Single() is {Charge:null,Previous:42},"old charge never displayed as current");
        var cap=new Rect(12,0,274,60);var tray=new Rect(0,79,298,485);
        foreach(var reverse in new[]{false,true}){
            double previous=0;
            foreach(double p in new[]{.02,.09,.19,.3,.5,.75,1}){
                var outline=GlassMenu.JoinedShape(cap,tray,p,reverse);
                Require(outline.Bounds.Height>=previous&&outline.GetFlattenedPathGeometry().Figures.Count==1,"single continuous contour "+reverse+" "+p);
                previous=outline.Bounds.Height;
            }
        }
        var bounds=new System.Drawing.Rectangle(0,0,1920,1080);
        Require(DockVisibility.DesktopEdge(new(1919,1078),bounds)&&DockVisibility.DesktopEdge(new(1,1078),bounds)&&
            !DockVisibility.DesktopEdge(new(-1,1078),bounds),"any part of the bottom edge restricted to the primary screen");
        var start=DockLift.Shape(0,out double startY);
        var middle=DockLift.Shape(.34,out double middleY);
        var end=DockLift.Shape(1,out double endY);
        Require(start.Bounds.Width<middle.Bounds.Width&&middle.Bounds.Width<end.Bounds.Width&&
            startY>middleY&&middleY>endY,"launch expands continuously upward from the icon");
        Require(IsolatedDockDesktop(),"test uses a separate Windows desktop");
        using var controller=new Controller(true);
        var island=controller.Island;
        using var dock=new SkyDock(controller,true);
        try{
            LiquidGlass.Calm=true;
            await Win.Sta(()=>{controller.Agent.Apps.Refresh();return true;});
            dock.CatalogChanged();dock.Pins=dock.Pins.Take(6).ToList();
            dock.Rebuild(1200);dock.UpdateTime(new DateTime(2026,12,31,16,30,0));
            island.Compact(false);island.Left=250;island.Top=25;
            island.Activity(false,"Слушаю «Скай»");
            island.Show();island.UpdateLayout();await Task.Delay(320);
            var menu=controller.BuildMenu(new Point(310,44));
            Require(menu.DisplayJoined(island),"menu attaches to real island");
            await Task.Delay(140);
            Require(island.Opacity==0&&menu.IsVisible,"one glass surface on screen");
            RenderDock("joined",false,(Grid)menu.Content,(int)menu.Width,(int)menu.Height,dock);
            menu.Close();
            Require(island.Opacity==1,"island restored after closing");
            island.Hide();
            LiquidGlass.Calm=false;
            var flight=new DockLift(apps[0],new Point(410,430));
            flight.Show();
            Require(!flight.ShowActivated&&!flight.IsHitTestVisible,"launch animation does not intercept clicks or focus");
            await Task.Delay(990);
            Require(!flight.IsVisible,"launch overlay self-closes");
            LiquidGlass.Calm=true;
            var studio=controller.Studio;
            studio.Show();studio.UpdateLayout();studio.Go("home");
            var tab=studio.TabRow.ActualWidth/5;
            Require(tab>10,"studio tabs laid out");
            studio.BeginTab(tab*.5);studio.DragTab(tab*2.35);
            Require(((TranslateTransform)studio.TabLens.RenderTransform).X>tab&&studio.Page=="home","lens follows without loading intervening tabs");
            studio.EndTab(tab*2.35);
            Require(studio.Page=="library","drop selects tab");
            studio.BeginTab(tab*2.5);studio.DragTab(tab*5.5);studio.EndTab(tab*5.5,true);
            Require(studio.Page=="library","cancel restores selected tab");
            studio.Hide();
            var controls=dock.Controls();
            controls.Measure(new Size(330,510));controls.Arrange(new Rect(0,0,330,510));controls.UpdateLayout();
            var sliders=DockChildren<Slider>(controls).ToArray();
            Require(sliders.Length==2,"two responsive level controls");
            foreach(var slider in sliders){
                slider.Value=48.25;
                var parent=(Grid)slider.Parent;
                var scale=(ScaleTransform)((Border)parent.Children[0]).RenderTransform;
                Require(Math.Abs(scale.ScaleY-.4825)<.00001,"fractional fill follows slider without rounding or device writes");
            }

            var open=dock.Pins.Take(2).ToList();
            dock.Running=open.Select((app,i)=>new Target(0,200+i,app.ProcessKey,app.Name)).ToList();
            dock.Parked=dock.Pins.Skip(2).Take(3).Select((a,i)=>new ParkedApp(a,400+i,0,a.Exe,0)).ToList();
            dock.Rebuild(1200);
            foreach(bool bg in new[]{false,true}){
                var menuList=DockVisuals.Surface(true,31,dock.WindowList(default,bg),out _);
                await Task.Delay(180);
                RenderDock(bg?"background":"foreground",false,menuList,456,500,dock);
                var names=DockChildren<Button>(menuList).Select(b=>AutomationProperties.GetName(b)).ToArray();
                Require(names.Count(x=>x.StartsWith("Закрыть окно"))==(bg?0:dock.Running.Count)&&
                    names.Count(x=>x.StartsWith("Закрыть фоновое"))==(bg?dock.Parked.Count:0),"exclusive list "+bg);
            }
            Require(DockChildren<Button>(dock.Bar).Count(b=>AutomationProperties.GetName(b)=="Фоновые приложения")==1,"dedicated background chevron");
        }finally{
            controller.Studio.ClosingNow=true;controller.Studio.Close();island.Close();controller.Pointer.Close();
        }
    }
}
