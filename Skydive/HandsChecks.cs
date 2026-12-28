using System.Windows;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckNote()
    {
        var p=new SkyPointer();var a=new Agent(new Settings(),p);
        try{
            async Task Test(string cmd,string exact)
            {
                var response=await a.Request(cmd,default);Note(response);
                string file=response.Split('\n')[^1];
                Require(File.Exists(file)&&file.StartsWith(Paths.Home),"new file in sandbox");
                string read=File.ReadAllText(file);Require(exact==""?read.Length>=50:read==exact,"verified saved content, "+read.Length+" characters");
                bool visible=await Agent.WaitUntil(()=>Win.Windows().Any(t=>t.Exe.Equals("notepad",StringComparison.OrdinalIgnoreCase)&&t.Title.Contains(Path.GetFileNameWithoutExtension(file))),default,4000);
                Require(visible,"file is open in native Notepad");
                var w=Win.Inspect(Win.GetForegroundWindow());
                if(w!=null&&w.Exe.Equals("notepad",StringComparison.OrdinalIgnoreCase)&&w.Title.Contains(Path.GetFileNameWithoutExtension(file))&&!w.Title.StartsWith("*"))
                    Agent.Hotkey(w,17,87);
            }
            await Test("Создай блокнот и напиши в нём «Моя первая заметка»","Моя первая заметка");
            await Test("Составь короткий план на день из трёх пунктов и вставь в блокнот","");
        }finally{a.CloseFeed();p.Close();}
    }
    static async Task NetworkCheck()
    {
        var p=new SkyPointer();
        try{
            var a=new Agent(new Settings{Mode=WorkMode.Preview},p);
            foreach(string phrase in new[]{"нажми на видео мистера биста","нажми на 3 во втором ряду и включи","вруби музыку в дотифае","включи песню в яндекс музыке","включи на ютубе путешествие в Японию","поставь на паузу"})Note(phrase+" → "+await a.Request(phrase,default));
            Require(Agent.GridPosition("нажми на 3 во втором ряду и включи")== (2,3),"relative grid");
            var list=await Agent.YouTubeSearch("MrBeast",default);Note("YouTube count "+list.Length+" · "+list.FirstOrDefault()?.By);
            var forecast=await Net.Forecast((await Net.Location("Москве",default))!,0,default);Note(forecast);
            var news=await Net.News("",default);Note("News count "+news.Length);
            var web=await Net.Search("как устроено солнечное затмение",default);Note("Web count "+web.Length+" · "+web.FirstOrDefault()?.Title);
            Require(list.Length>0&&web.Length>0&&news.Length>0&&forecast.Contains("°C"),"online sources");
        }finally{p.Close();}
    }
    static async Task CheckPlayer()
    {
        using var hub=new MediaHub();await hub.Refresh(true);
        Note("System player available: "+(hub.Now!=null));
        var island=new Island{Left=340,Top=100};island.Compact(true);island.Show();await Task.Delay(180);
        try{
            var art=Directory.GetFiles(Path.GetFullPath(Path.Combine(Paths.Home,"..","verify-draw","Creations")),"drawing.png",SearchOption.AllDirectories).FirstOrDefault();
            var cover=art==null?null:new System.Windows.Media.Imaging.BitmapImage(new Uri(art));
            var tr=new Track("Лунная орбита","Демо","Dotify",true,false,73,202,cover,System.Windows.Media.Color.FromRgb(50,151,202));
            island.TrackView(tr);await Task.Delay(520);island.TrackView(tr);
            await Task.Delay(70);Snapshot(island.Root,"Music");
            Require(island.Pet.Playback==Mood.Dance&&island.Player.IsVisible,"capsule music");
            island.TrackView(tr with{Title="Звёздная ночь",Artist="Видео",App="YouTube",Video=true});
            await Task.Delay(530);Snapshot(island.Root,"Movie");
            Require(island.Pet.Playback==Mood.Cinema,"capsule movie");
            island.TrackView(null);await Task.Delay(270);Require(!island.Player.IsVisible,"player retract");
        }finally{island.Close();}
    }
    static async Task ClientSurface()
    {
        var c=new Catalog();
        await Task.Run(c.Refresh);
        foreach(string name in new[]{"Telegram","Discord","Dotify"})
        {
            var a=c.Resolve(name);Note(name+" source="+a.Source);
            try{
                var w=await Catalog.Start(a,default,true);if(w==null){Note("no window");continue;}
                Win.Activate(w);await Task.Delay(name=="Telegram"?1800:3500);
                w=Win.Windows().Where(t=>Catalog.Matches(a,t)).OrderByDescending(t=>t.Bounds.Width).FirstOrDefault()??w;
                Win.Activate(w);await Task.Delay(350);
                var items=await Task.Run(()=>Controls.List(w,true));
                Note(w.Exe+" active="+(Win.GetForegroundWindow()==w.Hwnd)+" "+w.Bounds.Size+" "+string.Join(" ",items.GroupBy(h=>h.Type.ProgrammaticName).Select(g=>g.Key.Split('.').Last()+"="+g.Count())));
                foreach(var h in items.Where(h=>h.IsEdit||Regex.IsMatch(h.Name,@"^(поиск|search|найти или начать беседу|войти|найти|друзья|find or start a conversation|главная|личные сообщения|direct messages|sign in|войти по номеру телефона)$",RegexOptions.IgnoreCase)).Take(8))
                    Note((Regex.IsMatch(h.Name,@"^(поиск|search|найти или начать беседу|войти|найти|друзья|find or start a conversation|главная|личные сообщения|direct messages|sign in|войти по номеру телефона)$",RegexOptions.IgnoreCase)?h.Name:"edit")+" "+h.Type.ProgrammaticName+" at "+(h.Spot-w.Bounds.TopLeft));
                Note("shape "+string.Join(" | ",items.Where(h=>h.Type==System.Windows.Automation.ControlType.ListItem&&h.Area.Width>155&&h.Spot.X<w.Bounds.Left+460&&h.Spot.Y>w.Bounds.Top+230).Take(4).Select(h=>Regex.Replace(h.Name,@"[\p{L}\d\p{So}]+","x").Replace("\n","|").Replace("\r","|"))));
                Note("name-hit "+items.Count(h=>Regex.IsMatch(h.Name,@"(?:^|\W)вар(я|юш|ва|еч)",RegexOptions.IgnoreCase)&&h.Type==System.Windows.Automation.ControlType.ListItem));
                Note("layout "+string.Join(" ",items.Where(h=>h.Spot.X<w.Bounds.Left+420&&h.Type!=System.Windows.Automation.ControlType.Text&&h.Type!=System.Windows.Automation.ControlType.Button&&h.Name.Length>0).Take(12).Select(h=>$"{h.Type.ProgrammaticName[12]}{(int)(h.Area.X-w.Bounds.Left)},{(int)(h.Area.Y-w.Bounds.Top)}:{(int)h.Area.Width}x{(int)h.Area.Height} len={h.Name.Length}")));
                if(Win.GetForegroundWindow()==w.Hwnd){
                    using var feed=new ScreenFeed(Win.Center(w.Bounds));await feed.Ready(default);
                    var labels=await feed.Words(w.Bounds,false);
                    if(name=="Telegram")Note("lines "+string.Join(" ",labels.Where(l=>l.At.X-w.Bounds.Left<365).Select(t=>$"{(int)(t.At.X-w.Bounds.Left)},{(int)(t.At.Y-w.Bounds.Top)}:{t.Text.Length}")));
                    Note("ocr count="+labels.Count+" dialect="+string.Join(",",Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Select(l=>l.LanguageTag))+" "+string.Join(",",labels.Where(t=>Regex.IsMatch(t.Text,@"^(поиск|search|найти или начать беседу|войти|найти|друзья|главная|личные сообщения|direct messages|sign in|войти по номеру телефона)$",RegexOptions.IgnoreCase)).Select(t=>t.Text+" at "+(t.At-w.Bounds.TopLeft))));
                }
            }catch(Exception e){Note(e.GetType().Name);}
        }
    }
    static async Task CheckFiles()
    {
        string root=Paths.Data("fs-"+Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        var ptr=new SkyPointer();var a=new Agent(new Settings(),ptr){FileSandbox=root};
        try
        {
            var bots=WorkspaceFiles.Find("бот","folder",WorkspaceFiles.Desktop,null,null,default);
            Note("Desktop / бот matches "+bots.Length);
            var requests=new[]{"создай папку Ромашка","переименуй папку Ромашка в Тюльпан","создай папку Сад","скопируй папку Тюльпан в папку Сад","создай файл Идея","перемести файл Идея.txt в папку Сад","удали папку Тюльпан"};
            foreach(string req in requests)
            {
                Note(req+" → "+(await a.Request(req,default)).Split('\n')[0]);
                if(req.StartsWith("скоп"))Require(Directory.Exists(Path.Combine(root,"Сад","Тюльпан")),"copied");
                if(req.StartsWith("перем"))Require(File.Exists(Path.Combine(root,"Сад","Идея.txt")),"moved");
            }
            if(Directory.Exists(Path.Combine(root,"Тюльпан")))Note(await a.Request("первую",default));
            Require((await a.Request("что в папке Сад",default)).Contains("Идея.txt"),"inspect by spoken folder");
            Note(await a.Request("заархивируй папку Сад",default));
            using var archive=System.IO.Compression.ZipFile.OpenRead(Path.Combine(root,"Сад.zip"));
            Require(archive.Entries.Any(e=>e.FullName=="Сад/Идея.txt"),"zip contains moved file");
            Note(await a.Request("создай ярлык для папки Сад",default));
            Require(File.Exists(Path.Combine(root,"Сад.lnk")),"real shortcut");
            Require(!Directory.Exists(Path.Combine(root,"Тюльпан"))&&Directory.Exists(Path.Combine(root,"Сад","Тюльпан")),"recycled only one copy");
        }finally{ptr.Close();}
    }
    static async Task CheckDevices()
    {
        Note(Device.Sound(new("volume",Query:true)));Note(await Device.Brightness(new("brightness",Query:true),Win.Mouse,default));
        foreach(var (phrase,kind) in new[]{("Сделай звук потише","volume"),("прибавь яркость на двадцать пять процентов","brightness"),("выключи монитор","off"),("включи экран","on"),("звук на 23%","volume"),("убери звук","mute"),("верни звук","unmute"),("выключи комп","shutdown"),("введи компьютер в спящий режим","sleep"),("напиши маме выключи компьютер",""),("не выключай компьютер",""),("что будет если выключить пк",""),("напиши мне как включить монитор","")})
            Require((Device.Parse(phrase)?.Kind??"")==kind,phrase);
        Require(Device.TargetLevel(20,Device.Parse("прибавь яркость на двадцать пять процентов")!)==45,"relative numeric value");
        var p=new SkyPointer();
        try{
            var agent=new Agent(new Settings{Mode=WorkMode.Preview},p);
            Note(await agent.Request("Скай, выключи компьютер",default));
            using var cancel=new CancellationTokenSource(160);
            var active=new Agent(new Settings(),p);
            bool stopped=false;
            try{await active.Request("отправь комп в сон",cancel.Token);}catch(OperationCanceledException){stopped=true;}
            Require(stopped,"power request cancelled before OS call");
        }finally{p.Close();}
    }
    static async Task TestWindows()
    {
        var ptr=new SkyPointer();
        using var target=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-window"){UseShellExecute=false})!;
        try
        {
            var a=new Agent(new Settings(),ptr);
            Target? window=null;
            await Agent.WaitUntil(()=>(window=Win.Windows().FirstOrDefault(w=>w.Pid==target.Id))!=null,default,3200);
            Require(Agent.NameKey("окно телеги")=="telegram"&&Agent.NameKey("окошко дискорда")=="discord","app inflections");
            a.Selected=window;
            Note(await a.Request("сверни это окно",default));Require(Win.IsIconic(window!.Hwnd),"minimized");
            Note(await a.Request("разверни окно",default));Require(!Win.IsIconic(window.Hwnd),"maximized");
            a.Selected=null;a.LastWindow=null;
            Note(await a.Request("можешь закрыть окно sky ui test",default));Require(!window.Alive,"named window closed without relying on selection");
        }
        finally{ptr.Close();if(!target.HasExited)target.CloseMainWindow();}
    }
    static async Task BrowserCheck()
    {
        var ptr=new SkyPointer();
        string edge=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Microsoft\Edge\Application\msedge.exe");
        string profile=Paths.Data("browser-fixture");
        string stamp=Guid.NewGuid().ToString("N")[..6];
        string A="Лотос "+stamp,B="Океан "+stamp;
        string Page(string t){
            string path=Paths.Data(t+".html");File.WriteAllText(path,$"<!DOCTYPE html><meta charset=utf-8><title>{t}</title><h1>{t}</h1>");
            return new Uri(path).AbsoluteUri;
        }
        using var proc=Process.Start(new ProcessStartInfo(edge){UseShellExecute=false,ArgumentList={"--no-first-run","--no-default-browser-check","--disable-sync","--disable-background-mode","--user-data-dir="+profile,"--new-window",Page(A),Page(B)}})!;
        var a=new Agent(new Settings(),ptr);
        Target? w=null;
        try{
            await Agent.WaitUntil(()=>(w=Win.Windows().FirstOrDefault(t=>Catalog.Browser(t)&&t.Title.Contains(stamp)))!=null,default,13000);
            if(w==null)throw new Exception("Edge fixture did not appear");
            Win.Activate(w);await Task.Delay(750);
            var tabs=await Task.Run(()=>Agent.Tabs(w));
            Note("Found "+tabs.Count+" tabs, selected "+tabs.Count(t=>t.Selected));
            Require(tabs.Count==2&&tabs.All(t=>t.Name.Contains(stamp)),"isolated browser");
            a.Selected=w;
            string result=await a.Request("закрой вкладку Лотос",default);Note(result);
            var rest=await Task.Run(()=>Agent.Tabs(w));
            Require(rest.Count==1&&!rest.Any(t=>t.Name.Contains(A))&&rest[0].Name.Contains(B),"closed named tab only");
            Note(await a.Request("открой новую вкладку",default));
            Require((await Task.Run(()=>Agent.Tabs(w))).Count==2,"opened new tab");
            Note(await a.Request("закрой остальные вкладки браузера",default));
            Require((await Task.Run(()=>Agent.Tabs(w))).Count==1,"left active tab");
        }
        finally
        {
            a.CloseFeed();ptr.Close();
            if(w!=null&&w.Alive&&w.Pid==proc.Id)Win.PostMessageW(w.Hwnd,16,0,0);
        }
    }
}
