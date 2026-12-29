namespace Skydive;

internal sealed record Film(string Name,string Pitch,string Tags,bool Anime=false,string? Studio=null)
{
    internal Film(string name,string pitch,string tags,string studio):this(name,pitch,tags,false,studio){}
}
internal sealed record Screening(string Name,bool Anime,bool Suggestions=false,string Mood="",int Season=0,int Episode=0,int Year=0,string Site="",bool Continue=false,bool FindOnly=false);

internal static partial class Cinema
{
    internal static readonly Film[] Shelf=[
        new("Достать ножи","семейная тайна с острым юмором","детектив комедия лёгкое криминал"),
        new("Интерстеллар","космос и история отца и дочери","фантастика космос драма приключения"),
        new("Бриллиантовая рука","курорт, контрабанда и комедия Гайдая","комедия лёгкое советское семейное","brilliantovaya-ruka"),
        new("Зелёная книга","двое очень разных людей в одной поездке","комедия драма доброе"),
        new("Иван Васильевич меняет профессию","машина времени в обычной квартире","комедия лёгкое советское семейное фантастика","ivan-vasilevich-menyaet-professiyu"),
        new("Начало","ограбление внутри чужих снов","фантастика триллер боевик"),
        new("Любовь и голуби","деревенская история о семье и прощении","комедия романтика лёгкое советское","lyubov-i-golubi"),
        new("Сталкер","медленная экспедиция в таинственную Зону","фантастика советское драма","stalker"),
        new("Москва слезам не верит","три подруги и жизнь за двадцать лет","мелодрама романтика советское драма","moskva-slezam-ne-verit"),
        new("Грань будущего","один день битвы снова и снова","боевик фантастика"),
        new("Джон Уик","погоня за местью в ночном городе","боевик триллер"),
        new("Бегущий по лезвию 2049","неоновый детектив о памяти","детектив фантастика"),
        new("Остров проклятых","исчезновение пациентки на острове","детектив триллер"),
        new("Тихое место","семья, для которой любой звук опасен","ужасы триллер"),
        new("Заклятие","семья и секрет старого дома","ужасы мистика"),
        new("Другие","странности в уединённом особняке","ужасы мистика детектив"),
        new("Клаус","история почтальона в заснеженном городе","мультфильм семейное доброе новогоднее"),
        new("ВАЛЛ·И","маленький робот в большом космосе","мультфильм семейное доброе фантастика"),
        new("Головоломка","что происходит внутри наших эмоций","мультфильм семейное доброе"),
        new("Ла-Ла Ленд","мечты и любовь в Лос-Анджелесе","романтика мелодрама"),
        new("Бойцовский клуб","клуб с необычными правилами","триллер драма"),
        new("Побег из Шоушенка","история о дружбе и надежде","драма"),
        new("Матрица","что, если привычный мир ненастоящий","фантастика боевик"),
        new("Один дома","Рождество и хитроумные ловушки","комедия семейное новогоднее"),
        new("Унесённые призраками","загадочный мир духов и путь домой","сказка семейное приключения фэнтези",true),
        new("Твоё имя","два города, одна загадка и обмен жизнями","романтика драма фантастика",true),
        new("Ходячий замок","история Софи и странствующего волшебника","фэнтези романтика приключения",true),
        new("Мой сосед Тоторо","тёплое лето в японской деревне","семейное доброе сказка лёгкое",true),
        new("Ведьмина служба доставки","юная ведьма учится жить одна","семейное лёгкое доброе приключения",true),
        new("Дитя погоды","встреча под бесконечным дождём в Токио","романтика драма",true),
        new("Принцесса Мононоке","противостояние людей и лесных богов","приключения боевик фэнтези",true),
        new("Наруто","первые шаги юного ниндзя","сериал приключения боевик",true),
        new("Тетрадь смерти","поединок двух умов","сериал триллер детектив мистика",true),
        new("Атака титанов","что скрывается за городскими стенами","сериал боевик триллер",true),
        new("Ван-Пис","команда пиратов в поисках сокровища","сериал приключения комедия",true),
        new("Магическая битва","охотники за проклятиями","сериал боевик мистика",true),
        new("Клинок, рассекающий демонов","брат и сестра против демонов","сериал боевик фэнтези",true)
    ];
    const RegexOptions I=Language.I;
    const string Media=@"(?:кино(?:шк\w*|фильм\w*|шку)?|фильм(?:ец|а|ы|ов|чик\w*)?|ан[ие]м[еэ]|мульт(?:фильм\w*|ик\w*)?|сериал\w*)";
    const string Start=@"(?:включи(?:ть)?|вруби(?:ть)?|врубай|поставь|поставить|запусти(?:ть)?|воспроизведи|покажи|включай|найди|поищи|отыщи|найти|открой|подбери|посоветуй|предложи|порекомендуй|посмотреть|глянуть|глянем|посмотрим|смотреть|смотри(?:м)?|хочу посмотреть|давай смотреть|что (?:бы )?(?:мне |нам )?(?:посмотреть|глянуть)|что посоветуешь)";
    static string Genre(string s)
    {
        foreach(var (match,tag) in new (string,string)[]{
            ("мультик|мультфильм","мультфильм"),("детектив","детектив"),("ужас|страшн|хоррор","ужасы"),("боеви|экше?н","боевик"),
            ("фантасти|космо","фантастика"),("смешн|комеди|поржать|вес[её]л","комедия"),("триллер","триллер"),
            ("мелодрам|романти|о любви|про любовь","романтика"),("фэнтези|фентези","фэнтези"),
            ("новогодн|рождествен","новогоднее"),("семь[её]й|семейн|с детьми","семейное"),("советск","советское"),
            ("драм[ауые]|грустн","драма"),("доброе|доброго|добрый|л[её]гк|уютн","лёгкое"),("приключен","приключения"),("сериал","сериал")})
            if(Regex.IsMatch(s,match,I))return tag;
        return "";
    }
    internal static string Key(string s)=>Regex.Replace(s.Normalize().ToLowerInvariant().Replace('ё','е'),@"[^\p{L}\d]","");
    internal static Film? Known(string title)=>Shelf.FirstOrDefault(x=>Key(x.Name)==Key(title));
    static int ReadNumber(ref string s,string unit)
    {
        var match=Regex.Match(s,@"\b(?:(?<n>\d{1,4}|перв\w*|втор\w*|трет\w*|четв[её]рт\w*|пят\w*|шест\w*|седьм\w*|восьм\w*|девят\w*|десят\w*)(?:-?[уюяий]+)?\s+"+unit+@"|"+unit+@"\s*(?:номер )?(?<n>\d{1,4}))\b",I);
        if(!match.Success)return 0;
        var word=match.Groups["n"].Value;
        int n=int.TryParse(word,out var i)?i:Array.FindIndex(new[]{"перв","втор","трет","четв","пят","шест","седьм","восьм","девят","десят"},x=>word.StartsWith(x,StringComparison.OrdinalIgnoreCase))+1;
        s=s.Remove(match.Index,match.Length).Insert(match.Index," ");return n;
    }
    internal static Screening? Parse(string raw)
    {
        string s=Regex.Replace(raw,@"\s+"," ").Trim(' ','.','?','!');
        if(s.Length<2||s.Length>280||Agent.PrivateQuery(s)||Regex.IsMatch(s,@"^(?:не |напиши|нарисуй|создай|передай|запиши|объясни|скачай|удали|выключи|закрой|где лежит|поставь на паузу|приостанови|перемотай|найди в папке)|\b(?:на экране|в папке|на диске|трейлер|саундтрек|музык\w*|песн\w*|клип\w*|ролик\w*|на ютуб\w*|youtube|файл\w*|монтаж|обрежь|не включай|не запускай)\b",I))return null;
        if(ShopSite.From(s)!=null||Regex.IsMatch(s,@"\b(?:чехол|фигурк\w*|манг[ауи]|постер|футболк\w*|мерч|косплей|игрушк\w*|обои|цена|купить|корзин\w*|рублей|маркетплейс\w*)\b",I))return null;
        bool anime=Regex.IsMatch(s,@"\bан[ие]м[еэ]\b",I);
        bool hasType=Regex.IsMatch(s,@"\b"+Media+@"\b",I);
        bool wish=Regex.IsMatch(s,@"^(?:.+?\b)?"+Start+@"\b",I);
        bool evening=Regex.IsMatch(s,@"(?:на (?:сегодняшний )?вечер|сегодня вечером|перед сном|что (?:бы )?(?:мне |нам )?(?:посмотреть|глянуть))",I);
        if(!wish&&!evening&&!Regex.IsMatch(s,@"^"+Media+@"\b",I))return null;
        if(!hasType&&!evening&&!Regex.IsMatch(s,@"^(?:"+Start+@"|(?:что[- ]?(?:то|нибудь)) )",I))return null;
        string site="";
        var specified=Regex.Match(s,@"\b(?:на|в|через)\s+(?:сайте\s+)?(иви|ivi|кинопоиск[еа]?|окко|okko|wink|винк[еа]?|кранчиролл\w*|crunchyroll|мосфильм[еа]?|premier|премьер[еа]?)\b",I);
        if(specified.Success){site=specified.Groups[1].Value;s=s.Remove(specified.Index,specified.Length);}
        s=Regex.Replace(s,@"\b[sс]0*(\d{1,2})\s*[eе]0*(\d{1,4})\b"," сезон $1 серия $2 ",I);
        s=Regex.Replace(s,@"\b(сезон[ае]?|сери[июя]|эпизод[ае]?)\s+(один|два|три|четыре|пять|шесть|семь|восемь|девять|десять)\b",m=>m.Groups[1].Value+" "+Agent.Extent(m.Groups[2].Value,false,true),I);
        int season=ReadNumber(ref s,"сезон[ае]?"),episode=ReadNumber(ref s,"(?:сери[ияю]|эпизод[ае]?)");
        int year=0;
        var stamp=Regex.Match(s,@"\s+\(?(19\d\d|20\d\d)\)?(?:\s+года?)?\s*$");
        if(stamp.Success&&stamp.Groups[1].Value!="2049"&&s[..stamp.Index].Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3){year=int.Parse(stamp.Groups[1].Value);s=s[..stamp.Index];}
        var named=Regex.Match(s,"[«“\"]([^»”\"]+)[»”\"]");
        string title=named.Success?named.Groups[1].Value:s;
        if(!named.Success){
            title=Regex.Replace(title,@"\b(?:на (?:каком[- ]нибудь |любом |доступном |каком угодно |этом |найденном )?сайте(?: для просмотра)?|в интернете|онлайн|в хорошем качестве|бесплатно|сейчас|пожалуйста|на русском(?: языке)?|в русской озвучке|на (?:сегодняшний )?вечер|сегодня вечером|перед сном|и включи (?:его|е[её]|это)|и запусти (?:его|е[её]))\b"," ",I);
            title=Regex.Replace(title,@"^.*?(?:найди|выбери|открой) (?:мне )?(?:любой |подходящий )?сайт(?: для просмотра)?\b.*?\b(?:и там |и (?:на н[её]м )?|там )(?="+Start+@")","",I);
            title=Regex.Replace(title,@"^(?:(?:"+Start+@"|"+Media+@"|называется|по названию|с названием|под названием|пожалуйста|давай|сейчас|и|мне|нам|там|из|про|хочу|для меня|лучше|вечером)[ ,:—-]+)*","",I);
            title=Regex.Replace(title,@"\s+(?:и )?(?:включи|запусти|открой|смотри|покажи|воспроизведи)(?: его| е[её])?$","",I);
            title=Regex.Replace(title,@"\s+"," ").Trim(' ',',','-',':','—','?','!','.');
        }
        var entries=CatalogData.Titles(title);
        if(entries.Length>0&&(hasType||site!=""||season>0||episode>0||Regex.IsMatch(s,@"^(?:включи|вруби|посмотреть|хочу посмотреть|смотреть|поставь)\b",I))){
            title=entries[0].Name;
            anime|=entries[0].Anime;
            hasType=true;
        }
        var known=Known(title);
        bool watching=Regex.IsMatch(s,@"\b(?:посмотреть|смотреть|глянуть|посмотрим|глянем)\b",I);
        string mood=Genre(raw);
        if(!hasType&&!evening&&known==null&&season==0&&episode==0&&site==""&&mood==""&&(!watching||!named.Success))return null;
        if(!hasType&&!evening&&Regex.IsMatch(s,@"\b(?:в инете|в интернете|в сети|новости|фотографии|погода|произошло|выйдет|в браузере|как мне)\b",I))return null;
        bool suggest=!named.Success&&known==null&&(
            title.Length==0||Regex.IsMatch(title,@"^(?:"+Media+@"|"+Start+@"|что(?:[- ](?:нибудь|то))?|на вечер|что угодно|какой|какое|сайт|для просмотра)$",I)
            ||Regex.IsMatch(s,@"\b(?:подбери|посоветуй|порекомендуй|предложи|что (?:бы )?(?:мне |нам )?(?:посмотреть|глянуть)|что посоветуешь|что[- ](?:нибудь|то)|како[йе][- ](?:нибудь|то)|посоветуешь|любое|любой фильм|какие есть|варианты)\b",I)
            ||mood!=""&&Regex.IsMatch(title,@"^(?:[а-яё]+[ -]){0,3}(?:комеди\w*|ужас\w*|детектив\w*|мелодрам\w*|триллер\w*|романтич\w*|боевик\w*|фантасти\w*|хоррор\w*|фэнтези|смешн\w*|драм\w*|"+Media+@")$",I));
        if(!suggest&&title.Length is <1 or >130)return null;
        if(!suggest&&Regex.IsMatch(title,@"^(?:как|почему|можно ли|зачем|когда|где лежит|покажи где|нажми|отправь|папку)\b",I))return null;
        if(anime&&mood=="мультфильм")mood="";
        bool findOnly=!suggest&&Regex.IsMatch(raw,@"^(?:найди|поищи|отыщи)\b",I)&&!Regex.IsMatch(raw,@"\b(?:включи|вруби|запусти|воспроизведи|поставь)\b",I);
        return new(known?.Name??title,anime||known?.Anime==true,suggest,mood,season,episode,year,site,FindOnly:findOnly);
    }
    internal static Film[] Suggest(bool anime,string mood,int offset)
    {
        var pool=Shelf.Where(f=>f.Anime==anime).ToArray();
        var primary=pool.Where(x=>mood==""||x.Tags.Contains(mood)).ToArray();
        var list=primary.Concat(pool.Except(primary)).ToArray();
        return list.Skip(offset%list.Length).Concat(list.Take(offset%list.Length)).Take(3).ToArray();
    }
}

internal sealed partial class Agent
{
    Film[] moviePicks=[];
    Screening? movieRequest;
    long movieUntil;
    int movieOffset;
    bool WaitingMovie=>moviePicks.Length>0&&Environment.TickCount64<movieUntil;
    string recentList="";
    internal Film[]? Choices(string s)=>WaitingMovie&&s==recentList?moviePicks:null;
    internal void ForgetMovies(){browsingSaved=false;recentList="";moviePicks=[];movieRequest=null;movieUntil=0;movieOffset=0;}
    string OfferMovies(Screening request,bool more=false){
        if(!preview&&!guide)BeforeDesktop();
        browsingSaved=false;movieOffset=more?movieOffset+3:0;movieRequest=request;
        moviePicks=preview||guide?Cinema.Suggest(request.Anime,request.Mood,movieOffset):Evening(request.Anime,request.Mood);
        movieUntil=Environment.TickCount64+180000;
        return recentList=(more?"Ещё три варианта":request.Anime?"Аниме на вечер":"Кино на вечер")+"\n"+
            string.Join("\n",moviePicks.Select((m,i)=>$"{i+1}. «{m.Name}» — {m.Pitch}."))+"\nСкажи «включи второй» или назови фильм.";
    }
    internal async Task<string?> CinemaRequest(string line,CancellationToken ct)
    {
        if(Regex.IsMatch(line,@"^(?:продолжи(?:ть|м)? (?:просмотр|смотреть|кино|фильм|сериал|аниме)|включи (?:фильм )?с того же места|досмотрим фильм)[.!?]*$",RI)){
                var saved=CinemaMark.Read();
                if(saved==null)return "Нет сохранённого места. Скай запоминает позицию в совместимых плеерах мини-ПК.";
                if(preview||guide)return "Продолжить «"+saved.Item.Name+"».";
                if(!prefs.DeskEnabled)return "Для продолжения просмотра включи мини-ПК в настройках.";
                BeforeDesktop();return await WatchMovie(saved.Item with{Continue=true},ct);
            }
            if(Catalog.Key(line) is "забудьпросмотр" or "забудьместопросмотра"){
                if(!preview&&!guide){Desk?.EndMovie();File.Delete(Paths.Data(CinemaMark.FileName));}
                return "Позиция просмотра сброшена.";
            }
            if(WatchLater(line) is {} later)return later;
        Screening? selected=null;
        if(WaitingMovie&&movieRequest is {} earlier){
            string pick=Regex.Replace(line,@"^(?:(?:включи|открой|запусти|давай|поставь|выбираю|вруби|вариант|номер|этот|мне|тогда|лучше|тот|хочу|хочу посмотреть|смотрим|фильм|аниме|из них)[ ,:—]+)+|\s+(?:вариант|фильм|из списка|из них|включи|посмотрим|давай|пожалуйста)$","",RI).Trim(' ','?','!','.');
            if(Regex.IsMatch(pick,@"^(?:(?:дай |покажи |предложи |посоветуй )?(?:ещ[её]|другие|другое|следующие|что[- ]то ещ[её])(?: варианты| три| что[- ]нибудь| подборки| фильмы| аниме)?|не то)$",RI))return browsingSaved?ShowSaved(true):OfferMovies(earlier,true);
            int i=OptionIndex(pick);
            Film? match=i>=0&&i<moviePicks.Length?moviePicks[i]:moviePicks.FirstOrDefault(m=>Cinema.Key(pick)==Cinema.Key(m.Name));
            if(match!=null)selected=earlier with{Name=match.Name,Anime=match.Anime,Suggestions=false};
            else if(i>=moviePicks.Length)return "Я предложил три варианта. Скажи номер от одного до трёх или «ещё варианты».";
        }
        selected??=Cinema.Parse(line);
        ForgetMovies();
        if(selected==null)return null;
        if(selected.Suggestions)return OfferMovies(selected);
        string subject=selected.Name+(selected.Year>0?" ("+selected.Year+")":"")+(selected.Season>0?" · сезон "+selected.Season:"")+(selected.Episode>0?" · серия "+selected.Episode:"");
        if(preview||guide)return (selected.FindOnly?"Найти ":"Найти и включить ")+(selected.Anime?"аниме":"кино")+" · "+subject;
        BeforeDesktop();Progress("Ищу «"+selected.Name+"»");
        return await WatchMovie(selected,ct);
    }
}
