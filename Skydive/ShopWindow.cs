using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;

namespace Skydive;
internal sealed record ShopItem(string url,string title,decimal price,bool inCart,bool canAdd,bool conditional=false,string seller="",decimal sellerRating=0,int sellerVotes=0,decimal itemRating=0,int itemVotes=0,bool verifiedSeller=false,string legal="",string arrival="");
internal sealed class ShopReply
{
    public bool ok{get;set;}
    public bool clicked{get;set;}
    public string error{get;set;}="";
    public double x{get;set;}
    public double y{get;set;}
    public double dpr{get;set;}=1;
    public string sig{get;set;}="";
    public bool inCart{get;set;}
    public int count{get;set;}
    public int conflict{get;set;}
    public decimal total{get;set;}
    public string seller{get;set;}="";
    public decimal sellerRating{get;set;}
    public int sellerVotes{get;set;}
    public decimal itemRating{get;set;}
    public int itemVotes{get;set;}
    public bool verifiedSeller{get;set;}
    public string legal{get;set;}="";
    public string action{get;set;}="";
    public string[] goods{get;set;}=[];
    public ShopItem[] items{get;set;}=[];
}
internal sealed class ShopWindow:Window
{
    internal readonly WebView2 View=new();
    internal readonly LiquidGlass Optic=new(){Corner=16,IsHitTestVisible=false};
    readonly TextBlock domain=new(){FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,9,0)};
    readonly TextBlock status=new(){Foreground=new SolidColorBrush(Color.FromRgb(178,219,240)),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    internal readonly ShopSite Site;
    internal bool Dead{get;private set;}
    internal int Revision{get;private set;}
    internal string Location=>Dead?"":View.CoreWebView2?.Source??"";
    internal bool CertificateIssue{get;private set;}
    internal bool ProtectedNavigation=>!Dead&&!CertificateIssue&&View.CoreWebView2!=null&&View.CoreWebView2.Settings.IsReputationCheckingRequired;
    internal bool IsCurrent=>!Dead&&!CertificateIssue&&IsVisible&&Site.Owns(Location);
    internal bool Front=>IsCurrent&&Win.GetForegroundWindow()==new WindowInteropHelper(this).Handle;
    static readonly Lazy<string> script=new(()=>{
        using var s=typeof(ShopWindow).Assembly.GetManifestResourceStream("Skydive.ShopPage.js")!;
        using var r=new StreamReader(s);return r.ReadToEnd();
    });
    readonly string? fixture;
    internal ShopWindow(ShopSite site,string? fixtureFolder=null)
    {
        Site=site;fixture=fixtureFolder;
        if(fixtureFolder!=null&&site.Host!="sky-store.test")throw new InvalidOperationException("Недопустимый тестовый домен.");
        Title="Skydive   ·   "+site.Name;FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
        Width=Math.Min(1230,SystemParameters.WorkArea.Width-36);Height=Math.Min(850,SystemParameters.WorkArea.Height-42);WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=new LinearGradientBrush(Color.FromRgb(31,53,78),Color.FromRgb(24,25,48),23);
        var root=new DockPanel();var top=new DockPanel{Height=57,Margin=new Thickness(17,0,17,0)};DockPanel.SetDock(top,Dock.Top);
        var back=GlassSheet.Button("‹",false);back.FontSize=22;back.Width=42;back.Click+=(_,_)=>{if(View.CanGoBack)View.GoBack();};
        var reload=GlassSheet.Button("↻",false);reload.FontSize=19;reload.Width=42;reload.Margin=new Thickness(6,0,0,0);reload.Click+=(_,_)=>View.Reload();
        top.Children.Add(back);top.Children.Add(reload);
        if(site.BasketUrl!=""){
            var cart=GlassSheet.Button("Корзина",true);DockPanel.SetDock(cart,Dock.Right);
            cart.Click+=(_,_)=>View.CoreWebView2?.Navigate(site.Root+site.BasketUrl);top.Children.Add(cart);
        }
        top.Children.Add(domain);top.Children.Add(status);var bar=new Grid();bar.Children.Add(Optic);bar.Children.Add(top);DockPanel.SetDock(bar,Dock.Top);
        root.Children.Add(bar);root.Children.Add(View);Content=root;Motion.Attach(this);LocationChanged+=(_,_)=>Optic.Schedule();
        Closed+=(_,_)=>{Dead=true;View.Dispose();};
        View.DefaultBackgroundColor=System.Drawing.Color.FromArgb(245,248,255);
        domain.Text=site.Host;Status("Загружаю страницу…");
    }
    internal void Status(string text)=>status.Text=text;
    bool background;
    internal bool GlassEnabled=true;
    internal void Reveal(){
        if(background){
            background=false;Optic.ActiveGlass=GlassEnabled;ShowInTaskbar=true;ShowActivated=true;
            var r=SystemParameters.WorkArea;Left=r.Left+(r.Width-Width)/2;Top=r.Top+(r.Height-Height)/2;
        }
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
    }
    internal async Task Start(CancellationToken ct,bool passive=false)
    {
        background=passive;if(passive)Optic.ActiveGlass=false;
        if(passive){ShowActivated=false;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.Manual;Left=SystemParameters.VirtualScreenLeft-Width-55;Top=10;}
        Show();if(!passive)Activate();
        var env=await CoreWebView2Environment.CreateAsync(userDataFolder:Paths.Data("SkyWeb")).WaitAsync(ct);
        await View.EnsureCoreWebView2Async(env).WaitAsync(ct);
        var core=View.CoreWebView2;
        core.Settings.IsReputationCheckingRequired=true;
        core.ServerCertificateErrorDetected+=(_,e)=>{e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;CertificateIssue=true;Status("Ошибка сертификата · действия остановлены");};
        core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
        core.Settings.IsPasswordAutosaveEnabled=fixture==null;
        core.Settings.IsGeneralAutofillEnabled=fixture==null;
        core.Settings.AreDevToolsEnabled=false;
        if(fixture!=null)core.SetVirtualHostNameToFolderMapping(Site.Host,fixture,CoreWebView2HostResourceAccessKind.DenyCors);
        core.DownloadStarting+=(_,e)=>e.Cancel=true;
        core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        core.NewWindowRequested+=(_,e)=>{e.Handled=true;if(Site.Owns(e.Uri))core.Navigate(e.Uri);else Status("Переход на другой сайт остановлен");};
        core.NavigationStarting+=(_,e)=>{
            Revision++;
            if(!Site.Owns(e.Uri)){
                e.Cancel=true;Status("Страница вне "+Site.Host+" · открой её в браузере");
            }
        };
        core.SourceChanged+=(_,_)=>{Revision++;domain.Text=Uri.TryCreate(core.Source,UriKind.Absolute,out var address)?address.IdnHost:"";};
        core.NavigationCompleted+=(_,e)=>Status(e.IsSuccess?"":"Не удалось открыть страницу");
    }
    internal async Task Go(string url,CancellationToken ct)
    {
        if(Dead||!Site.Owns(url))throw new InvalidOperationException("Изменился сайт. Остановился.");
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        if(!background)Activate();
        var core=View.CoreWebView2;
        var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(object? _,CoreWebView2NavigationCompletedEventArgs args)=>ready.TrySetResult(args.IsSuccess);
        core.NavigationCompleted+=Complete;
        try{
            core.Navigate(url);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(24),ct);
            if(!IsCurrent)throw new InvalidOperationException("Магазин не открылся. Проверь подключение или выбери другой.");
        }finally{if(!Dead)core.NavigationCompleted-=Complete;}
    }
    internal async Task<ShopReply> Read(string kind,CancellationToken ct,ShopItem? item=null,ShopReply? commit=null,Dictionary<string,string>? profile=null)
    {
        ct.ThrowIfCancellationRequested();
        if(!IsCurrent||!ProtectedNavigation)return new(){error="origin"};
        var data=JsonSerializer.Serialize(new{kind,origin=Site.Root,url=Location,prefix=Site.ProductPath,item,data=profile,commit=commit!=null,sig=commit?.sig,x=commit?.x,y=commit?.y});
        var code=script.Value+"("+data+")";
        var json=await View.CoreWebView2.ExecuteScriptAsync(code).WaitAsync(TimeSpan.FromSeconds(6),ct);
        return JsonSerializer.Deserialize<ShopReply>(json)??new ShopReply{error="loading"};
    }
    internal Point Spot(ShopReply q)
    {
        var topLeft=View.PointToScreen(new Point());
        return new Point(topLeft.X+q.x*q.dpr,topLeft.Y+q.y*q.dpr);
    }
    internal async Task<ShopReply> Ready(string kind,CancellationToken ct,ShopItem? item=null,int timeout=7000,Action<string>? notice=null)
    {
        var start=Environment.TickCount64;long humanAt=0;
        while(true){
            if(Dead)throw new OperationCanceledException();
            var value=await Read(kind,ct,item);
            if(value.error=="human"){
                if(background)return value;
                if(humanAt==0){
                    humanAt=Environment.TickCount64;string t="Пройди проверку сайта в окне. Продолжу сам.";Status(t);notice?.Invoke(t);
                }
                if(Environment.TickCount64-humanAt>=150000)return value;
                await Task.Delay(650,ct);continue;
            }
            if(humanAt>0){humanAt=0;start=Environment.TickCount64;Status("Продолжаю");}
            if(value.error is "blocked" or "origin" or "changed" ||Environment.TickCount64-start>=timeout||
               value.ok&&(kind!="search"||value.items.Length>0))return value;
            await Task.Delay(320,ct);
        }
    }
}
