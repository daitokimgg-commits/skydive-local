namespace Skydive;
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Length==1&&args[0]=="--test-fields")return Diagnostics.TestFields();
        if (args.Length==1 && args[0]=="--test-icons")return Diagnostics.IconWindow();
        if (args.Length==1 && args[0]=="--test-chat")return Diagnostics.ChatWindow();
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
        Paths.Trial=args.Contains("--trial")||File.Exists(Path.Combine(AppContext.BaseDirectory,"trial.flag"));
        if(Paths.Trial)Paths.Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyTrial","3.3.0");
        string suffix=Paths.Trial?".Trial.33":".v2";
        Directory.CreateDirectory(Paths.Home);
        if(args.Contains("--prepare-media"))return MediaTools.Setup();
        if(args.Contains("--prepare-art"))return ModelSetup.Run(true);
        if(args.Contains("--prepare-models"))return ModelSetup.Run();
        var ui=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
        using var owner=new Mutex(true,@"Local\Skydive.Local"+suffix,out bool primary);
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Skydive.Show"+suffix);
        using var close=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Skydive.Exit"+suffix);
        if(args.Contains("--exit"))
        {
            if(!primary){close.Set();try{if(owner.WaitOne(9000))owner.ReleaseMutex();}catch(AbandonedMutexException){}}
            return 0;
        }
        if(!primary){show.Set();return 0;}
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{if(e.ExceptionObject is Exception ex)Paths.Log("fatal",ex);};
        try
        {
            using var sky=new Controller();
            ui.DispatcherUnhandledException+=(_,e)=>{Paths.Log("UI",e.Exception);e.Handled=true;sky.ReportError(e.Exception);};
            var request=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>ui.Dispatcher.InvokeAsync(()=>sky.Open("home")),null,-1,false);
            var exit=ThreadPool.RegisterWaitForSingleObject(close,(_,_)=>ui.Dispatcher.InvokeAsync(sky.Quit),null,-1,false);
            sky.Boot(args.Contains("--settings")?"settings":args.Contains("--voice")?"voice":Paths.Trial?"home":null);
            int result=ui.Run();
            request.Unregister(null);exit.Unregister(null);
            return result;
        }
        catch(Exception ex)
        {
            Paths.Log("boot",ex);
            System.Windows.MessageBox.Show("Skydive не запустился. "+ex.GetBaseException().Message,"Skydive Local");
            return 1;
        }
    }
}
