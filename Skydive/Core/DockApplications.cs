using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Skydive.DockVisuals;

namespace Skydive;

internal sealed partial class SkyDock
{
    readonly CancellationTokenSource lifetime=new();
    readonly HashSet<string> launching=new(StringComparer.OrdinalIgnoreCase);
    int activation;
    async void SelectWindow(Target target,bool minimize=false)
    {
        if(preview||disposed)return;
        ++activation;
        bool collapse=minimize&&target.Hwnd==Win.GetForegroundWindow()&&!Win.IsIconic(target.Hwnd);
        if(collapse)Fly(target,true);
        CloseMenu();
        try{
            if(!await DockInventory.Activate(target,minimize,lifetime.Token)&&!disposed)
                sky.Island.Toast(target.Alive?"Windows не вывела окно на передний план":"Окно уже закрыто");
            else if(!collapse&&!disposed&&target.Alive)Fly(target,false);
        }catch(Exception e){Paths.Log("dock-focus",e);}
        nextScan=0;
    }
    static int RunShortcut(AppEntry app)
    {
        if(PlayerClient.IsPlayer(app.Key))app=PlayerClient.ActivePlayer()??app;
        var path=app.Launch;
        if(!app.CanRun||app.Source==SourceKind.Running||string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException();
        var spec=path.StartsWith(@"shell:AppsFolder\",StringComparison.OrdinalIgnoreCase)?
            new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
                UseShellExecute=false,ArgumentList={path}}:new ProcessStartInfo(path){UseShellExecute=true};
        if(spec.UseShellExecute&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&Path.IsPathFullyQualified(path)&&File.Exists(path)){
            spec.WorkingDirectory=Path.GetDirectoryName(path)??"";
        }
        using var process=Process.Start(spec);
        return process?.Id??0;
    }
    async void Launch(AppEntry app,bool another=false,FrameworkElement? mark=null)
    {
        if(preview||disposed||!launching.Add(app.Key))return;
        int ticket=++activation;
        var cancel=lifetime.Token;
        Lift(app,mark);
        CloseMenu();
        try{
            var before=await Task.Run(DockInventory.Windows);
            if(cancel.IsCancellationRequested)return;
            var open=before.Where(w=>DockInventory.Matches(app,w)).ToArray();
            if(!another&&open.Length>0&&app.Key!="youtube"){
                if(ticket==activation&&await DockInventory.Activate(open[0],false,cancel))Fly(open[0],false,app);return;
            }
            if(app.Source==SourceKind.Running||string.IsNullOrEmpty(app.Launch)){
                sky.Island.Toast("Окно закрыто. Открой приложение из списка Sky.");return;
            }
            nint origin=Win.GetForegroundWindow();
            int pid=await Win.Sta(()=>RunShortcut(app));
            bool isWeb=app.Launch.StartsWith("https://",StringComparison.OrdinalIgnoreCase);
            foreach(int delay in new[]{90,140,230,340,500,700,1000,1200}){
                await Task.Delay(delay,cancel);
                if(ticket!=activation)return;
                var windows=await Task.Run(DockInventory.Windows,cancel);
                if(ticket!=activation||cancel.IsCancellationRequested)return;
                nint current=Win.GetForegroundWindow();
                var picked=windows.FirstOrDefault(w=>(!another||open.All(x=>x.Hwnd!=w.Hwnd))&&
                    (DockInventory.Matches(app,w)||pid>0&&w.Pid==pid&&w.Exe!="explorer"||
                     isWeb&&w.Hwnd==current&&Catalog.Browser(w)));
                if(picked!=null){
                    if(current==origin||current==0||Win.Pid(current)==Environment.ProcessId||current==picked.Hwnd)
                        if(await DockInventory.Activate(picked,false,cancel)&&ticket==activation)Fly(picked,false,app);
                    return;
                }
                if(current!=0&&origin!=current&&Win.Pid(current)!=Environment.ProcessId)return;
            }
            if(!disposed&&ticket==activation)
                sky.Island.Toast("Запуск передан «"+app.Name+"». Проверь «Окна и фон».");
        }catch(OperationCanceledException){}
        catch(Exception e){Paths.Log("dock-launch",e);if(!disposed)sky.Island.Toast("Не удалось открыть «"+app.Name+"»");}
        finally{launching.Remove(app.Key);nextScan=0;}
    }

    DockPanel WindowRow(Target target,Action? refresh=null)
    {
        var row=new DockPanel{Margin=new(0,2,0,2)};
        var close=Tool("Закрыть окно · "+target.Title,"\uE711",()=>{},32);
        var title=MenuRow(target.Title,"",()=>SelectWindow(target),Icon(ForWindow(target),30));
        bool needsAdmin=false;
        async void CloseOne(){
            if(preview||disposed||!close.IsEnabled)return;
            if(needsAdmin){
                close.IsEnabled=false;CloseMenu(false);
                var result=await CloseWindow.Ask(target);
                if(!disposed){sky.Island.Toast(result);nextScan=0;}
                return;
            }
            if(!CloseWindow.Try(target,out bool denied)){
                if(denied){
                    needsAdmin=true;
                    close.Content=Row(Glyph("\uE72E",15),Text("  С правами",12,true));
                    close.Width=123;
                    close.ToolTip="Подтвердить в Windows закрытие только этого окна";
                    System.Windows.Automation.AutomationProperties.SetName(close,"Запросить права для закрытия "+target.Title);
                    sky.Island.Toast("Windows требует подтверждения. Нажми «С правами».");
                }else{sky.Island.Toast("Окно изменилось или закрытие недоступно");refresh?.Invoke();}
                return;
            }
            Fly(target,true);close.IsEnabled=false;nextScan=0;
            if(refresh==null){CloseMenu(false);return;}
            await Task.Delay(350);
            if(!disposed&&row.IsLoaded){close.IsEnabled=true;refresh();}
        }
        close.Click+=(_,_)=>CloseOne();
        title.PreviewMouseDown+=(_,e)=>{if(!needsAdmin&&e.ChangedButton==MouseButton.Middle){e.Handled=true;CloseOne();}};
        DockPanel.SetDock(close,Dock.Right);row.Children.Add(close);row.Children.Add(title);
        return row;
    }
    readonly List<Target> minimizedByDock=[];
    bool switchingDesktop;
    async void ToggleDesktop()
    {
        if(disposed||preview||switchingDesktop)return;
        ++activation;
        switchingDesktop=true;
        CloseMenu(false);
        try{
            if(minimizedByDock.Count>0){
                foreach(var window in minimizedByDock.AsEnumerable().Reverse()){
                    if(DockInventory.Closable(window)&&Win.IsIconic(window.Hwnd))Win.ShowWindowAsync(window.Hwnd,9);
                }
                minimizedByDock.Clear();
                return;
            }
            var candidates=await Task.Run(DockInventory.Windows);
            if(disposed||prefs.SessionPaused)return;
            foreach(var window in candidates){
                if(!Win.IsIconic(window.Hwnd)&&DockInventory.Closable(window)&&Win.ShowWindowAsync(window.Hwnd,6))
                    minimizedByDock.Add(window);
            }
        }catch(Exception e){Paths.Log("dock-desktop",e);}
        finally{switchingDesktop=false;nextScan=0;}
    }
    internal DockPanel WindowList(CancellationToken cancel,bool onlyBackground=false)
    {
        var body=new DockPanel{Margin=new(18,18,18,15)};
        var list=new StackPanel();
        var status=Text("Проверяю приложения…",12,false,true);status.TextWrapping=TextWrapping.Wrap;
        var scroll=Scroll(list);
        bool busy=false,readFailed=false;
        var filter=Text(onlyBackground?"К окнам":"В фоне",12,true);
        var switcher=Key("Показать фоновые приложения",filter,()=>{},94,32,true);
        var refresh=Tool("Обновить список","\uE72C",()=>{},32);
        var desktop=Tool(minimizedByDock.Count>0?"Вернуть окна":"Показать рабочий стол","\uE7F4",ToggleDesktop,32);
        var head=Header(onlyBackground?"В фоне":"Окна",switcher,desktop,refresh,Tool("Закрыть меню","\uE711",()=>CloseMenu(),32));
        body.Children.Add(head);
        DockPanel.SetDock(status,Dock.Bottom);status.Margin=new(6,7,6,0);body.Children.Add(status);body.Children.Add(scroll);
        List<ParkedApp> background=Parked;
        List<Target> windows=Running;
        void Section(string name,int count){
            var header=Text(name+"   "+count,12,true,true);
            header.Margin=new(6,10,0,4);list.Children.Add(header);
        }
        void Render(){
            status.Text=readFailed?"Не удалось обновить весь список.":onlyBackground?"Открыть программу или запросить закрытие кнопкой ×":"Выбери окно или нажми × для закрытия.";
            list.Children.Clear();
            if(!onlyBackground){
                if(windows.Count==0)list.Children.Add(Text("Нет открытых окон",13,false,true));
                foreach(var group in windows.GroupBy(w=>Win.IsIconic(w.Hwnd)).OrderBy(x=>x.Key)){
                    Section(group.Key?"Свёрнуты":"Открыты",group.Count());
                    foreach(var window in group)list.Children.Add(WindowRow(window,Reload));
                }
                return;
            }
            Section("Приложения",background.Count);
            if(background.Count==0){
                var empty=Text(busy?"Проверяю…":"Нет фоновых приложений из каталога",13,false,true);
                empty.Margin=new(6,7,0,4);list.Children.Add(empty);
            }
            foreach(var entry in background)list.Children.Add(ParkedRow(entry,Reload,status,cancel));
        }
        async void Reload(){
            if(busy||cancel.IsCancellationRequested)return;
            busy=true;readFailed=false;refresh.IsEnabled=false;
            try{
                var installed=All;
                var data=await Task.Run(()=>{
                    var found=DockInventory.Windows();
                    return (found,DockInventory.BackgroundApps(installed,found,cancel));
                },cancel);
                if(cancel.IsCancellationRequested||disposed)return;
                (windows,background)=data;Parked=background;AcceptWindows(windows);
            }catch(OperationCanceledException){}
            catch(Exception e){Paths.Log("dock-tasks",e);readFailed=true;}
            finally{busy=false;refresh.IsEnabled=true;if(!cancel.IsCancellationRequested)Render();}
        }
        switcher.Click+=(_,_)=>{
            onlyBackground=!onlyBackground;filter.Text=onlyBackground?"К окнам":"В фоне";
            head.Children.OfType<TextBlock>().First().Text=onlyBackground?"В фоне":"Окна";
            Render();scroll.ScrollToTop();
        };
        refresh.Click+=(_,_)=>Reload();
        if(preview||background.Count!=0||windows.Count!=0)Render();
        if(!preview)Reload();
        return body;
    }
    FrameworkElement ParkedRow(ParkedApp entry,Action refresh,TextBlock status,CancellationToken cancel)
    {
        var outer=new StackPanel();
        var row=new DockPanel{Margin=new(0,2,0,2)};
        string name=entry.App.Name;
        void Confirm(){
            if(disposed||preview||cancel.IsCancellationRequested)return;
            var question=Text("Завершить «"+name+"»? Несохранённые данные могут пропасть.",13,true);
            question.TextWrapping=TextWrapping.Wrap;question.Margin=new(6,6,6,8);
            var actions=Row(Key("Отмена",Text("Отмена",13,true),()=>{outer.Children.Clear();outer.Children.Add(row);},104,34,true),
                Key("Завершить "+name,Text("Завершить",13,true),async ()=>{
                    if(cancel.IsCancellationRequested||disposed||!outer.IsEnabled)return;
                    outer.IsEnabled=false;
                    bool done=await Task.Run(()=>!cancel.IsCancellationRequested&&DockInventory.CloseParked(entry,true));
                    if(cancel.IsCancellationRequested)return;
                    if(done)refresh();
                    else{status.Text="Приложение изменилось или уже открылось. Обнови список.";outer.IsEnabled=true;}
                },132,34,true));
            outer.Children.Clear();outer.Children.Add(question);outer.Children.Add(actions);
        }
        var close=Tool("Закрыть фоновое приложение · "+name,"\uE711",async ()=>{
            if(preview||cancel.IsCancellationRequested)return;
            if(entry.Window==0){Confirm();return;}
            if(!DockInventory.CloseParked(entry,false)){Confirm();return;}
            await Task.Delay(600);
            if(cancel.IsCancellationRequested)return;
            try{
                using var process=Process.GetProcessById(entry.Pid);
                if(DockInventory.SameProcess(entry,process)){Confirm();return;}
            }catch{}
            refresh();
        },32);
        DockPanel.SetDock(close,Dock.Right);row.Children.Add(close);
        row.Children.Add(MenuRow(name,"",()=>Launch(entry.App),Icon(entry.App,30)));
        outer.Children.Add(row);return outer;
    }
    DockPanel Notices()
    {
        var body=new DockPanel{Margin=new(20)};
        body.Children.Add(Header("Уведомления Sky",Tool("Настройки","\uE713",()=>{CloseMenu(false);sky.Open("settings");},34),
            Tool("Закрыть","\uE711",()=>CloseMenu(),34)));
        var list=new StackPanel();
        var entries=sky.DockNotices();
        if(entries.Length==0){
            var note=Text(prefs.ChatAlerts?"За последний час новых сообщений нет":"Включи сообщения в настройках Sky",14,false,true);
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new(6,11,6,6);list.Children.Add(note);
        }
        foreach(var item in entries){
            var title=prefs.PrivateAlerts?item.App+" · Новое сообщение":item.Title+"  ·  "+item.Body;
            list.Children.Add(MenuRow(title,"\uE715",()=>{CloseMenu(false);sky.FromDock(item);}));
        }
        body.Children.Add(Scroll(list));return body;
    }
}
