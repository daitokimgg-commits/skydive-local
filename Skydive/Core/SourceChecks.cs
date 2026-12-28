using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

namespace Skydive;

internal static partial class Diagnostics
{
    sealed class ExampleSource(Func<int,HttpResponseMessage> respond):HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var response=respond(++Calls);response.RequestMessage=req;return Task.FromResult(response);
        }
    }

    static async Task CheckSources()
    {
        foreach(var ip in new[]{"127.0.0.1","0.0.0.0","10.3.2.1","192.168.10.2","100.64.5.1","172.23.1.1","169.254.1.1",
            "198.18.0.1","224.10.10.10","::","::1","fc00::1","fe80::a","::ffff:10.1.2.3","2001:db8::1","2002::1"})
            Require(!NetworkPolicy.Routable(IPAddress.Parse(ip)),"non-public address excluded "+ip);
        Require(NetworkPolicy.Routable(IPAddress.Parse("8.8.8.8"))&&NetworkPolicy.Routable(IPAddress.Parse("2606:4700:4700::1111")),"public IPv4 and IPv6");
        Require(!NetworkPolicy.PublicUrl(NetworkPolicy.Ollama.AbsoluteUri)&&NetworkPolicy.Ollama.IsLoopback&&NetworkPolicy.Ollama.Port==11434,"separate local model origin");
        foreach(var url in new[]{"http://example.org","file:///c:/x","https://127.0.0.1","https://[::1]","https://x.local.","https://x.internal","https://x.home","https://example.org:8080","https://a@example.org/"})
            Require(!NetworkPolicy.PublicUrl(url),"unsupported location");
        Require(NetworkPolicy.DownloadType("a.pdf","application/pdf")&&!NetworkPolicy.DownloadType("a.pdf","text/html")&&
            !NetworkPolicy.DownloadType("a.jpg","application/x-msdownload")&&!NetworkPolicy.TextType("image/jpeg"),"response types");
        HttpResponseMessage Redirect(string link)=>new(HttpStatusCode.Redirect){Headers={Location=new Uri(link,UriKind.RelativeOrAbsolute)}};
        foreach(string destination in new[]{"https://host.local","http://example.org/start","/start"})
        {
            var mock=new ExampleSource(_=>Redirect(destination));
            using var client=new HttpClient(new NetworkPolicy.CheckedGet(mock,3));
            bool blocked=false;
            try{using var response=await client.GetAsync("https://example.org/start");}catch(HttpRequestException){blocked=true;}
            Require(blocked&&mock.Calls==1,"redirect blocked before next request");
        }
        foreach(int status in new[]{401,403,429,500,503})
        {
            var mock=new ExampleSource(n=>n==1?Redirect("/go"):new((HttpStatusCode)status));
            using var client=new HttpClient(new NetworkPolicy.CheckedGet(mock,3));
            using var response=await client.GetAsync("https://example.org/start");
            Require((int)response.StatusCode==status&&mock.Calls==2,"no retry "+status);
        }
        var slow=new ExampleSource(_=>new(HttpStatusCode.OK));
        using(var client=new HttpClient(new NetworkPolicy.CheckedGet(slow,3))){
            bool cancelled=false;
            try{await client.GetAsync("https://example.org",new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
            Require(cancelled&&slow.Calls==0,"network cancellation before dispatch");
        }

        new Settings{WatchButtons=true,ChatAlerts=true}.Save();
        var cfg=Settings.Load();
        Require(!cfg.WatchButtons&&!cfg.ChatAlerts&&!cfg.ChatOcr&&!cfg.IndexVisibleChats&&!cfg.AllowVisualFallback,"legacy defaults do not confer consent");
        var p=new SkyPointer();var a=new Agent(cfg,p);
        var studio=new Studio(cfg,a){ShowActivated=false,ShowInTaskbar=false};
        try
        {
            void Toggle(CheckBox box,bool value)
            {
                box.IsChecked=value;
                box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
            Require(!studio.ChatImages.IsEnabled,"OCR opt-in requires contact permission");
            Toggle(studio.VisibleChats,true);Toggle(studio.ChatImages,true);
            Require(Settings.Load() is {IndexVisibleChats:true,ChatOcr:true,WatchButtons:false},"separate persisted consent");
            Toggle(studio.VisibleChats,false);
            Require(!cfg.ChatOcr&&!studio.ChatImages.IsEnabled,"OCR revoked with parent");
            Toggle(studio.ButtonWatch,true);Toggle(studio.WindowCommands,false);
            Require(!cfg.WatchButtons&&a.Surface==null&&!Settings.Load().AllowDesktopCommands,"revoke and drop cache");
            Require((await a.Request("введи номер карты 0000 0000 0000 0000",default)).Contains("браузера"),"card data never enters pipeline");
            Require(!File.Exists(Paths.Data("payment.sky")),"no payment record created");
            using var hooks=new DesktopEvents();
            Require(hooks.Native,"WinEvent registration");
            hooks.Track(0,true);
            for(int i=0;i<80&&!hooks.Uia;i++)await Task.Delay(30);
            Require(hooks.Uia,"UIA registration on MTA");
            hooks.Track(0,false);
            for(int i=0;i<80&&hooks.Uia;i++)await Task.Delay(30);
            Require(!hooks.Uia,"UIA unsubscribed after revoke");
            hooks.Dirty();hooks.Dirty();
            long now=Environment.TickCount64+400;
            Require(hooks.Due(now,out var changed)&&changed&&!hooks.Due(now+100,out _)&&hooks.Due(now+3700,out _),"event coalescing and slow fallback");
        }
        finally{studio.ClosingNow=true;studio.Close();p.Close();}
    }
}
