namespace Skydive;

internal sealed record BrowserCall(string Mode,string Action="",string Hint="",string Value="",string Kind="site",int Limit=0,int Number=0,string ReadTask="")
{
    static readonly Dictionary<string,(string mode,string action)> simple=new(){
        ["что открыто"]=("context",""),["текущая страница"]=("context",""),["покажи ссылки"]=("links",""),
        ["покажи кнопки"]=("controls",""),["покажи вкладки"]=("tabs",""),["прочитай выделение"]=("selection",""),
        ["обнови страницу"]=("guard","reload"),["назад"]=("guard","back"),["вернись назад"]=("guard","back"),
        ["запомни место"]=("mark","mark"),["вернись к месту"]=("restore","restore"),
        ["поставь видео на паузу"]=("video","pauseVideo"),["пауза видео"]=("video","pauseVideo"),
        ["продолжи видео"]=("video","playVideo"),["запомни момент"]=("video","videoMark"),
        ["вернись к моменту"]=("video","resumePoint"),["позиция видео"]=("video","")
    };
    internal bool Write=>Action!="";
    internal static bool IsBookmark(string line)=>Parse(line) is {Action:"mark" or "videoMark"}&&
        Regex.IsMatch(line,@"^(?:(?:в браузере|скай линк|sky link)[, ]+запомни (?:место|момент)|запомни (?:место|момент) в браузере)[.!]?$",Language.I);
    internal static bool Explicit(string line)=>Regex.IsMatch(line,@"^(?:в браузере|скай линк|sky link)\b| в браузере[.!?]?$",Language.I);
    internal static BrowserCall? Parse(string raw)
    {
        if(raw.Length>640||!Explicit(raw))return null;
        var line=Regex.Replace(raw.Trim().TrimEnd('.','!','?'),@"^(?:в браузере|скай линк|sky link)[, ]+| в браузере$","",Language.I).Trim();
        if(simple.TryGetValue(line.ToLowerInvariant(),out var pair))return new(pair.mode,pair.action);
        Match M(string p)=>Regex.Match(line,"^(?:"+p+")$",Language.I);
        var m=M(@"(?:открой|покажи) (ссылку|результат|вкладку|фрагмент)(?: номер)? (\d{1,2}|один|два|три|четыре|пять|шесть)( в новой вкладке)?");
        if(m.Success&&Device.TryLevel(m.Groups[2].Value,out int n))return new("previous",m.Groups[1].Value.ToLowerInvariant() switch{
            "вкладку"=>"switch","фрагмент"=>"show",_=>m.Groups[3].Success?"new":"open"},Number:n);
        m=M(@"(?:покажи|подсвети|найди) (?:кнопку|поле|элемент|значок) (.{1,95})");
        if(m.Success)return new("find","show",m.Groups[1].Value);
        m=M(@"раскрой (.{1,95})");
        if(m.Success)return new("find","expand",m.Groups[1].Value);
        m=M(@"(?:введи|вставь) в поле (.{1,75}?) (?:текст |черновик |значение )(.{1,500})");
        if(m.Success)return new("find","draft",m.Groups[1].Value,m.Groups[2].Value);
        m=M(@"выбери фильтр (.{1,60}?) (?:значение |вариант )(.{1,70})");
        if(m.Success)return new("find","filter",m.Groups[1].Value,m.Groups[2].Value);
        m=M(@"найди (?:в статье|на странице) (.{1,150})");
        if(m.Success)return new("passages",Hint:m.Groups[1].Value);
        m=M(@"(?:сравни цены(?: на)?|сравни товар) (.{1,110})");
        if(m.Success)return new("compare",Hint:m.Groups[1].Value,Kind:"product");
        m=M(@"(?:найди|поищи|покажи результаты)(?: на сайте)? (товар|фильм|аниме|запрос) (.{1,115}?)(?: до (\d{1,8})(?: рублей| руб| ₽)?)?");
        if(m.Success){
            var kind=m.Groups[1].Value.ToLowerInvariant() switch{"товар"=>"product","фильм"=>"film","аниме"=>"anime",_=>"site"};
            var hint=m.Groups[2].Value;
            if(line.StartsWith("покажи",StringComparison.OrdinalIgnoreCase))return new("results",Hint:hint,Kind:kind,Limit:m.Groups[3].Success?int.Parse(m.Groups[3].Value):0);
            if(m.Groups[3].Success)return null;
            return new("guard","search",Value:hint,Kind:kind);
        }
        m=M(@"(?:перемотай|промотай)(?: видео)? (впер[её]д|назад) на (\d{1,3}) секунд[уы]?");
        if(m.Success&&int.Parse(m.Groups[2].Value) is >0 and <=600)
            return new("video","seek",Value:(m.Groups[1].Value.Equals("назад",StringComparison.OrdinalIgnoreCase)?"-":"")+m.Groups[2].Value);
        m=M(@"(?:поставь )?скорость видео (0[,.][57]5?|1(?:[,.](?:25|5|75))?|2)");
        if(m.Success)return new("video","rate",Value:m.Groups[1].Value.Replace(',','.'));
        m=M(@"(?:объясни|обьясни|перескажи|сделай сводку|кратко перескажи)(?: простыми словами)?(?: по)? (статью|статье|выделение|выделенный текст|выделенное)(?: простыми словами)?");
        if(m.Success)return new(m.Groups[1].Value.StartsWith("стать",StringComparison.OrdinalIgnoreCase)?"article":"selection",ReadTask:line.StartsWith("об",StringComparison.OrdinalIgnoreCase)?"explain":"summary");
        m=M(@"переведи (?:выделение|выделенный текст|выделенное)(?: на (\p{L}+))?");
        if(m.Success)return new("selection",Value:m.Groups[1].Success?m.Groups[1].Value.ToLowerInvariant():"русский",ReadTask:"translate");
        m=M(@"(?:по статье|вопрос по статье)[, ]+(.{2,300})");
        if(m.Success)return new("question",Hint:m.Groups[1].Value,ReadTask:"question");
        return null;
    }
    internal static bool Permit(ActionRequest r,ActionTarget t)
    {
        if(r.Argument!=r.Original||t.Provider!="sky-link"||t.Revision<=0||!Guid.TryParse(t.Key,out _))return false;
        var cmd=Parse(r.Original);
        return cmd!=null&&r.Risk==(cmd.Write?RiskClass.LocalWrite:RiskClass.Read)&&(!cmd.Write||IsBookmark(r.Original)||PolicyEngine.Direct(r.Original));
    }
}

internal sealed partial class Agent
{
    (LinkPage Page,long Generation,long At)? previousLinks;
    internal static string LinkError(string code)=>code switch{
        "offline"=>"Включи Sky Link в настройках Sky и нажми значок расширения в браузере.",
        "permission"=>"Разреши Sky Link доступ к этой вкладке или сайту.",
        "login"=>"Сайт просит войти. Продолжи вход в браузере.",
        "captcha"=>"Сайт просит пройти проверку. Продолжи в браузере.",
        "protected" or "restricted"=>"Страница ограничена или содержит защищённые поля.",
        "consent"=>"Сайт запрашивает твоё согласие. Выбери вариант на странице.",
        "loading"=>"Дождись загрузки страницы.","covered"=>"Элемент закрыт или за пределами экрана.",
        "actions"=>"Включи переходы для этого сайта.","fields"=>"Включи поля для этого сайта.",
        "selection"=>"Включи чтение выделения в Sky Link.","article"=>"Включи доступ к статьям в Sky Link.",
        "video"=>"Включи управление видео в Sky Link.","noVideo"=>"Не нашёл доступный видеоплеер.",
        "stale" or "window" or "redirect"=>"Изменились вкладка, документ или элемент. Проверь страницу и назови цель заново.",
        "permanent"=>"Для новой вкладки нужен доступ к этому сайту.","noMark"=>"Нет отметки на этой странице.",
        "occupied"=>"В поле уже есть текст. Оставил его без изменений.","empty"=>"Выдели текст вне полей ввода.",
        "unsupported"=>"На этом сайте нет проверенного маршрута поиска. Для общего поиска скажи команду без «в браузере».",
        "ambiguous"=>"Есть несколько вариантов. Уточни цель.","notFound"=>"В статье совпадений нет.",
        "noBack"=>"Нет предыдущей страницы Sky Link на этом сайте.","paused"=>"Sky Link на паузе.",
        "long"=>"Выдели отрывок до 3 200 знаков.",_=>"Не удалось подтвердить результат в браузере."
    };
    internal async Task<ActionResult?> BrowserCommand(string line,CancellationToken cancel)
    {
        if(!BrowserCall.Explicit(line))return null;
        var call=BrowserCall.Parse(line);
        if(call==null)return Regex.IsMatch(line,@"^(?:в браузере|скай линк|sky link)",RI)?
            ActionResult.Block("Скажи «В браузере покажи ссылки» или «Объясни выделенный текст в браузере»."):null;
        if(insidePlan||prefs.SessionPaused||call.Write&&!BrowserCall.IsBookmark(line)&&!PolicyEngine.Direct(line))return ActionResult.Block("Нужна одна прямая команда для браузера.");
        if(preview||guide)return ActionResult.Verified("Проверить вкладку Sky Link и выполнить запрос без отправки формы.","preview");
        if(!Link.Online)return ActionResult.Block(LinkError("offline"));
        var generation=Link.Generation;
        bool Connected()=>Link.Online&&Link.Generation==generation&&!prefs.SessionPaused;
        LinkPage? page;
        if(call.Mode=="previous"){
            page=previousLinks is {} old&&old.Generation==generation&&Environment.TickCount64-old.At<45000?old.Page:null;
            if(page==null)return ActionResult.Block("Сначала попроси показать результаты, ссылки, фрагменты или вкладки.");
        }else{
            previousLinks=null;
            var scan=await Link.Ask(new{op="scan",mode=call.Mode,hint=call.Hint,kind=call.Kind,limit=call.Limit},cancel,6500);
            if(!scan.Ok||scan.Page==null)return ActionResult.Block(LinkError(scan.Code));
            page=scan.Page;
        }
        var target=new ActionTarget("sky-link",page.Token,Revision:generation,Element:page.Doc);
        var request=ActionRequest.Create(taskId,SkyOperation.SkyLink,call.Write?RiskClass.LocalWrite:RiskClass.Read,
            target,line,line,call.ReadTask==""?12500:60000);
        return await Actions.Execute(request,Connected,async step=>{
            step.Check(target);
            if(!call.Write){
                string answer;
                if(call.ReadTask!=""){
                    var text=call.Mode=="selection"?page.Selection:page.Text;
                    try{answer=await LinkReader.Run(Model,call.ReadTask,text,call.Value,step.Token,call.Hint);}
                    catch(Exception)when(!step.Token.IsCancellationRequested){return ActionResult.Block("Локальная модель не ответила. Проверь Ollama или выдели более короткий текст.");}
                    var valid=await Link.Ask(new{op="verify",token=page.Token},step.Token);
                    if(!valid.Ok)return ActionResult.Block(LinkError("stale"));
                }
                else if(call.Mode=="context")answer=page.Title+" · "+page.Origin;
                else if(call.Mode=="video")answer=page.Position;
                else if(call.Mode=="selection")answer=page.Selection;
                else{
                    if(page.Items.Length==0)return ActionResult.Block("Нет подходящих элементов на разрешённой странице.");
                    if(call.Mode is "links" or "tabs" or "results" or "passages")previousLinks=(page,generation,Environment.TickCount64);
                    answer=string.Join("\n",page.Items.Take(8).Select((x,i)=>$"{i+1}. {x.Label}"+(x.Price>0?" · "+x.Price+" ₽":"")));
                }
                return string.IsNullOrWhiteSpace(answer)?ActionResult.Block("Нет данных."):ActionResult.Verified(answer,"link-read");
            }
            LinkItem? item=null;
            if(call.Mode=="previous"){
                previousLinks=null;
                if(call.Number<1||call.Number>Math.Min(8,page.Items.Length))return ActionResult.Block("Назови номер из показанного списка.");
                item=page.Items[call.Number-1];
                if(item.Role!=(call.Action switch{"switch"=>"tab","show"=>"paragraph",_=>"link"}))return ActionResult.Block("Этот номер относится к другому списку.");
            }
            if(call.Mode=="find"){
                var candidates=page.Items.Where(x=>call.Action switch{"draft"=>x.Role=="field","filter"=>x.Role=="filter","expand"=>x.Role=="disclosure",_=>true})
                    .Where(x=>x.Label.Equals(call.Hint,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(candidates.Length!=1)return ActionResult.Block(candidates.Length==0?"Нет элемента с таким точным названием.":LinkError("ambiguous"));
                item=candidates[0];
            }
            if(call.Action is "draft" or "filter"&&!page.Flags.Fields)return ActionResult.Block(LinkError("fields"));
            if(call.Action is "open" or "back" or "new" or "search" or "reload" or "switch" or "expand"&&!page.Flags.Actions)
                return ActionResult.Block(LinkError("actions"));
            step.Dispatch(target);
            var outcome=await Link.Ask(new{op="commit",action=call.Action,kind=call.Kind,value=call.Value,
                page.Token,page.Tab,page.Win,page.Doc,page.Rev,page.Origin,@ref=item?.Ref??""},step.Token);
            var expected=call.Action switch{"show"=>"visible","expand"=>"details",_=>call.Action};
            if(!outcome.Ok||outcome.Check!=expected)return ActionResult.Uncertain(LinkError(outcome.Code));
            string result=call.Action switch{
                "show"=>"Подсветил на странице.","draft"=>"Черновик заполнен без отправки.","filter"=>"Фильтр выбран.",
                "search"=>"Открыл страницу поиска.","mark"=>"Место сохранено.","restore"=>"Вернул к месту чтения.",
                "videoMark"=>"Момент сохранён.","reload"=>"Страница обновлена.","switch"=>"Вкладка переключена.",
                "expand"=>"Раздел раскрыт.",_=>outcome.Text!=""?outcome.Text:"Переход подтверждён."};
            return ActionResult.Verified(result,"link-"+expected);
        },cancel);
    }
}
