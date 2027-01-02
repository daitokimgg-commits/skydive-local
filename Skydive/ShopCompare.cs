namespace Skydive;

internal sealed partial class Agent
{
    internal sealed record Offer(ShopSite Site,ShopItem Product);
    internal sealed record Reading(ShopSite Site,ShopWindow? Window,ShopItem[] Items,string Error);
    internal Offer[] compared=[];
    internal static bool Excluded(ShopQuery q,ShopItem p)
    {
        if(q.Arrival!=""&&!string.Equals(q.Arrival,p.arrival,StringComparison.OrdinalIgnoreCase))return true;
        foreach(string tint in new[]{"бел","черн","красн","син","зелен","розов","серебрист","фиолетов","голуб"})
            if(Regex.IsMatch(q.Text,@"\b"+tint+@"(?:ый|ий|ая|яя|ые|ие|ую|ое|ее|ого|ых|их|ую)\b",RI)
                &&!Regex.IsMatch(p.title.Replace('ё','е'),@"\b"+tint+@"\w*\b",RI))return true;
        if(p.itemRating<q.Rating||q.Exclude.Any(e=>Relevance(p,e)>0))return true;
        const string extra=@"\b(?:чех[ло]\w*|глайд\w*|ножк\w*|бронестекл\w*|бампер\w*|зарядн\w* устройств\w*|зарядк\w*|коврик\w*|кейс\w*|защитн\w* стекл\w*|кабель|переходник\w*|насадк\w*|подставк\w*|пленк\w*|запчаст\w*|амбушюр\w*|накладк\w*|держател\w*|муляж\w*|реплик\w*|скин\w*)\b";
        bool wantsExtra=Regex.IsMatch(q.Text,extra,RI);
        if(!wantsExtra&&(Regex.IsMatch(p.title,@"^(?:\S+\s+){0,6}"+extra,RI)||
            Regex.IsMatch(p.title,extra+@"\s+(?:на|для)\b",RI)))return true;
        string category=CatalogData.Category(p.title);
        if(!wantsExtra&&category=="accessory"&&Regex.IsMatch(p.title,@"\b(?:для|на|под)\b",RI))return true;
        if(wantsExtra&&!Regex.IsMatch(p.title,extra,RI))return true;
        return WrongVariant(q.Text,p.title);
    }
    static decimal Merit(ShopItem p){
        int votes=Math.Clamp(p.itemVotes,0,5000);
        return (Math.Clamp(p.itemRating,0,5)*votes+4.1m*25)/(votes+25)+(p.verifiedSeller?.08m:0);
    }
    internal static Offer[] Rank(ShopQuery q,IEnumerable<Offer> candidates)
    {
        string category=CatalogData.Category(q.Text);
        var scored=candidates.Where(x=>x.Site.IsProduct(x.Product.url)&&q.Fits(x.Product.price)&&!Excluded(q,x.Product))
            .DistinctBy(x=>new Uri(x.Product.url).GetLeftPart(UriPartial.Path))
            .Select(x=>(row:x,match:Relevance(x.Product,q.Text),p:x.Product)).Where(x=>x.match>=.45)
            .OrderByDescending(x=>x.match>=.8).ThenByDescending(x=>x.match>=.6)
            .ThenByDescending(x=>category!=""&&CatalogData.Category(x.p.title)==category)
            .ThenBy(x=>x.p.conditional)
            .ThenBy(x=>q.ByPrice?x.p.price:0)
            .ThenByDescending(x=>q.Recommend&&!q.ByPrice?Merit(x.p):0)
            .ThenByDescending(x=>x.match)
            .ThenByDescending(x=>q.Basket&&(x.p.canAdd||x.p.inCart))
            .ThenByDescending(x=>x.p.itemRating>=4.5m&&x.p.itemVotes>=10).ThenBy(x=>x.p.price);
        return scored.Select(x=>x.row).Take(20).ToArray();
    }
    internal static bool Automatic(ShopItem p,ShopQuery q)=>!Excluded(q,p)&&Relevance(p,q.Text)>=.95&&(!p.conditional||q.High==0)
        &&!Regex.IsMatch(q.Text,@"\b(?:без|кроме|не|подбери размер|б\/у)\b",RI)
        &&!Regex.IsMatch(p.title,@"\b(?:уценк\w*|восстановлен\w*|поврежден\w*|б/у|витринн\w*|бывш\w* в употреблении)\b",RI);
    internal static async Task<Reading> ReadSource(ShopSite site,string query,CancellationToken ct)
    {
        var window=new ShopWindow(site);
        try{
            await window.Start(ct,true);
            await window.Go(site.Search(query),ct);
            var results=await window.Ready("search",ct,timeout:8500);
            if(results.items.Length>0)return new(site,window,results.items,"");
            window.Close();
            return new(site,null,[],results.error is "blocked" or "human"?"нужна проверка":"нет карточек");
        }catch(Exception){
            if(!window.Dead)window.Close();ct.ThrowIfCancellationRequested();
            return new(site,null,[],"нет ответа");
        }
    }
    internal static string ChoiceText(ShopQuery q,Offer[] items){
        if(items.Length==0)return q.Arrival==""?"Нет подходящих карточек.":"Магазины не подтвердили доставку на "+q.Arrival+".";
        var first=items[0].Product;
        string why=q.ByPrice?"Минимальная цена среди подходящих карточек с такими условиями оплаты":
            first.itemRating>0&&first.itemVotes>0?$"У первого варианта оценка {first.itemRating:0.##} из 5 по {first.itemVotes} отзывам":"Первым показываю наиболее точное совпадение с запросом";
        return why+".\n"+string.Join("\n",items.Take(4).Select((p,i)=>{
            var v=p.Product;
            return $"{i+1}. {p.Site.Name} · {v.price:0.##} ₽"+(v.conditional?" по карте":"")+
                (v.itemRating>0?$" · ★ {v.itemRating:0.##}":"")+(v.arrival!=""?" · доставка "+v.arrival:"")+
                "\n"+v.title[..Math.Min(95,v.title.Length)]+"\n"+new Uri(v.url).GetLeftPart(UriPartial.Path);
        }));
    }
    string CompareText()=>ChoiceText(lastShop!,compared);
    internal static string[] ShoppingGroups(string raw){
        if(!Regex.IsMatch(raw,@"^(?:выбери|подбери|поищи|сравни|найди|посоветуй|покажи)\b",RI)||
            !Regex.IsMatch(raw,@"категори|товар|цен|бюджет|выбери лучш|лучш\w* (?:вариант|из)|по магазин",RI)||
            Regex.IsMatch(raw,@"корзин|покуп|закаж|оплат|оформ|отправ|не ищи|сравни цен\w* на|файлы|таблиц|видео|фильм|песн|отч[её]т",RI))return [];
        var body=Regex.Replace(raw,@"^(?:выбери|подбери|поищи|сравни|найди|посоветуй|покажи)\s+(?:мне )?(?:лучшие )?(?:товары )?(?:(?:по |в )?(?:таким |следующим )?категори\w*)?[\s:—-]*","",RI);
        body=Regex.Replace(body,@"[, ]+(?:и )?(?:выбери|покажи|предложи|найди) (?:мне )?(?:сам\w+ )?(?:лучш\w*|оптимальн\w*).*$","",RI);
        var pieces=Regex.Split(body,@"\s*[,;]\s*|\s+и\s+",RI).Select(t=>t.Trim()).Where(t=>t.Length>0).ToArray();
        if(pieces.Length is <2 or >4||pieces.Any(x=>x.Length is <2 or >90||ShopSite.From(x)!=null))return [];
        if(!Regex.IsMatch(raw,@"категори|товары",RI)&&pieces.Any(x=>CatalogData.Category(x)==""&&!Regex.IsMatch(x,@"наушник|мыш[ьи]|клавиатур|ноутбук|телефон|монитор|принтер|телевизор|микрофон|колонк|гарнитур",RI)))return [];
        return pieces;
    }
    async Task<string> CompareGroups(string[] groups,CancellationToken ct){
        if(preview||guide)return "Сравнить по категориям · "+string.Join(", ",groups);
        BeforeDesktop();CloseFeed();
        List<Offer> picks=[];List<string> answers=[];
        foreach(var group in groups){
            ct.ThrowIfCancellationRequested();
            var q=ShopQuery.Parse("найди в магазинах "+group+" и выбери лучший");
            if(q==null||q.Basket||q.Pay||q.Delivery||q.Text.Length==0)continue;
            Progress("Сравниваю · "+q.Text);
            var results=await Task.WhenAll(ShopSite.Stores.Select(s=>ReadSource(s,ProductText(q.Text),ct)));
            try{
                var ranked=Rank(q,results.SelectMany(r=>r.Items.Select(p=>new Offer(r.Site,p))));
                if(ranked.Length==0){answers.Add(group+" · не нашёл подтверждённых вариантов.");continue;}
                var pick=ranked[0];picks.Add(pick);
                string votes=pick.Product.itemVotes>0?$"★ {pick.Product.itemRating:0.##} · {pick.Product.itemVotes} оценок":"рейтинг не подтверждён";
                answers.Add($"{picks.Count}. {q.Text} · {pick.Site.Name}\n{pick.Product.title} · {pick.Product.price:0.##} ₽"+
                    (pick.Product.conditional?" по карте":"")+" · "+votes+"\n"+new Uri(pick.Product.url).GetLeftPart(UriPartial.Path));
            }finally{foreach(var r in results)r.Window?.Close();}
        }
        compared=picks.ToArray();offers=compared.Select(x=>x.Product).ToArray();listed=Environment.TickCount64;
        lastShop=picks.Count>0?new ShopQuery(picks[0].Site,"",0,0,false,false,false,false):null;
        return (picks.Count>0?"Учитывал соответствие запросу, обычную цену, рейтинг и число отзывов.\n":"")+string.Join("\n",answers);
    }
    async Task<string> CompareStores(ShopQuery q,CancellationToken ct)
    {
        var sources=q.Sources.Distinct().Take(3).ToArray();
        State(Mood.Work,"Сравниваю цены");
        Progress(string.Join("  ·  ",sources.Select(x=>x.Name)));
        var jobs=sources.Select(site=>ReadSource(site,ProductText(q.Text),ct)).ToArray();
        try{
            var results=await Task.WhenAll(jobs);ct.ThrowIfCancellationRequested();
            var items=Rank(q,results.SelectMany(r=>r.Items.Select(p=>new Offer(r.Site,p))));
            string note=string.Join(" · ",results.Select(r=>r.Site.Name+" "+(r.Error==""?r.Items.Length.ToString():r.Error)));
            if(items.Length==0){
                compared=[];offers=[];lastShop=null;
                if(q.Arrival!=""){
                    var alternatives=Rank(q with{Arrival=""},results.SelectMany(r=>r.Items.Select(p=>new Offer(r.Site,p))));
                    return ChoiceText(q,[])+"\n"+note+(alternatives.Length>0?"\nБез гарантии срока · "+alternatives[0].Product.title+" · "+alternatives[0].Product.price+" ₽\n"+new Uri(alternatives[0].Product.url).GetLeftPart(UriPartial.Path):"");
                }
                return $"Не нашёл «{q.Text}» {q.Range} с такими условиями.\n"+note;
            }
            var top=items.First();
            var first=results.Single(r=>r.Site==top.Site).Window!;
            CloseShop();Store=first;first.GlassEnabled=prefs.Glass;first.Reveal();
            compared=items;lastShop=q with{Site=top.Site};offers=items.Select(o=>o.Product).ToArray();listed=Environment.TickCount64;
            SaveComparison(q,note);
            if(q.Basket&&Automatic(top.Product,q))return await ShopWork(q with{Text="",Site=top.Site,Choice=1},ct);
            return note+"\n"+CompareText()+(q.Basket?"\nКакой вариант добавить?":"");
        }finally{
            foreach(var job in jobs)if(job.IsCompletedSuccessfully&&job.Result.Window is {Dead:false} w&&w!=Store)w.Close();
        }
    }
    async Task<string> UseOffer(int index,ShopQuery q,CancellationToken ct)
    {
        if(index<0||index>=compared.Length||lastShop==null||Environment.TickCount64-listed>300000)return "Обнови подборку, чтобы я сверил цену.";
        var pick=compared[index];var original=lastShop;
        if(!pick.Site.Owns(pick.Product.url))return ShopError("origin");
        if(Store==null||Store.Dead||Store.Site!=pick.Site||!Store.IsCurrent){
            var copy=compared;
            var w=await GetStore(pick.Site,ct);
            lastShop=original with{Site=pick.Site};compared=copy;offers=copy.Select(x=>x.Product).ToArray();
            if(q.Basket){
                await w.Go(pick.Site.Search(original.Text),ct);
                await w.Ready("search",ct,timeout:9000,notice:Progress);
            }
        }
        Store!.Reveal();
        if(!q.Basket){
            await Store.Go(pick.Product.url,ct);return "Открыл "+pick.Product.title+" · "+pick.Site.Name+".";
        }
        return await ShopWork(q with{Site=pick.Site,Text="",Choice=index+1,Low=original.Low,High=original.High},ct);
    }
}
