using System.Net;
namespace Skydive;

internal sealed record CinemaPage(string Site,string Url,bool Search=false,int Year=0);
internal static partial class Cinema
{
    internal static string Provider(string host)=>host.ToLowerInvariant() switch{
        "mosfilm.ru" or "www.mosfilm.ru"=>"Мосфильм",
        "www.ivi.ru" or "ivi.ru"=>"Иви",
        "wink.ru" or "www.wink.ru"=>"Wink",
        "okko.tv" or "www.okko.tv"=>"Okko",
        "premier.one" or "www.premier.one"=>"Premier",
        "hd.kinopoisk.ru" or "www.kinopoisk.ru" or "kinopoisk.ru"=>"Кинопоиск",
        "www.crunchyroll.com" or "crunchyroll.com"=>"Crunchyroll",
        "start.ru" or "www.start.ru"=>"START",
        "kion.ru" or "www.kion.ru"=>"KION",_=>""
    };
    static string Requested(string text)=>Key(text) switch{
        "мосфильм" or "мосфильме" or "мосфильма"=>"Мосфильм",
        "кинопоиск" or "кинопоиска" or "кинопоиске"=>"Кинопоиск",
        "окко" or "okko"=>"Okko","иви" or "ivi"=>"Иви","винк" or "винке" or "винка" or "wink"=>"Wink",
        "премьер" or "премьере" or "премьера" or "premier"=>"Premier",""=> "",_=>"Crunchyroll"
    };
    internal static bool Card(string url)
    {
        if(!SkyDesk.Allowed(url))return false;
        var uri=new Uri(url);
        string re=Provider(uri.IdnHost) switch{
            "Мосфильм"=>@"^/cinema/films/[\w-]+/?$",
            "Okko"=>@"^/(movie|serial|seria|film|series)/[\w-]+",
            "Иви"=>@"^/watch/[\w-]+","Wink"=>@"^/(?:movies|series)/[\w-]+",
            "Кинопоиск"=>@"^/(film|series|serial)/[\w-]+","Premier"=>@"^/show/[\w-]+",
            "Crunchyroll"=>@"^/(?:[a-z]{2}(?:-[a-z]{2})?/)?(?:series|watch)/[\w-]+",
            "KION"=>@"^/(?:video|film|serial)/[\w-]+","START"=>@"^/watch/[\w-]+",_=>"(?!)"};
        return Regex.IsMatch(uri.AbsolutePath,re,I)&&!Regex.IsMatch(uri.PathAndQuery,@"trailer|checkout|payment|subscribe|/buy[/?]|redirect=|return_url",I);
    }
    static bool MatchYear(Screening r,int found)=>r.Year==0||r.Year==found;
    internal static IEnumerable<CinemaPage> Wink(string html,Screening r)
    {
        foreach(Match m in Regex.Matches(html,"\"slug\":\"([a-z0-9-]+)\",\"name\":\"((?:[^\"\\\\]|\\\\.){1,160})\",\"type\":\"(film|series)\"",I,TimeSpan.FromSeconds(1))){
            string title=JsonSerializer.Deserialize<string>("\""+m.Groups[2].Value+"\"")??"";
            if(!CatalogData.Names(r.Name).Any(x=>Key(title)==Key(x)))continue;
            string slug=m.Groups[1].Value;
            int.TryParse(Regex.Match(slug,@"-year-(\d{4})").Groups[1].Value,out int year);
            bool series=m.Groups[3].Value=="series";
            string path=(series?"/series/":"/movies/")+slug;
            if(!MatchYear(r,year)||(!series&&(r.Episode>0||r.Season>0))||!html.Contains("href=\""+path+"\""))continue;
            yield return new("Wink","https://wink.ru"+path,false,year);
        }
    }
    internal static IEnumerable<CinemaPage> Providers(string html,Screening r)
    {
        var sections=html.Split("class=\"header-title\"",StringSplitOptions.None);
        foreach(var section in sections.Skip(1).Take(12)){
            string chunk=WebUtility.HtmlDecode(section[..Math.Min(section.Length,39000)]);
            string title=Regex.Match(chunk,@"^[^>]{0,80}>([^<]{1,180})</span>").Groups[1].Value;
            if(!CatalogData.Names(r.Name).Any(x=>Key(title)==Key(x)))continue;
            int.TryParse(Regex.Match(chunk,@"header-year[^>]{0,60}>\((\d{4})\)").Groups[1].Value,out int year);
            if(!MatchYear(r,year))continue;
            foreach(Match item in Regex.Matches(chunk,@"[?&]r=(https%3A%2F%2F[^&""' ]{1,1200})[&""]",I)){
                string target=Uri.UnescapeDataString(item.Groups[1].Value);
                if(!Uri.TryCreate(target,UriKind.Absolute,out var uri))continue;
                string link=uri.GetLeftPart(UriPartial.Path);
                if(!Card(link)||!Card(target))continue;
                if((r.Episode>0||r.Season>0)&&Regex.IsMatch(uri.AbsolutePath,@"^/(movies|movie|film)/",I))continue;
                yield return new(Provider(uri.IdnHost),link,false,year);
            }
        }
    }
    internal static async Task<List<CinemaPage>> Discover(Screening r,CancellationToken ct)
    {
        string requested=Requested(r.Site);
        bool Use(string service)=>requested==""||service==requested;
        var found=new List<CinemaPage>();
        string q=Uri.EscapeDataString(r.Name);
        var indexed=CatalogData.Titles(r.Name);
        if(Use("Wink")){
            foreach(var entry in indexed.Where(t=>MatchYear(r,t.Year)&&(!r.Anime||t.Anime)&&(t.Series||r.Episode==0&&r.Season==0)))
                if(Card(entry.Url))found.Add(new("Wink",entry.Url,false,entry.Year));
        }
        string english=Uri.EscapeDataString(CatalogData.Names(r.Name).FirstOrDefault(n=>Regex.IsMatch(n,@"^[a-zA-Z]"))??r.Name);
        if(Use("Мосфильм")&&Known(r.Name) is {Studio:{} slug}&&r.Year==0&&r.Season==0&&r.Episode==0)
            found.Add(new("Мосфильм","https://www.mosfilm.ru/cinema/films/"+slug+"/"));
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(5300);
        async Task<CinemaPage[]> Lookup(string url,Func<string,Screening,IEnumerable<CinemaPage>> extract){
            try{
                string html=await Net.Read(url,limit.Token,2500000);
                return extract(html,r).DistinctBy(x=>x.Url).Take(10).ToArray();
            }catch(Exception)when(!ct.IsCancellationRequested){return [];}
        }
        var wink=Use("Wink")?Lookup("https://wink.ru/search?query="+q,Wink):Task.FromResult(Array.Empty<CinemaPage>());
        var directory=Lookup("https://www.justwatch.com/ru/search?q="+q,Providers);
        await Task.WhenAll(wink,directory);ct.ThrowIfCancellationRequested();
        found.AddRange(await wink);found.AddRange((await directory).Where(x=>Use(x.Site)));
        if(Use("Иви"))found.Add(new("Иви","https://www.ivi.ru/search/?q="+q,true));
        if(Use("Wink")&&!found.Any(p=>p.Site=="Wink"))found.Add(new("Wink","https://wink.ru/search?query="+q,true));
        if(Use("Crunchyroll")&&(r.Anime||requested!=""))found.Add(new("Crunchyroll","https://www.crunchyroll.com/search?q="+english,true));
        if(Use("Кинопоиск"))found.Add(new("Кинопоиск","https://www.kinopoisk.ru/index.php?kp_query="+q,true));
        if(requested=="Okko")found.Add(new("Okko","https://okko.tv/search/"+q,true));
        if(requested=="Мосфильм"&&found.Count==0)found.Add(new(requested,"https://www.mosfilm.ru/search/?q="+q,true));
        if(requested=="Premier"&&found.Count==0)found.Add(new(requested,"https://premier.one/search?query="+q,true));
        return found.DistinctBy(x=>x.Url).ToList();
    }
}

internal sealed partial class Agent
{
    async Task<string> WatchMovie(Screening selection,CancellationToken ct)
    {
        var known=CatalogData.Titles(selection.Name);
        if(known.Length>0&&selection.Anime&&known.All(t=>!t.Anime))return "Нашёл одноимённое кино. Уточни оригинальное название аниме или год.";
        if(known.Length>0&&(selection.Season>0||selection.Episode>0)&&known.All(t=>!t.Series))return "Нашёл полнометражный фильм. Уточни название сериала.";
        var candidates=await Cinema.Discover(selection,ct);
        if(selection.Continue&&CinemaMark.Read() is {} mark)candidates=candidates.Where(x=>x.Site==mark.Provider).ToList();
        if(candidates.Count==0)return "Не нашёл карточку «"+selection.Name+"». Уточни название или год.";
        var years=candidates.Where(x=>x.Year>0).Select(x=>x.Year).Distinct().ToArray();
        if(selection.Year==0&&years.Length>1)return AskNext("Есть версии «"+selection.Name+"» разных лет. Какой год включить? "+string.Join(", ",years),
            async(n,c)=>int.TryParse(Regex.Match(n,@"\b(?:19|20)\d\d\b").Value,out var y)&&years.Contains(y)?
                await WatchMovie(selection with{Year=y},c):"Не совпал год фильма. Назови фильм вместе с годом.");
        sources=candidates.Select(x=>new Net.Result(x.Site+" · "+selection.Name,x.Url)).Take(6).ToArray();
        webUntil=Environment.TickCount64+240000;
        if(selection.FindOnly&&!selection.Continue){
            var first=candidates[0];
            string opened=await VisitPage(first.Url,true,ct);
            return opened+"\n"+(first.Search?"Поиск":"Карточка")+" · "+selection.Name+(first.Year>0?" ("+first.Year+")":"")+" · "+first.Site+". Для просмотра скажи «включи "+(selection.Anime?"аниме ":"фильм ")+selection.Name+(selection.Year>0?" "+selection.Year:"")+"».";
        }
        if(!prefs.DeskEnabled){
            return await VisitPage(candidates[0].Url,true,ct)+"\nАвтозапуск с проверкой плеера доступен в мини-ПК.";
        }
        OpenDesk();var desk=Desk!;
        if(desk.Count>=5)return "В мини-ПК заняты все пять вкладок. Закрой одну для просмотра.";
        return await desk.Screen(selection,candidates,Progress,ct);
    }
}
