using Microsoft.Web.WebView2.Wpf;
using System.Windows;

namespace Skydive;
internal sealed partial class SkyDesk
{
    static readonly Lazy<string> CinemaProgram=new(()=>{
        using var s=typeof(SkyDesk).Assembly.GetManifestResourceStream("Skydive.CinemaPlayer.js")!;
        using var reader=new StreamReader(s);return reader.ReadToEnd();
    });
    internal Action<string>? ScreenLog;
    internal sealed record PlayerAction(string state,string sig="",double x=0,double y=0,double dpr=1,double position=0,string label="");
    internal async Task<PlayerAction> PlayerStep(WebView2 page,CinemaPage source,Screening item,bool launched,bool resumed,
        bool typed,bool seasonChosen,CancellationToken ct,PlayerAction? previous=null)
    {
        ct.ThrowIfCancellationRequested();
        if(Dead||Active!=page||!IsVisible||!page.IsVisible||WindowState==WindowState.Minimized||
           page.CoreWebView2 is not {} core||!Allowed(core.Source))return new("changed");
        var address=core.Source;
        string host=new Uri(address).IdnHost;
        bool fixture=FixtureDirectory!=null&&host=="sky-page.test"&&source.Site=="Тест";
        if(!fixture&&(Cinema.Provider(host)==""||Cinema.Provider(host)!=source.Site))return new("external");
        var info=new{url=address,title=item.Name,aliases=CatalogData.Names(item.Name),anime=item.Anime,season=item.Season,episode=item.Episode,year=item.Year,
            verifiedYear=source.Year>0&&source.Year==item.Year,search=source.Search,
            commit=previous!=null,sig=previous?.sig,x=previous?.x,y=previous?.y,typed,launched,resumed,seasonChosen,fixture};
        var response=await core.ExecuteScriptAsync(CinemaProgram.Value+"("+JsonSerializer.Serialize(info)+")").WaitAsync(TimeSpan.FromSeconds(3),ct);
        return JsonSerializer.Deserialize<PlayerAction>(response)??new("missing");
    }

    async Task<string> TryScreen(WebView2 page,CinemaPage source,Screening item,CancellationToken ct)
    {
        bool launched=false,resumed=false,typed=false,chosen=false,card=false;
        double? mark=null;
        long expires=Environment.TickCount64+(source.Search?4950:3500);
        string reason="missing";
        string current=page.CoreWebView2.Source;
        while(Environment.TickCount64<expires){
            ct.ThrowIfCancellationRequested();
            await Task.Delay(235,ct);
            if(Dead||page!=Active||!IsVisible||!page.IsVisible||WindowState==WindowState.Minimized)return "changed";
            if(!launched&&!card&&!chosen&&!typed&&current!=page.CoreWebView2.Source){
                if(!string.Equals(current.Split('?')[0].TrimEnd('/'),page.CoreWebView2.Source.Split('?')[0].TrimEnd('/'),StringComparison.OrdinalIgnoreCase))return "changed";
                current=page.CoreWebView2.Source;
            }
            PlayerAction hit=await PlayerStep(page,source,item,launched,resumed,typed,chosen,ct);
            ScreenLog?.Invoke($"probe {hit.state} · active={IsActive} · known={current==page.CoreWebView2.Source}");
            if(!Dead&&page==Active&&hit.state is "loading" or "changed"&&(card||chosen||launched||typed)){
                if (expires-Environment.TickCount64>250)continue;
            }
            if(hit.state=="playing"){
                if(launched&&mark.HasValue&&hit.position>mark.Value+.32&&hit.position<mark.Value+6)return "playing";
                if(!mark.HasValue||mark>hit.position||mark.Value+6<=hit.position)mark=hit.position;
                reason="waiting";continue;
            }
            if(hit.state is "human" or "gate" or "unavailable" or "ambiguous" or "changed" or "external")return hit.state;
            if(hit.state is not ("launch" or "season" or "card" or "resume" or "type")){
                if(hit.state!="moving")reason=hit.state;
                continue;
            }
            if((launched&&hit.state!="resume")||(card&&hit.state=="card")||hit.x<=0||hit.y<=0||hit.dpr<=0||hit.dpr>6)return "changed";
            Point pt=page.PointToScreen(new Point())+new Vector(hit.x*hit.dpr,hit.y*hit.dpr);
            var original=page.CoreWebView2.Source;
            if(!IsActive&&IsVisible)Activate();
            try{
                await agent.PointInTab(pt,ct);
                if(Dead||Active!=page||page.CoreWebView2.Source!=original||!IsVisible||WindowState==WindowState.Minimized)return "changed";
                ct.ThrowIfCancellationRequested();
                var result=await PlayerStep(page,source,item,launched,resumed,typed,chosen,ct,hit);
                ScreenLog?.Invoke("after "+hit.state+" → "+result.state);
                if(result.state!=hit.state)return result.state=="gate"?"gate":"changed";
            }finally{agent.EndPointing();}
            switch(hit.state){
                case "type":typed=true;expires=Environment.TickCount64+4000;break;
                case "season":chosen=true;expires=Environment.TickCount64+3800;break;
                case "card":card=true;expires=Environment.TickCount64+6300;break;
                case "launch":launched=true;expires=Environment.TickCount64+7700;reason="waiting";break;
                case "resume":resumed=true;break;
            }
            await Task.Delay(340,ct);
        }
        return launched?"waiting":reason;
    }

    internal async Task<string> Screen(Screening item,IReadOnlyList<CinemaPage> candidates,Action<string> progress,CancellationToken ct)
    {
        WebView2? page=null;
        CinemaPage? firstGate=null,found=null;
        bool usedForm=false;
        int tried=0;
        var timer=Stopwatch.StartNew();
        var reasons=new HashSet<string>();
        string? lastPage=null;
        string Stop()=>"Вкладка изменилась. Остановил поиск фильма.";
        foreach(var option in candidates.Take(6)){
            ct.ThrowIfCancellationRequested();
            if(timer.Elapsed.TotalSeconds>43)break;
            if(Dead||page!=null&&(page!=Active||lastPage!=null&&lastPage!=page.CoreWebView2?.Source))return Stop();
            progress("Проверяю "+option.Site);tried++;
            try{
                using var load=CancellationTokenSource.CreateLinkedTokenSource(ct);
                load.CancelAfter(7600);
                try{await Browse(option.Url,page==null,load.Token,v=>page=v);}
                catch(OperationCanceledException)when(!ct.IsCancellationRequested){
                    if(!Dead&&page!=null&&page==Active){page.CoreWebView2?.Stop();lastPage=page.CoreWebView2?.Source;}
                    continue;
                }
                if(Dead||page==null||page!=Active||page.CoreWebView2==null)return Stop();
                lastPage=page.CoreWebView2.Source;
                if(!Allowed(lastPage))continue;
                string result=await TryScreen(page,option,item,ct);
                if(result=="gate"&&!usedForm&&!Dead&&page==Active){
                    var action=await SignInToWatch(page,option,ct);
                    if(action!="stop"){
                        usedForm=true;
                        progress("Вход · "+option.Site);
                        for(int turn=0;turn<90;turn++){
                            await Task.Delay(1000,ct);
                            if(Dead||page!=Active||!page.IsVisible)return Stop();
                            var probe=await PlayerStep(page,option,item,false,false,false,false,ct);
                            if(probe.state is "launch" or "playing" or "card" or "season" or "resume"){
                                result=await TryScreen(page,option,item,ct);break;
                            }
                            if(turn==1)progress("Заверши проверку сайта. Жду входа…");
                            if(turn==89)return status.Text="Вход не подтверждён. Оставил вкладку "+option.Site+" открытой.";
                        }
                    }
                }
                if(Dead||page!=Active)return Stop();
                lastPage=page.CoreWebView2.Source;
                ScreenLog?.Invoke("try-screen "+result);
                if(result=="changed")return Stop();
                reasons.Add(result);
                if(result=="playing"){
                    string parts=(item.Season>0?" · сезон "+item.Season:"")+(item.Episode>0?" · серия "+item.Episode:"");
                    string seek=await StartMovieMemory(page,item,option.Site);
                return status.Text="Идёт «"+item.Name+"»"+parts+" · "+option.Site+seek;
                }
                if(result=="waiting")return status.Text="Нажал «Смотреть» на "+option.Site+". Плеер не подтвердил запуск «"+item.Name+"». Проверь вкладку.";
                if(result=="gate")firstGate??=option;
                if(!option.Search&&result is not ("human" or "external" or "missing" or "unavailable"))found??=option;
            }
            catch(Exception e)when(e is not OperationCanceledException){
                if(Dead||page!=Active)return Stop();
                lastPage=page?.CoreWebView2?.Source;reasons.Add("site");
            }
        }
        var best=firstGate??found??candidates.FirstOrDefault(x=>!x.Search);
        if(!Dead&&Active==page&&page!=null&&best!=null&&lastPage!=best.Url&&lastPage==page.CoreWebView2?.Source){
            using var back=CancellationTokenSource.CreateLinkedTokenSource(ct);back.CancelAfter(6500);
            try{await Browse(best.Url,false,back.Token);}catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
        }
        string why=firstGate!=null?"На "+firstGate.Site+" нужен вход или тариф. Покупку не оформлял.":
            reasons.Contains("episodeMissing")||reasons.Contains("seasonMissing")?"Не смог проверить нужную серию и сезон.":
            reasons.Contains("trailer")?"Нашёл только трейлер.":reasons.Contains("ambiguous")?"Несколько совпадений. Укажи год.":
            reasons.Contains("human")?"Один из сайтов просит проверку человека.":reasons.Contains("unavailable")?"Сайт сообщает, что просмотр недоступен.":"Не нашёл доступной кнопки полного просмотра.";
        return status.Text="«"+item.Name+"» не запустился. "+why+" Проверено сайтов — "+tried+".";
    }
}
