using System.Windows;
namespace Skydive;
internal sealed partial class SkyDesk
{
    internal static readonly Lazy<string> PageProgram=new(()=>{
        using var s=typeof(SkyDesk).Assembly.GetManifestResourceStream("Skydive.DeskPage.js")!;
        using var reader=new StreamReader(s);return reader.ReadToEnd();
    });
    sealed record PageReply(bool ok,string? error,string? label,string? sig,double x,double y,double dpr,bool typedOnly);
    static string ExplainPage(string? error)=>error switch{
        "human"=>"Сайт просит проверку человека. Оставил страницу открытой.",
        "protected"=>"Сейчас на странице вход или оформление. Для покупки у Ская есть отдельное окно магазина.",
        "search"=>"Не вижу одной доступной строки поиска с кнопкой или формой.",
        "range"=>"Не вижу однозначных полей цены на этой странице.",
        "changed"=>"Страница изменилась во время действия. Остановился.",
        "many"=>"Есть несколько совпадений. Добавь «в шапке», «в меню» или «внизу».",
        "covered"=>"Сайт перекрыл кнопку другим окном.",
        _=>"Не нашёл подходящий элемент в этой вкладке."
    };
    internal async Task<string> DoOnPage(string mode,string text,CancellationToken ct,decimal low=0,decimal high=0,int number=0)
    {
        var tab=Active;var browser=tab?.CoreWebView2;
        if(tab==null||browser==null||Dead||!Allowed(browser.Source))return "Сначала открой сайт в мини-ПК.";
        if(Controls.Secure(text)||text.Length>220)return "Не могу использовать этот текст в поиске.";
        long revision=pageRevision;
        string url=browser.Source;
        var (label,scope)=Agent.PageTarget(text);
        if(mode is "press" or "point")text=label;
        else scope="";
        bool Ready()=>!Dead&&revision==pageRevision&&Active==tab&&browser.Source==url&&IsVisible&&tab.IsVisible&&WindowState!=WindowState.Minimized;
        async Task<PageReply> Read(PageReply? prev=null){
            ct.ThrowIfCancellationRequested();
            if(!Ready())return new(false,"changed",null,null,0,0,0,false);
            var arg=new{mode,text,url,scope,searchKeys=Agent.PageAliases("поиск"),keys=Agent.PageAliases(text),glyphs=IconSemantics.Resolve(text)?.Glyphs??"",low,high,number,commit=prev!=null,sig=prev?.sig,x=prev?.x,y=prev?.y};
            string result=await browser.ExecuteScriptAsync(PageProgram.Value+"("+JsonSerializer.Serialize(arg)+")").WaitAsync(TimeSpan.FromSeconds(4),ct);
            return JsonSerializer.Deserialize<PageReply>(result)??new(false,"changed",null,null,0,0,0,false);
        }
        try{
            var match=await Read();
            if(!match.ok&&match.error is "missing" or "search" or "range"){
                await Task.Delay(420,ct);match=await Read();
            }
            if(!match.ok||!Ready())return status.Text=ExplainPage(match.error);
            if(mode=="inventory")return "На странице доступны · "+match.label;
            await agent.PointInTab(tab.PointToScreen(new Point())+new Vector(match.x*match.dpr,match.y*match.dpr),ct);
            ct.ThrowIfCancellationRequested();
            if(mode=="point"){
                await Task.Delay(1700,ct);
                return status.Text="Показал «"+match.label+"» без нажатия.";
            }
            var result=await Read(match);
            if(!result.ok)return status.Text=ExplainPage(result.error);
            return status.Text=mode switch{
                "range"=>result.typedOnly?"Ввёл диапазон цен. На сайте нет отдельной кнопки применения.":"Ввёл диапазон и нажал кнопку фильтра.",
                "search"=>"Запустил поиск на "+new Uri(url).Host+" · "+text,
                _=>"Нажал «"+result.label+"» на "+new Uri(url).Host+"."
            };
        }finally{agent.EndPointing();}
    }
}
internal sealed partial class Agent
{
    static readonly Lazy<Dictionary<string,string[]>> SiteNav=new(()=>{
        using var stream=typeof(Agent).Assembly.GetManifestResourceStream("Skydive.SiteNav.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string[]>>(stream)!;
    });
    internal static string[] PageAliases(string s)
    {
        string main=Catalog.Key(s) switch {
            "документацию" or "доки" or "документация"=>"документация",
            "выборязыка" or "сменаязыка" or "языки"=>"язык",
            "справка" or "справку"=>"помощь","главную"=>"главная",
            "поддержку"=>"поддержка","мероприятия"=>"события",_=>s.ToLowerInvariant()
        };
        var labels=Equivalent(s).Append(s).Append(main).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in SiteNav.Value)
            if(labels.Contains(pair.Key)||pair.Value.Contains(main))labels.UnionWith(pair.Value.Append(pair.Key));
        return labels.ToArray();
    }
    internal static (string Label,string Scope) PageTarget(string text)
    {
        var loc=Regex.Match(text,@"\s+(в шапке|сверху|вверху|в подвале|внизу|в меню|в окне|в диалоге|в боковой панели|в основной части)$",RI);
        if(!loc.Success)return (text,"");
        return (text[..loc.Index].Trim(' ','«','»','"'),loc.Groups[1].Value.ToLowerInvariant() switch{
            "в шапке" or "сверху" or "вверху"=>"header","в подвале" or "внизу"=>"footer",
            "в меню"=>"nav","в боковой панели"=>"aside","в основной части"=>"main",_=>"dialog"});
    }
    internal async Task PointInTab(Point p,CancellationToken ct)=>await pointer.MoveAsync(Origin(),p,"Скай",false,ct,null,prefs.ReducedMotion);
    internal void EndPointing()=>pointer.Dismiss();
    async Task<string?> PageTask(string line,CancellationToken ct)
    {
        if(Desk is not {Dead:false,Active:not null} desk||!prefs.DeskEnabled)return null;
        bool requested=Regex.IsMatch(line,@"\b(?:в (?:мини[ -]?пк|тво[её]м браузере|браузере ская)|на этом сайте|на этой странице|на сайте в мини[ -]?пк|во вкладке ская)\b",RI);
        if(!requested&&!desk.IsActive)return null;
        var s=Regex.Replace(line,@"\b(?:в (?:мини[ -]?пк|тво[её]м браузере|браузере ская)|на этом сайте|на этой странице|на сайте в мини[ -]?пк|во вкладке ская)\b"," ",RI);
        s=Regex.Replace(s,@"\s+"," ").Trim(' ','.','?','!',',');
        Task<string> Act(string k,string t,decimal lo=0,decimal hi=0,int n=0){
            if(preview||guide)return Task.FromResult("Во вкладке · "+s);
            if(!desk.IsVisible||desk.WindowState==System.Windows.WindowState.Minimized)OpenDesk();
            return desk.DoOnPage(k,t,ct,lo,hi,n);
        }
        if(Regex.IsMatch(s,@"^(?:примени|ограничь|отфильтруй|выстави|поставь|покажи только|задай|поставить|цена |фильтр ).*(?:цен|до \d|от \d|не дороже|рубл|тысяч|₽)",RI)){
            var price=ShopQuery.Parse("найди товар "+s);
            if(price==null||price.Low==0&&price.High==0||price.High>0&&price.Low>price.High)return "Назови диапазон цен.";
            return await Act("range","",price.Low,price.High);
        }
        if(Regex.Match(s,@"^(?:открой|зайди в|выбери|нажми на) (?:результат |карточку |товар |номер )?(\d{1,2}|перв\w*|втор\w*|трет\w*|четв\w*)(?: результат| карточку| товар| ссылку)?$",RI) is {Success:true} pick){
            var v=pick.Groups[1].Value;
            return await Act("result","",n:int.TryParse(v,out int n)?n:OptionIndex(v)+1);
        }
        if(Regex.IsMatch(s,@"^(?:какие (?:здесь |тут |есть )?(?:есть )?(?:кнопки|ссылки)|покажи (?:доступные кнопки|навигацию|кнопки сайта)|перечисли кнопки)$",RI))
            return await Act("inventory","");
        if(Regex.Match(s,@"^(?:покажи|где|подсвети|укажи на) (?:кнопк[уае]|ссылк[уае]|значок) (.+)$",RI) is {Success:true} point)
            return await Act("point",point.Groups[1].Value.Trim('«','»','"'));
        if(Regex.Match(s,@"^(?:кликни|ткни|нажми|жми|выбери|нажать)(?: по| на)? (?:кнопк[уе] |ссылк[уе] |вкладк[уе] )?(.+)$",RI) is {Success:true} click)
            return await Act("press",click.Groups[1].Value.Trim('«','»','"'));
        if(Regex.Match(s,@"^(?:поищи|найди|ищи|вбей в поиск|введи в поиск|забей в поиск|отыщи)(?: здесь| тут| на сайте)? (.+)$",RI) is {Success:true} look
            &&!ResearchRequest(s)&&ShopSite.From(s)==null&&!Regex.IsMatch(s,@"\b(?:телеграм\w*|дискорд\w*|ютуб\w*|стим\w*|в интернете|папк\w*|документ\w*|роблокс\w*|плейс\w*)\b",RI)){
            var term=look.Groups[1].Value;
            var price=ShopQuery.Parse("найди "+term);
            if(price is {Basket:true} or {Pay:true})return null;
            if(price is not null&&(price.Low>0||price.High>0)&&price.Text!=""){
                if(price.Low>price.High&&price.High>0)return "Диапазон цен задан наоборот.";
                var view=desk.Active;var origin=new Uri(view.CoreWebView2.Source).IdnHost;
                var result=await Act("search",price.Text);if(!result.StartsWith("Запустил"))return result;
                await Task.Delay(950,ct);
                if(desk.Active!=view||view.CoreWebView2==null||new Uri(view.CoreWebView2.Source).IdnHost!=origin)return result;
                return result+". "+await Act("range","",price.Low,price.High);
            }
            return await Act("search",term);
        }
        return null;
    }
}
