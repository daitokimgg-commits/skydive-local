namespace Skydive;

internal sealed record ShopSite(string Name,string Host,string SearchUrl,string BasketUrl,string ProductPath,string CheckoutUrl="")
{
    internal static readonly ShopSite Ozon=new("Ozon","www.ozon.ru","/search/?text=","/cart","/product/","/checkout");
    internal static readonly ShopSite WB=new("Wildberries","www.wildberries.ru","/catalog/0/search.aspx?search=","/lk/basket","/catalog/");
    internal static readonly ShopSite Market=new("Яндекс Маркет","market.yandex.ru","/search?text=","/my/cart","/card/");
    internal static readonly ShopSite[] Stores=[Ozon,WB,Market];
    internal string Root=>"https://"+Host;
    internal bool Owns(string? url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&u.IdnHost==Host;
    internal string Search(string q)=>Root+SearchUrl+Uri.EscapeDataString(q);
    internal bool IsProduct(string? url)=>Owns(url)&&new Uri(url!).AbsolutePath.StartsWith(ProductPath,StringComparison.OrdinalIgnoreCase);
    internal const string Names=@"(?<![\p{L}\d])(?:(?:в|на|с|из|через)\s+)?(?:(?:в[аи]л[ьд]*б[еэ]р[иие]*с\w*|wildberries|wb|вб)|(?:яндекс[ .-]*маркет\w*|маркет(?:е|а)? яндекса|yandex market)|(?:[оа]зо[нм]\w*|ozon))(?![\p{L}\d])";
    internal static ShopSite? From(string s)
    {
        var m=Regex.Match(s,Names,RegexOptions.IgnoreCase);
        return !m.Success?null:Regex.IsMatch(m.Value,"маркет|market",RegexOptions.IgnoreCase)?Market:
            Regex.IsMatch(m.Value,"wild|в[аи]л|wb|вб",RegexOptions.IgnoreCase)?WB:Ozon;
    }
}

internal sealed record ShopQuery(ShopSite Site,string Text,decimal Low,decimal High,bool Basket,bool Delivery,bool Pay,bool OpenBasket,int Choice=0)
{
    internal ShopSite[] Sources{get;init;}=[];
    internal bool ByPrice{get;init;}
    internal string Arrival{get;init;}="";
    internal bool Recommend{get;init;}
    internal decimal Rating{get;init;}
    internal string[] Exclude{get;init;}=[];
    internal string Range=>High>0&&Low>0?$"{Low:0.##}–{High:0.##} ₽":High>0?$"до {High:0.##} ₽":Low>0?$"от {Low:0.##} ₽":"";
    internal bool Fits(decimal price)=>price>0&&price>=Low&&(High<=0||price<=High);
    const string Num=@"(?:\d{1,3}(?:[ ]\d{3})+|\d{1,9})(?:[,.]\d{1,2})?";
    const string Units=@"(?:тыс(?:яч\w*)?\.?|к\b|k\b|миллион\w*|млн\.?)";
    const string Money=@"(?:руб(?:л\w*|асов)?\.?|р\.?(?![\p{L}])|₽)";
    static decimal Amount(string raw,string suffix)
    {
        decimal mult=suffix.Length==0?1:suffix.StartsWith("м")?1000000:1000;
        return decimal.TryParse(raw.Replace(" ","").Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)?number*mult:0;
    }
    static string Spoken(string text)
    {
        string[] words=["","один|одной|одна|одного","два|двух|две","три|трех","четыре|четырех","пяти|пять","шести|шесть","семи|семь","восьми|восемь","девяти|девять","десяти|десять","одиннадцати|одиннадцать","двенадцать|двенадцати","тринадцать|тринадцати","четырнадцать|четырнадцати","пятнадцать|пятнадцати","шестнадцать|шестнадцати","семнадцать|семнадцати","восемнадцать|восемнадцати","девятнадцать|девятнадцати"];
        var lex=new Dictionary<string,int>();
        for(int i=1;i<words.Length;i++)foreach(var part in words[i].Split('|'))lex[part]=i;
        foreach(var pair in new[]{("двадцать|двадцати",20),("тридцать|тридцати",30),("сорок|сорока",40),("пятьдесят|пятидесяти",50),("шестьдесят|шестидесяти",60),("семьдесят|семидесяти",70),("восемьдесят|восьмидесяти",80),("девяносто|девяноста",90),("сто|ста",100),("двести|двухсот",200),("триста|трехсот",300),("четыреста|четырехсот",400),("пятьсот|пятисот",500),("шестьсот|шестисот",600),("семьсот|семисот",700),("восемьсот|восьмисот",800),("девятьсот|девятисот",900)})foreach(string word in pair.Item1.Split('|'))lex[word]=pair.Item2;
        string n=@"\b(?:"+string.Join('|',lex.Keys)+@")\b";
        return Regex.Replace(text,n+@"(?:\s+"+n+@")*(?=\s*(?:"+Units+"|"+Money+@"|до\b|[-–—]))",m=>Regex.Split(m.Value,@"\s+").Sum(w=>lex[w]).ToString());
    }
    internal static ShopQuery? Parse(string raw,ShopSite? current=null)
    {
        string s=Regex.Replace(raw.ToLowerInvariant().Replace('ё','е'),@"\s+"," ").Trim(' ','.','?','!');
        string arrival="";
        bool best=Regex.IsMatch(s,@"\b(?:выбери|посоветуй|подбери|порекомендуй|лучш\w*|оптимальн\w*)\b");
        bool browse=Regex.IsMatch(s,@"^(?:выбери|порекомендуй|посоветуй|подбери|найди|поищи|сравни|покажи|отыщи)\b");
        bool storeHint=browse&&Regex.IsMatch(s,@"\b(?:в (?:интернет[- ]?)?магазине|(?:по )?товар[ыа]?|по категориям|доставк\w* (?:на )?(?:завтра|сегодня|послезавтра))\b");
        if(browse){
            s=Regex.Replace(s,@"\b(?:с )?(?:доставк\w*|получением|привезут|приедет|привезти)\s+(?:на |к )?(послезавтра|завтра|сегодня)\b",m=>{arrival=m.Groups[1].Value;return " ";});
            s=Regex.Replace(s,@"\b(?:в (?:интернет[- ]?)?магазине|товары по категориям|и (?:выбери|предложи|покажи|посоветуй) (?:мне )?(?:сам\w+ )?(?:лучш\w+|оптимальн\w+)(?: вариант\w*)?|(?:сам\w+ )?лучш\w*(?: вариант\w*)?)\b"," ");
            s=Regex.Replace(s,@"^(?:посоветуй|порекомендуй|выбери)\b","найди");
            s=Regex.Replace(s,@"\s+"," ").Trim();
        }
        var names=Regex.Matches(s,ShopSite.Names).Cast<Match>().Select(m=>ShopSite.From(m.Value)!).Distinct().ToArray();
        bool cross=names.Length==0&&storeHint||names.Length>1||Regex.IsMatch(s,@"маркетплейс|магазинах|сравни (?:стоимость|цен)|где (?:выгоднее|дешевле)|на разных площадках|у разных продавцов|по всем магазинам|на всех площадках");
        bool cheapest=Regex.IsMatch(s,@"подешевле|дешевле всего|дешев[ыуоа]ю?|деш[её]в\w+|сначала недорог|от деш|по (?:возрастанию|минимальн)|выгодн|бюджетн|самый дешевый|ниже цен");
        decimal rating=0;
        s=Regex.Replace(s,@"(?:с )?(?:рейтинг\w*|оценк\w*) (?:от |не (?:ниже|меньше) |выше )?([1-5](?:[.,]\d)?)\s*(?:звезд\w*)?",m=>{decimal.TryParse(m.Groups[1].Value.Replace(',','.'),NumberStyles.Number,CultureInfo.InvariantCulture,out rating);return " ";});
        if(cross&&!Regex.IsMatch(s,@"^(?:как |если |не |напиши|нарисуй|передай|сообщи|скажи ему|отправь)")){
            s=Regex.Replace(s,@"\b(?:на |во? |по |сразу )*(?:(?:всех|трех|двух|разных|нескольких|всем|всех трех) )?(?:маркетплейс\w*|магазинах|магазинам|площадках|у разных продавцов)\b"," ");
            s=Regex.Replace(s,@"^(?:сравни(?: цены| стоимость)?(?: на)?|где (?:выгоднее|дешевле)(?: купить| всего)?|выбери|пробей)\b","найди");
            s=Regex.Replace(s,@"(?:"+ShopSite.Names+@")(?:(?:\s*(?:,|и|или|а также|а еще|плюс|/)\s*)+(?:"+ShopSite.Names+@"))*"," ");
            s=Regex.Replace(s,@"\s+"," ").Trim();
        }
        s=Regex.Replace(s,@"\b(?:сам(?:ый|ую|ые|ое) (?:дешев\w+|выгодн\w+|недорог\w+)|подешевле|дешевле всего|от дешевых к дорогим|по возрастанию цены|сортируй по цене|с наименьшей ценой|сравни цены|с хорошим рейтингом|в пределах бюджета)\b"," ");
        if(current!=null&&Regex.IsMatch(s,@"^(?:а |давай |тогда )?(?:бери|возьми|закинь|добавь|положи|кинь|выбираю) (?:мне |этот |вот )?(?:(?:вариант |номер )?\d|перв\w+|втор\w+|трет\w+|четв[её]рт\w+)(?: вариант)?$")){
            var index=Regex.Match(s,@"\b(перв\w*|втор\w*|трет\w*|четверт\w*|\d)\b").Value;
            return new(current,"",0,0,true,false,false,false,index switch{"1"=>1,"2"=>2,"3"=>3,"4"=>4,_ when index.StartsWith("перв")=>1,_ when index.StartsWith("втор")=>2,_ when index.StartsWith("трет")=>3,_ when index.StartsWith("чет")=>4,_=>99});
        }
        s=Regex.Replace(s,@"\b(?:в пределах|бюджет до|максимум|потолок|дешевле чем|дешевле|не больше|не выше|не дороже чем|за сумму до|уложись в|потрать до|до суммы в)\s+(?=\d|[а-я]+ тысяч)","до ");
        s=Regex.Replace(s,@"\b(?:закинь-ка|добавь-ка|кинь-ка|можно добавить|закинул бы|добавляй|положить)\b","добавь");
        s=Regex.Replace(s,@"^(?:присмотри-ка|посмотри-ка|подбери-ка|посмотри|найдешь|найд[её]шь|подберешь|откопай|отыщи)\b","найди");
        var negative=Regex.IsMatch(s,@"\bне (?:покупай|заказывай|добавляй|клади|оплачивай|оформляй|заполняй)");
        if(negative&&Regex.IsMatch(s,@"^(?:подбери|найди|поищи|покажи) "))s=Regex.Replace(s,@"[, ]+(?:но |только |и )?(?:ничего )?не (?:покупай|заказывай|добавляй|клади|оплачивай|оформляй|заполняй).*$","");
        bool Has(string r)=>Regex.IsMatch(s,r);
        if(Has(@"^(?:напиши|скажи|[оа]тправь|передай|сообщи|нарисуй|запиши|объясни|как |почему |зачем |не |если )|(?:^| )не (?:покупай|заказывай|добавляй|клади|оплачивай|ищи|оформляй|заполняй)"))return null;
        if(Has(@"\b(?:папк\w*|файл\w*|архив\w*|восстанови|удали|выкинь|очисти|перемести|сотри|отправь в корзину)\b"))return null;
        var site=names.FirstOrDefault()??ShopSite.From(s);
        if(cross&&site==null)site=ShopSite.Ozon;
        bool basket=Has(@"\b(?:кинь|закинь|положи|клади|перенеси|кинул|добавляй|брось|добав(?:ь|ить)|закину(?:ть)?|отправь|скинь|отложи)\b.*корзин|\bв корзину\b");
        bool pay=Has(@"\b(?:оплати(?:ть)?|оплачивай|заплати|подтверди покупку|закажи|куп(?:и|ить))\b")&&!Has(@"\b(?:без оплаты|не оплачивай|где купить|не покупай|цена покупки)\b");
        bool delivery=Has(@"(?:заполни|введи|укажи|подставь|впиши).*(?:достав|получател|адрес|данн\w* заказа)|оформ[ьи].*(?:заказ|достав)|(?:с доставкой|на мой адрес|на дом)");
        bool open=Has(@"открой (?:мою )?корзину|покажи (?:мою )?корзину|^корзина\b|что в (?:моей )?корзине");
        bool budget=Has(@"\b(?:не дороже|до|в пределах|бюджет\w*|максимум|цен[еаоуы]|дешевле|от) (?:\d|\w+ (?:тысяч|руб))|(?:\d+|тысяч\w*)\s*(?:₽|руб|тыс|[кk]\b)");
        if(site==null&&!basket&&!delivery&&!pay&&!open&&Has(@"^(?:подбери|найди|поищи|сравни|покажи) (?:мне )?(?:[а-яa-z-]+ ){0,2}(?:смартфон|айфон|iphone|монитор|ноутбук|телевизор|наушник\w*|мыш[ьк]\w*|клавиатур\w*|redmi buds|samsung galaxy|logitech)\b")
            &&!Has(@"\b(?:на экране|в браузере|в интернете|обзор|инструкци\w*|драйвер\w*|настройк\w*|видео|кнопк\w*|на рабочем столе)\b")){cross=true;site=ShopSite.Ozon;}
        if(!basket&&!pay&&!delivery&&!open&&site==null&&!budget&&!cheapest&&rating==0&&!Has(@"подбери товар|найди товар|где купить|в интернет-магазин"))return null;
        if(!basket&&!pay&&!delivery&&!open&&!Has(@"\b(?:поищи|хочу|найди|подыщи|покажи|купить|подбери|присмотри|подбрать|сравни|выбери|ищу|глянь|найти|стоит|нуж(?:ен|на|ны|но))\b"))return null;
        if(site==null&&!basket&&!delivery&&!pay&&!open&&Has(@"\b(?:видео|ролик|файл|папк\w*|фильм|песн\w*|погод\w*|завтра|января|июля|секунд\w*|минут\w*|часов|лет|дней|метров|километров)\b"))return null;
        if(site==null&&!basket&&!delivery&&!open&&pay&&Has(@"^(?:оплати|заплати|закажи) (?:такси|счет|квартиру|мобильн|интернет|кредит|коммунал|штраф)"))return null;
        s=Spoken(s);
        decimal low=0,high=0;
        s=Regex.Replace(s,@"(?<![\p{L}\d])(?:по цене |в диапазоне |в пределах |ценой |за |от )?("+Num+@")\s*("+Units+@")?\s*(?:до|[-–—])\s*("+Num+@")\s*("+Units+@")?\s*(?:"+Money+@")?(?![\p{L}\d])",m=>{
            if(!m.Value.Contains("до")&&!m.Value.Contains("от")&&!Regex.IsMatch(m.Value,Money+"|"+Units)&&!budget)return m.Value;
            string u=m.Groups[2].Value,v=m.Groups[4].Value;
            low=Amount(m.Groups[1].Value,u==""&&Amount(m.Groups[1].Value,"")<1000?v:u);high=Amount(m.Groups[3].Value,v);return " ";
        });
        s=Regex.Replace(s,@"(?<![\p{L}\d])((?:по цене |стоимостью |с бюджетом |бюджет(?:ом)? |ценой )?(?:от|до|не дороже|не больше|максимум|в пределах|дешевле|не дешевле|не менее|за|около)|бюджет)\s+("+Num+@")\s*("+Units+@")?\s*(?:"+Money+@")?(?![\p{L}\d])",m=>{
            var n=Amount(m.Groups[2].Value,m.Groups[3].Value);
            if(Regex.IsMatch(m.Groups[1].Value,@"(?:от|не менее|не дешевле)$"))low=n;else high=n;return " ";
        });
        int choice=0;
        if(current!=null&&(basket||pay)){
            s=Regex.Replace(s,@"\b(перв(?:ый|ую|ое)|втор(?:ой|ую|ое)|трет(?:ий|ью|ье)|четверт(?:ый|ую|ое)|вариант \d|номер \d)\b",m=>{choice=m.Value[..3] switch{"пер"=>1,"вто"=>2,"тре"=>3,"чет"=>4,_=>m.Value[^1]-'0'};return " ";});
        }
        s=Regex.Replace(s,ShopSite.Names," ");
        s=Regex.Replace(s,@"\b(?:и |потом |затем |а потом )?(?:заполни|введи|укажи|подставь|впиши|оформи).*(?:достав|получател|адрес|данн\w* заказа|заказ)\w*.*$"," ");
        s=Regex.Replace(s,@"\b(?:и |потом |затем |а потом )?(?:оплати|заплати|оформи заказ)\b.*$"," ");
        s=Regex.Replace(s,@"\b(?:слушай|пожалуйста|давай|для меня|я хочу|я бы хотел|хочу|найди|поищи|найти|покажи|подбери|сравни|выбери|перенеси|подобрать|глянь|подыщи|присмотри|нуж(?:на|ны|ен|но)|можешь|мне|на сайте|товар|по цене|недорого|ценой|бюджет\w*|в диапазоне|что-нибудь|где купить|закажи|купи(?:ть)?|подтверди покупку|с доставкой|на дом|на мой адрес|в интернет-магазине|сразу|затем|потом|его|ее|их|это|в (?:мою )?корзину|в корзине|кинь|закинь|положи|клади|перенеси|кинул|добавляй|брось|добав(?:ь|ить)|скинь|отложи|оплатить|и добавь|оплачивай)\b"," ");
        s=Regex.Replace(s,@"\s+"," ").Trim(' ',',','-','.',':','«','»','"');
        s=Regex.Replace(s,@"^и |(?: и)+$|^и$","").Trim(' ', ',','.');
        if(open)s="";
        if(choice>0&&Regex.IsMatch(s,@"^(?:(?:тот |этот |из |номер )?(?:вариант|товар|списка|него|нее)|давай|тогда)$"))s="";
        var exclude=Regex.Matches(s,@"\b(?:без|кроме|только не|но не)\s+([\p{L}\d-]+)").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
        s=Regex.Replace(s,@"\b(?:без|кроме|только не|но не)\s+[\p{L}\d-]+"," ").Trim(' ','.',',');
        s=Regex.Replace(s,@"\s+"," ");
        return new(site??current??ShopSite.Ozon,s,low,high,!negative&&(basket||pay&&s!=""),!negative&&(delivery||pay),!negative&&pay,open,choice){Sources=names.Length>=2?names:cross?ShopSite.Stores:[],ByPrice=cheapest,Rating=rating,Exclude=exclude,Arrival=arrival,Recommend=best};
    }
}
