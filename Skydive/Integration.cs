using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Interop;

namespace Skydive;
internal static partial class Diagnostics
{
    internal static void Snapshot(FrameworkElement el,string name)
    {
        el.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)el.ActualWidth,(int)el.ActualHeight,96,96,PixelFormats.Pbgra32);
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen())dc.DrawRectangle(new VisualBrush(el){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(el.RenderSize)},null,new Rect(el.RenderSize));
        bmp.Render(v);SavePng(name+".png",bmp);
    }
    static async Task CheckStyle()
    {
        var bg=new Window{Width=610,Height=720,Content=new DemoSurface(),WindowStyle=WindowStyle.None,WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,ShowActivated=false};
        bg.Show();
        var p=new SkyPointer();var cfg=new Settings{Mode=WorkMode.Shared};
        var a=new Agent(cfg,p);var w=new Studio(cfg,a){Topmost=false,ShowActivated=false,Left=bg.Left+60,Top=bg.Top+60};
        w.Optic.TestBackdrop=new WindowInteropHelper(bg).Handle;
        int[] sample=new int[0];int stride=0;
        int[] Demo(int x,int y,int width,int height){
            if(sample.Length==width*height&&stride==width)return sample;
            var surface=new DemoSurface();var size=new Size(width,height);surface.Measure(size);surface.Arrange(new Rect(size));
            var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(surface);var pixels=new int[width*height];bmp.CopyPixels(pixels,width*4,0);sample=pixels;stride=width;return pixels;
        }
        w.Optic.TestSource=(x,y,b,h)=>w.Dispatcher.Invoke(()=>Demo(x,y,b,h));
        try{
            w.Live.Text="Слушаю «Скай»";w.Lamp.Fill=Brushes.Aquamarine;w.Show();await Task.Delay(600);Require(w.Optic.Live,"live refraction");
            foreach(string page in new[]{"home","personal","settings"}){
                w.Go(page);await Task.Delay(380);Snapshot(w,page);
            }
            w.SettingsPane.ScrollToVerticalOffset(w.SettingsPane.VerticalOffset+w.SourceState.TranslatePoint(new Point(),w.SettingsPane).Y-64);await Task.Delay(220);Snapshot(w,"Connections");
                    w.SettingsPane.ScrollToVerticalOffset(w.SettingsPane.VerticalOffset+w.CapsuleSection.TranslatePoint(new Point(),w.SettingsPane).Y-18);await Task.Delay(320);Snapshot(w,"Permissions");
            using(var temp=new Controller(true)){
                var at=bg.PointToScreen(new Point(96,94));var menu=temp.BuildMenu(at);
                menu.Optic.TestBackdrop=new WindowInteropHelper(bg).Handle;menu.Optic.TestSource=w.Optic.TestSource;
                menu.Display(false);await Task.Delay(500);Snapshot(menu,"Quick");menu.Close();
            }
            w.Clarity.Value=.15;await Task.Delay(500);Snapshot(w,"dense");
            w.Clarity.Value=1;await Task.Delay(500);Snapshot(w,"clear");
            w.Optic.TestSource=(_,_,width,height)=>Enumerable.Repeat(0xFFFFFF,width*height).ToArray();
            w.Optic.Schedule();await Task.Delay(480);Snapshot(w,"white");
            Require(w.Clarity.Value==1&&w.ButtonWatch.IsChecked==false,"background surface disabled until opted in");
            LiquidGlass.Clarity=.74;
            var desk=new SkyDesk(a){ShowActivated=false};
            desk.Optic.TestSource=(x,y,b,h)=>desk.Dispatcher.Invoke(()=>Demo(x,y,b,h));desk.Show();await Task.Delay(760);Snapshot(desk,"Desk");
            Require(desk.Optic.Live,"desktop lens · GPU="+desk.Optic.Accelerated+" · frame sample us "+desk.Optic.LastFrameUs);
            desk.Close();
        }finally{w.ClosingNow=true;w.Close();bg.Close();p.Close();}
    }
    static async Task CheckFeed()
    {
        var label=new System.Windows.Controls.TextBlock{FontSize=34,Margin=new Thickness(30),Text="SKYDIVE   12345",Foreground=Brushes.Black};
        var win=new Window{Width=460,Height=260,Background=Brushes.White,Content=label,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,ShowActivated=false};
        win.Show();await Task.Delay(350);
        try
        {
            var p=label.PointToScreen(new Point(0,0));var box=new Rect(p.X,p.Y,310,95);
            using var feed=new ScreenFeed(p);await feed.Ready(default);long first=feed.Revision;
            using var initial=feed.Crop(box);
            var words=await feed.Words(box);Note("Visible label "+words.Any(w=>w.Text.Contains("12345")));
            win.Background=Brushes.Navy;label.Foreground=Brushes.White;
            int number=Random.Shared.Next(21000,98999);
            label.Text="SKY   "+number;
            await Task.Delay(375);await feed.After(first,default);
            using var after=feed.Crop(box);
            Require(feed.Revision>first&&initial.GetPixel(3,78).R>210 && after.GetPixel(3,78).R<85,"WGC live desktop change "+first+" -> "+feed.Revision);
            string reply=await new Brain().Ask("Look at the image. Return only the digits you see in the image. No words.","Прочитай число на экране.",default,frame:feed.ForModel(box),limit:32);
            Note("Image only, expected "+number+", read "+reply);
            Require(reply.Contains(number.ToString()),"local visual inference from current OS stream");
        }
        finally{win.Close();}
    }
    static async Task CheckApp()
    {
        var testSurface=new DemoSurface();
        var bg=new Window{Width=544,Height=690,Content=testSurface,Topmost=true,WindowStyle=WindowStyle.None,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,ShowActivated=false};
        bg.Show();
        var start=Stopwatch.StartNew();
        using var c=new Controller(true);
        var studio=c.Studio;var island=c.Island;
        c.Settings.Speak=false;
        c.Settings.Left=(int)bg.Left+129;c.Settings.Top=(int)bg.Top+22;
        studio.Optic.TestBackdrop=island.Optic.TestBackdrop=new WindowInteropHelper(bg).Handle;
        c.Boot();
        Note("Boot "+start.ElapsedMilliseconds+" ms");
        for(int i=0;i<120 && (!c.Voice.Active||c.Agent.Apps.Entries.Length==0);i++)await Task.Delay(80);
        Note("Ready "+start.ElapsedMilliseconds+" ms");
        Require(c.Voice.Active && c.Voice.Input.Contains("fifine",StringComparison.OrdinalIgnoreCase),"live FIFINE WASAPI");
        Require(c.Agent.Apps.Entries.Length>20,"catalog "+c.Agent.Apps.Entries.Length);
        Require(c.Agent.Apps.Resolve("кодекс").Launch.StartsWith(@"shell:AppsFolder\OpenAI.Codex_"),"OpenAI app");
        Require(c.Agent.Apps.Resolve("годот").CanRun,"Godot");
        Snapshot(island.Root,"Island");
        c.Open("home");await Task.Delay(340);Snapshot(studio.PanelRoot,"Studio");
        Require(studio.IsVisible&&studio.Optic.Live&&!island.IsVisible,"glass panel");
        c.Open("voice");await Task.Delay(200);Snapshot(studio.PanelRoot,"Voice");
        c.Open("apps");studio.Search.Text="блокнот";await Task.Delay(250);
        Require(studio.AppList.Children.Count>0,"filtered programs");
        c.Open("home");
        await c.Run("Привет",false);
        Require(studio.ChatLog.Children.Count==2,"conversation");
        Note(studio.Foot.Text);
        c.Settings.Mode=WorkMode.Preview;
        var result=await c.Agent.Run("Открой Калькулятор и нажми плюс",default);
        Require(result.Contains("Калькулятор")&&result.Contains("плюс"),"chained preview");
        await c.Run("Покажи курсор",false);
        c.Settings.Mode=WorkMode.Background;
        var cleared=await c.Agent.Request("Очисти память",default);
        Require(cleared.Contains("очищена"),"direct action without custom permission dialog in isolated profile");
        c.Collapse();
        Require(island.IsVisible&&!studio.IsVisible,"collapse");
        c.Voice.Change(ListenMode.Off,"fifine");
        await Task.Delay(420);
        Require(!c.Voice.Active,"mic off");
        c.Voice.Change(ListenMode.Wake,"fifine");
        await Task.Delay(650);
        Require(c.Voice.Active,"mic resumed");
        c.Voice.Change(ListenMode.Off,"fifine");
        c.Studio.ClosingNow=true;studio.Close();island.Close();bg.Close();
        var tm=Stopwatch.StartNew();
        int elapsed=0;
        var reply=await c.Agent.Model.Ask("Ответь только по-русски кратко.","Какого цвета трава?",default,_=>{if(elapsed==0)elapsed=(int)tm.ElapsedMilliseconds;},limit:40);
        Note($"Qwen first token {elapsed} ms, response {reply}");
        Require(reply.Length>1,"local Qwen chat");
    }
}
