using System.Net;
namespace Skydive;
internal static partial class Net
{
    internal static async Task<string> Status(CancellationToken ct)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(4700);
        async Task<string?> Test(string url){
            try{
                using var response=await client.GetAsync(url,System.Net.Http.HttpCompletionOption.ResponseHeadersRead,limit.Token);
                if(response.IsSuccessStatusCode&&response.RequestMessage?.RequestUri?.Host==new Uri(url).Host)return new Uri(url).Host;
            }catch(Exception)when(!ct.IsCancellationRequested){}
            return null;
        }
        var tasks=new List<Task<string?>>{Test("https://www.google.com/generate_204"),Test("https://open-meteo.com/robots.txt")};
        while(tasks.Count!=0){
            var ready=await Task.WhenAny(tasks);tasks.Remove(ready);
            if(await ready is {} host){
                limit.Cancel();return "Интернет работает. Получил ответ от "+host+". Могу искать по сайтам, проверять новости и погоду.";
            }
        }
        ct.ThrowIfCancellationRequested();
        return "Не получил ответа от двух сервисов. Проверь подключение или повтори чуть позже.";
    }
    static string Topic(string q)=>Regex.Replace(q,@"^(?:(?:ты |а )?(?:мне |нам |пожалуйста |подскажи |расскажи |скажи |найди |поищи |давай |информацию |про |что за |что такое |кто такой |кто такая |кто такие |как устроен[оыа]? |как работает |что известно о |когда (?:выйдет|выш\w+) |сколько (?:стоит|сейчас стоит) |сейчас |последние новости |новости про ))+","",Language.I).Trim(' ','?','!',',','.');
    static async Task<Result[]> Reference(string q,CancellationToken ct)
    {
        var term=Topic(q);
        if(term.Length<2||term.Length>100||q.Contains("site:",StringComparison.OrdinalIgnoreCase))return [];
        using var doc=JsonDocument.Parse(await Read("https://ru.wikipedia.org/w/rest.php/v1/search/page?limit=3&q="+Uri.EscapeDataString(term),ct,200000));
        List<Result> found=[];
        foreach(var page in doc.RootElement.GetProperty("pages").EnumerateArray()){
            string title=page.GetProperty("title").GetString()!;
            var link="https://ru.wikipedia.org/wiki/"+Uri.EscapeDataString(page.GetProperty("key").GetString()!);
            var excerpt=page.TryGetProperty("excerpt",out var e)?Clean(e.GetString()??""):"";
            found.Add(new(title,link,excerpt));
        }
        if(found.Count>0){
            try{
                using var info=JsonDocument.Parse(await Read("https://ru.wikipedia.org/api/rest_v1/page/summary/"+Uri.EscapeDataString(found[0].Title.Replace(" ","_")),ct,200000));
                if(info.RootElement.TryGetProperty("extract",out var e)&&e.GetString() is {Length:>20} intro)found[0]=found[0] with{Text=intro};
            }catch(Exception)when(!ct.IsCancellationRequested){}
        }
        return found.ToArray();
    }
    internal static async Task<Result[]> Search(string q,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(string.IsNullOrWhiteSpace(q)||q.Length>550||Agent.PrivateQuery(q))return [];
        bool realtime=Regex.IsMatch(q,@"\b(?:сегодня|недавно|цена|сейчас|вчера|завтра|свеж\w*|выход\w*|выйдет|итог\w*|состоится|последн\w*|курс\w*|стоимость|стоит|актуаль\w*|новост\w*|анонс\w*|релиз\w*|произошло|недел\w*)\b",Language.I);
        bool encyclopedic=Regex.IsMatch(q,@"\b(?:что такое|как устроен|кто так|когда родил|что означает|откуда взял|как работа)",Language.I);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(6900);
        async Task<Result[]> Try(Func<CancellationToken,Task<Result[]>> read){
            try{return await read(limit.Token);}catch(Exception)when(!ct.IsCancellationRequested){return [];}
        }
        Task<Result[]> Recent()=>Try(async c=>{
            string term=Topic(q);
            if(term.Length<3)term=q;
            var url="https://news.google.com/rss/search?q="+Uri.EscapeDataString(term)+"&hl=ru&gl=RU&ceid=RU:ru";
            var result=await Rss(url,c);
            return result.Take(12).OrderByDescending(x=>x.Date).Take(5).Select(x=>x with{Text=(x.Date?.ToString("dd.MM.yyyy")??"")+" "+(x.Text==""?x.Title:x.Text)}).ToArray();
        });
        var web=Try(c=>Engines(q,c));
        if(q.Contains("site:",StringComparison.OrdinalIgnoreCase))return await web;
        var extra=realtime?Recent():Try(c=>Reference(q,c));
        await Task.WhenAll(web,extra);
        var results=await web;var additional=await extra;
        ct.ThrowIfCancellationRequested();
        if(realtime||encyclopedic)results=additional.Take(2).Concat(results).Concat(additional.Skip(2)).ToArray();
        else results=results.Concat(additional).ToArray();
        if(results.Length==0&&!limit.IsCancellationRequested)results=realtime?await Try(c=>Reference(q,c)):await Recent();
        ct.ThrowIfCancellationRequested();
        return results.Where(r=>Web(r.Link)&&r.Title.Length>1).DistinctBy(x=>x.Link).Take(5).ToArray();
    }
}

internal sealed partial class Agent
{
    internal static bool PrivateQuery(string q)=>Controls.Secure(q)||Regex.IsMatch(q,@"(?:[a-z]:\\|\\\\[^ ]+\\|\b(?:api[_ -]?key|токен|моя карта|номер карты|мой адрес|личн\w+ переписк\w*|у меня в (?:чате|сообщениях)|мой пароль|мои пароли|мой телефон)\b|[\w.+-]+@[\w.-]+\.[\w]{2,}|(?<!\d)(?:\d[ -]?){13,19}(?!\d))",RI);
    static bool DeniesInternet(string s)=>Regex.IsMatch(s,@"WEB_LOOKUP|(?:нет|без|отсутствует|не (?:имею|имеет|могу|умею|подключ[её]н|располагаю)|недоступ\w*|лиш[её]н|невозможно).{0,85}(?:интернет|в сети|онлайн|в реальном времени|искать (?:в |по )?сайт|к (?:вебу|сети|внешним источникам))|(?:доступ к интернету|интернет|поиск в сети).{0,25}(?:ограничен|отсутствует|недоступен|отключен)",RI);
    void SearchStream(string text){if(text.Length>18&&!DeniesInternet(text)&&!Regex.IsMatch(text,@"^(?:извин|к сожалению|я (?:не |локальн)|у меня нет|как (?:языковая|локальная))",RI))Stream(text);}
    static string Brief(Net.Result[] results)
    {
        string part=results.Select(r=>r.Text).FirstOrDefault(t=>t.Length>30&&!DeniesInternet(t))??"Нашёл эти источники. Могу открыть любой по номеру.";
        return part.Length<=410?part:part[..405].TrimEnd()+"…";
    }
    static bool ForLocalUse(string s)=>Regex.IsMatch(s,@"^(?:не |никогда |ни в коем|без интернета|напиши|набери|вставь|создай|придумай|нарисуй|запиши|запомни|отправь|черкни|передай|закрой|нажми|кликни|сообщи|удали|выключи|включи|открой|запусти|сохрани|скопируй|установи|поставь|переименуй)|\b(?:не (?:ищи|гугли|пользуйся|заходи|смотри)|без поиска|без интернета|на (?:мо[её]м |этом )?(?:экране|мониторе|компьютере|рабочем столе|пк)|в (?:окне|чате|стиме|тг|дс|дискорде|телеграм\w*|блокноте|проводнике|папке|этом приложении|моих документах)|по экрану|на компьютере|нажать на|мои файлы|текущая вкладка)\b",RI);
    static bool PublicQuestion(string s)=>s.Length is >3 and <410&&!PrivateQuery(s)&&!ForLocalUse(s)&&
        !Regex.IsMatch(s,@"\b(?:мой|мои|моим|моей|моя|мо[её]|наши|про меня|я|наш чат|мне писал|помнишь|меня зовут|мы с тобой)\b",RI)&&
        Regex.IsMatch(s,@"^(?:почему|что|как|сколько|где|когда|како\w*|кто|зачем|расскажи|объясни|где|сравни|поищи|найди|какие|проверь|правда ли|в ч[её]м|скажи|подскажи|уточни|узнай|можно ли|чем|чей)\b",RI);
    static bool WebQuestion(string s)=>!ForLocalUse(s)&&Regex.IsMatch(s,@"(?:\b(?:гугл[еи]|загугл\w*|гуглан\w*|погугл\w*|поискать|прогугл\w*|загляни? в сеть|онлайн|сейчас в мире|на сегодня|курс (?:доллара|евро|рубля|юаня)|дата выхода|дата релиза|последние данные|свежие данные|что нового|когда выйдет|кто выиграл|уже выш\w+|последняя версия|вышел ли)\b|\b(?:в|через|из|по) (?:сети|интернет[аеу]?|инет[ае]?|гугл[еа]?|яндекс[еа]?|google|яндексу|вебу)\b)",RI)||PublicQuestion(s)&&Regex.IsMatch(s,@"\b(?:сейчас|сегодня|произошло|недавно|стоит|вчера|завтра|последн\w*|новост\w*|актуальн\w*|на этой неделе|курс|в этом году|будет релиз|за неделю|свеж\w*)\b",RI);
    static string SearchWords(string s)
    {
        string q=Regex.Replace(s,@"\b(?:в|через|из|по) (?:сети|интернет[аеу]?|инет[ае]?|гугл[еа]?|яндекс[еа]?|google|яндексу|вебу)\b|(?:^|\s)онлайн\b"," ",RI);
        return Regex.Replace(Regex.Replace(q,@"\s+"," ").Trim(),@"^(?:(?:поищи|поискать|найди|проверь|чекни|посмотри|расскажи|скажи|подскажи|глянь|погугли\w*|гуглани\w*|загугли\w*|поглядеть|выясни|узнай|посмотреть|выяснить|узнать|проверить|найти|гуглить|информацию|данные|про|мне|что там|а ну|зайди|загляни|и)[ ,:—-]+)+","",RI).Trim(' ','?',',','!','.');
    }
    async Task<string> FromFollow(string n,CancellationToken ct)=>await Online("поищи в интернете "+n,ct)??"Скажи, что найти.";
    async Task<string> OpenSearch(string q,CancellationToken ct)
    {
        if(q==""||PrivateQuery(q))return "Уточни, что проверить.";
        string url="https://www.google.com/search?q="+Uri.EscapeDataString(q);
        sources=[new("Поиск по теме «"+q+"»",url)];webUntil=Environment.TickCount64+180000;
        return "Поисковые сервисы не вернули подходящих выдержек. "+await VisitPage(url,true,ct);
    }
    async Task<string?> WebPriority(string s,CancellationToken ct)
    {
        if(s.Length>500||ForLocalUse(s))return null;
        bool access=Regex.IsMatch(s,@"\b(?:(?:(?:у тебя|есть ли|есть у|есть доступ|у ская|почему ты|ты (?:можешь|подключ[её]н|в сети|онлайн|умеешь)|умеешь ли ты|есть интернет|работает ли|проверь (?:есть|доступ|подключение|интернет|соединение)|почему у тебя|имеешь ли|доступен ли).{0,52})(?:инет\w*|интернет\w*|сети|пользоваться сетью|в сеть|искать информацию|онлайн)|(?:интернет|инет) (?:доступен|работает|есть)|ты (?:в сети|онлайн)|есть (?:ли )?(?:доступ к )?интернет\w*)\s*(?:есть|вообще|сейчас|у тебя|или нет|работает)?\s*[?.!]*$",RI);
        if(access)return guide||preview?"Проверить интернет":await Net.Status(ct);
        bool forecast=Regex.IsMatch(s,@"\b(?:погод\w*|прогноз погоды|сколько градусов|какая температура на улице|нужен ли зонт|будет ли дождь|холодно ли)\b",RI);
        bool news=Regex.IsMatch(s,@"\b(?:новости|новостей|что (?:нового|произошло) (?:сегодня|в мире))\b",RI);
        if(Regex.IsMatch(s,@"\b(?:корзин\w*|купить|продаж\w*|добавь товар|выбери товар|подбери товар|в пределах|на маркетплейсах|не дороже|дешевле|цен\w* до|сравни цены|на нескольких сайтах|на разных сайтах|ролик|ютуб\w*|youtube|видео|по номеру|покажи где|папку|кнопку|мои сообщения)\b",RI))return null;
        if(!forecast&&!news&&!WebQuestion(s))return null;
        if(PrivateQuery(s))return "Убери личные данные из поискового запроса.";
        return await Online(s,ct);
    }
}
