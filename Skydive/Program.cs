namespace Skydive;
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try{return Run(args);}
        catch(Exception ex){
            Paths.Log("entry",ex);
            if(args.Length==0||args.Contains("--safe")||args.Contains("--installed"))
                StartupCheck.Failure(ex);
            return 1;
        }
    }
    static int Run(string[] args)
    {
        if(args.Any(x=>x.StartsWith("chrome-extension:",StringComparison.OrdinalIgnoreCase)))return LinkHost.Run(args);
        if(args.Length>0&&args[0]=="--close-one-window")return CloseWindow.Approved(args);
        if(args.Length==3&&args[0]=="--dock-parent")
            return File.Exists(Path.Combine(AppContext.BaseDirectory,"trial.flag"))?2:TaskbarLease.Watch(args[1],args[2]);
        if(args.Length==1&&args[0]=="--test-fields")return Diagnostics.TestFields();
        if (args.Length==1 && args[0]=="--test-icons")return Diagnostics.IconWindow();
        if (args.Length==1 && args[0]=="--test-chat")return Diagnostics.ChatWindow();
        if(args.Length==1&&args[0]=="--test-window-isolated")return Diagnostics.IsolatedDockDesktop()?Diagnostics.TestWindow():2;
        if (args.Length==1 && args[0]=="--test-window")return Diagnostics.TestWindow();
        if (args.Length >= 3 && args[0] == "--test")
        {
            Paths.Models = Path.GetFullPath(args[1]);
            Paths.Home = Path.GetFullPath(args[2]);
            Environment.CurrentDirectory=AppContext.BaseDirectory;
            Directory.CreateDirectory(Paths.Home);
            return Diagnostics.Run(args.Skip(3).ToArray());
        }
        Environment.CurrentDirectory=AppContext.BaseDirectory;
        if(args.Length==1&&args[0]=="--check-install")return StartupCheck.Check();
        Paths.Recovery=args.Length==1&&args[0]=="--safe";
        if(Paths.Recovery)
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        Paths.Trial=args.Contains("--trial")||File.Exists(Path.Combine(AppContext.BaseDirectory,"trial.flag"));
        if(Paths.Trial)Paths.Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyTrial","3.5.10");
        string suffix=Paths.Trial?".Trial.3510":".v2";
        Directory.CreateDirectory(Paths.Home);
        if(args.Length==1&&args[0] is "--enable-sky-link" or "--disable-sky-link" or "--check-sky-link"){
            try{
                if(args[0]=="--enable-sky-link")LinkHost.Register();
                if(args[0]=="--disable-sky-link")LinkHost.Unregister();
                return LinkHost.Registered==(args[0]!="--disable-sky-link")?0:4;
            }catch{return 3;}
        }
        if(args.Contains("--prepare-media"))return MediaTools.Setup();
        if(args.Contains("--prepare-art"))return ModelSetup.Run(true);
        if(args.Contains("--prepare-models"))return ModelSetup.Run();
        if(Paths.Trial&&args.Contains("--link-browser")){
            var browser=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","Browser","chrome.exe"));
            if(File.Exists(browser)&&LinkHost.Registered){
                var spec=new ProcessStartInfo(browser){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(browser)!};
                spec.ArgumentList.Add("--user-data-dir="+Paths.Data("BrowserProfile"));
                spec.ArgumentList.Add("--load-extension="+LinkHost.Extension);
                spec.ArgumentList.Add("--no-first-run");spec.ArgumentList.Add("--no-default-browser-check");
                spec.ArgumentList.Add("chrome://newtab/");
                try{Process.Start(spec)?.Dispose();}catch(Exception e){Paths.Log("link-browser",e);}
            }
        }
        var ui=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
        using var owner=new Mutex(true,@"Local\Skydive.Local"+suffix,out bool primary);
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Skydive.Show"+suffix);
        using var settings=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Skydive.Settings"+suffix);
        using var close=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Skydive.Exit"+suffix);
        if(args.Contains("--exit"))
        {
            if(!primary){close.Set();try{if(!owner.WaitOne(15000))return 5;owner.ReleaseMutex();}catch(AbandonedMutexException){}}
            return 0;
        }
        if(!primary){
            if(!args.Contains("--startup"))(args.Contains("--settings")?settings:show).Set();
            if(Paths.Recovery)System.Windows.MessageBox.Show("Sky уже запущен. Для диагностики закрой Sky через меню острова и снова открой этот ярлык.","Sky");
            return 0;
        }
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{if(e.ExceptionObject is Exception ex)Paths.Log("fatal",ex);};
        try
        {
            // Boot starts asynchronous catalog and dock work before Application.Run establishes the dispatcher context.
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(ui.Dispatcher));
            using var sky=new Controller();
            if(args.Contains("--replace-taskbar")&&!Paths.Trial){
                sky.Settings.DockEnabled=sky.Settings.DockReplacesBar=true;
                sky.Studio.DockSwitch.IsChecked=sky.Studio.ReplaceBar.IsChecked=true;
                sky.Studio.ReplaceBar.IsEnabled=sky.Studio.DockZoom.IsEnabled=sky.Studio.DockHide.IsEnabled=true;
                sky.Settings.Save();
            }
            ui.DispatcherUnhandledException+=(_,e)=>{Paths.Log("UI",e.Exception);e.Handled=true;sky.ReportError(e.Exception);};
            var request=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>ui.Dispatcher.InvokeAsync(()=>sky.Open("home")),null,-1,false);
            var configure=ThreadPool.RegisterWaitForSingleObject(settings,(_,_)=>ui.Dispatcher.InvokeAsync(sky.OpenLinkSettings),null,-1,false);
            var exit=ThreadPool.RegisterWaitForSingleObject(close,(_,_)=>ui.Dispatcher.InvokeAsync(sky.Quit),null,-1,false);
            sky.Boot(args.Contains("--startup")||args.Contains("--settings")?null:args.Contains("--voice")?"voice":"home");
            if(args.Contains("--settings"))sky.OpenLinkSettings();
            if(Paths.Recovery){
                sky.Studio.Title="Sky · Диагностика";
                sky.Studio.Foot.Text="Диагностика · без ускорения, микрофона и панели. Настройки сохранены.";
            }
            int result=ui.Run();
            request.Unregister(null);configure.Unregister(null);exit.Unregister(null);
            return result;
        }
        catch(Exception ex)
        {
            Paths.Log("boot",ex);
            if(!args.Contains("--startup"))StartupCheck.Failure(ex);
            return 1;
        }
    }
}
