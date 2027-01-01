namespace Skydive;

internal static partial class Diagnostics
{
    static async Task LinkFixture()
    {
        if(!File.Exists(Paths.Data("disposable.flag")))throw new InvalidOperationException("Temporary profile required");
        LinkHost.UseTestRegistration();
        var p=new SkyPointer();
        var cfg=new Settings{Listen=false,Warm=false,Mode=WorkMode.Background};
        var a=new Agent(cfg,p);a.Model.DiagnosticCpuOnly=true;
        bool registered=false;
        try{
            if(!LinkHost.Registered){
                LinkHost.Register();registered=true;
            }
            Require(LinkHost.Registered,"host registration and stable ID");
            a.Link.Start();
            File.WriteAllText(Paths.Data("ready"),"1");
            var until=Environment.TickCount64+360000;
            while(Environment.TickCount64<until)
            {
                if(File.Exists(Paths.Data("stop")))break;
                string file=Paths.Data("ask.json");
                if(!File.Exists(file)){await Task.Delay(45);continue;}
                var text=await File.ReadAllTextAsync(file);File.Delete(file);
                using var msg=JsonDocument.Parse(text);
                string op=msg.RootElement.GetProperty("op").GetString()!;
                object value;
                using var timeout=new CancellationTokenSource(65000);
                switch(op){
                    case "status":value=new{online=a.Link.Online,status=a.Link.Status};break;
                    case "suspend":a.Link.Suspend(true);value=new{ok=true};break;
                    case "resume":a.Link.Suspend(false);value=new{ok=true};break;
                    case "ping":value=await a.Link.Ask(new{op="ping"},timeout.Token);break;
                    case "speak":
                        string request=msg.RootElement.GetProperty("line").GetString()!;
                        if(BrowserCall.Parse(request)==null)throw new InvalidDataException("Not a browser command");
                        var reply=await a.Request(request,timeout.Token);
                        value=new{ok=a.LastStep?.Success==true,reply,check=a.LastStep?.Evidence.Check};
                        break;
                    case "scan":value=await a.Link.Ask(new{op="scan",mode="links"},timeout.Token);break;
                    default:throw new InvalidDataException();
                }
                Paths.SaveBytes("answer.json",JsonSerializer.SerializeToUtf8Bytes(value,LinkBridge.Json));
            }
        }finally{
            a.Link.Dispose();a.Project.Dispose();a.Media.Dispose();p.Close();
            if(registered)LinkHost.Unregister();
        }
    }
}
