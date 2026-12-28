namespace Skydive;

internal sealed partial class Agent
{
    internal sealed record Offer(ShopSite Site,ShopItem Product);
    internal sealed record Reading(ShopSite Site,ShopWindow? Window,ShopItem[] Items,string Error);
    internal Offer[] compared=[];
    internal static bool Excluded(ShopQuery q,ShopItem p)
    {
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
    internal static Offer[] Rank(ShopQuery q,IEnumerable<Offer> candidates)
    {
        string category=CatalogData.Category(q.Text);
        var scored=candidates.Where(x=>x.Site.IsProduct(x.Product.url)&&q.Fits(x.Product.price)&&!Excluded(q,x.Product))
            .DistinctBy(x=>new Uri(x.Product.url).GetLeftPart(UriPartial.Path))
            .Select(x=>(row:x,match:Relevance(x.Product,q.Text),p:x.Product)).Where(x=>x.match>=.45)
            .OrderByDescending(x=>x.match>=.8).ThenByDescending(x=>x.match>=.6)
            .ThenByDescending(x=>category!=""&&CatalogData.Category(x.p.title)==category)
            .ThenBy(x=>x.p.conditional).ThenByDescending(x=>x.match)
            .ThenBy(x=>q.ByPrice?x.p.price:0).ThenByDescending(x=>q.Basket&&(x.p.canAdd||x.p.inCart))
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
    string CompareText()=>string.Join("\n",compared.Take(4).Select((p,i)=>$"{i+1}. {p.Site.Name} · {p.Product.price:0.##} ₽"+(p.Product.conditional?" по карте":"")+(p.Product.itemRating>0?$"  ★ {p.Product.itemRating:0.##}":"")+"  "+p.Product.title[..Math.Min(77,p.Product.title.Length)]));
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
