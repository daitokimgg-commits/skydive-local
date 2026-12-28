using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckCompare()
    {
        using var cts=new CancellationTokenSource(55000);
        var ct=cts.Token;
        foreach(var s in new[]{"сравни цены на беспроводную мышь до 3000 рублей","найди на озоне и вб наушники от 2 до 4 тысяч","подбери на маркетплейсах мышку с рейтингом от 4,5 до 3000","найди самый дешевый монитор до 10к на яндекс маркете и на озоне"}){
            var v=ShopQuery.Parse(s);
            Require(v is {High:>0}&&v.Sources.Length>=2&&v.Text.Length>2,$"{s} => '{v?.Text}' {v?.Range} stores={v?.Sources.Length} rating={v?.Rating}");
        }
        var q=ShopQuery.Parse("найди самый дешевый монитор до 10к на яндекс маркете и на озоне")!;
        var a=new ShopItem("https://www.ozon.ru/product/42","Монитор 24",9999,false,true);
        var b=new ShopItem("https://market.yandex.ru/card/38","Монитор 27",9490,false,true);
        var sorted=Agent.Rank(q,[new(ShopSite.Ozon,a),new(ShopSite.Market,b),new(ShopSite.Market,b with{url=b.url+"b",price=10050}),new(ShopSite.Ozon,a with{url=a.url+"2",title="Подставка для монитора",price=190})]);
        Require(sorted.Length==2&&sorted[0].Product==b,"filter price & accessories, sort across shops");
        var jobs=ShopSite.Stores.Select(site=>Agent.ReadSource(site,"беспроводная мышь",ct)).ToArray();
        var results=await Task.WhenAll(jobs);
        try{
            foreach(var r in results)Note(r.Site.Name+" count="+r.Items.Length+" "+r.Error+" canAdd="+r.Items.Count(x=>x.canAdd));
            var matches=Agent.Rank(ShopQuery.Parse("найди мышь до 3000 рублей")!,results.SelectMany(r=>r.Items.Select(p=>new Agent.Offer(r.Site,p))));
            foreach(var match in matches.Take(4))Note(match.Site.Name+" · "+match.Product.title[..Math.Min(75,match.Product.title.Length)]);
            Require(matches.Length>0,"live filtered count "+matches.Length+" · "+matches.FirstOrDefault()?.Product.price);
        }finally{foreach(var r in results)r.Window?.Close();}
    }
    static async Task CheckBasket()
    {
        foreach(var (phrase,low,high) in new (string,int,int)[]{
            ("подбери на озоне удобные кроссовки от двух до пяти тысяч рублей",2000,5000),
            ("найди игровую мышь от 2 000 до 3 500 рублей и положи в корзину",2000,3500),
            ("найди наушники не дороже 3,5 тыс на вб",0,3500),
            ("закинь в корзину фонарь за 750 рублей",0,750),
            ("найди на Яндекс Маркете ноутбук за 45–60 тысяч",45000,60000)})
        {
            var parsed=ShopQuery.Parse(phrase);Note(phrase+" → "+parsed?.Text+" "+parsed?.Range);
            Require(parsed?.Low==low&&parsed.High==high,"price range");
        }
        foreach(string phrase in new[]{"нарисуй корзину","подбери видео Мистера Биста","не покупай ничего в озоне","напиши деду купи хлеб","открой папку бот","найди файл до 30 августа"})
            Require(ShopQuery.Parse(phrase)==null,"not shopping "+phrase);
        Require(!ShopSite.WB.Owns("https://www.wildberries.ru.fake.example")&&!ShopSite.WB.Owns("http://www.wildberries.ru")&&!ShopSite.WB.Owns("https://www.wildberries.ru@evil.invalid"),"pinned shop hosts");
        var fixture=Paths.Data("store");Directory.CreateDirectory(fixture);
        string html="""
        <!doctype html><meta charset="utf-8"><style>body{font:20px 'Segoe UI';margin:48px;color:#234}article{display:inline-grid;width:29%;margin:1%}button{padding:10px;font-size:18px}input{display:block;padding:7px;margin:6px}</style>
        <h1>Витрина для проверки</h1>
        <article><a href="/product/1"><h3>Мышь беспроводная</h3></a><span>6 499 ₽</span><button>В корзину</button></article>
        <article><a href="/product/2"><h3>Мышь беспроводная Sky</h3></a><del>4 500 ₽</del><span>2 690 ₽</span><span data-product-rating>4,9 · 649 оценок</span><section data-seller="Витрина 24"><b data-seller-rating>4,4</b> · 52 отзыва</section><button onclick="this.textContent='В корзине';document.body.dataset.count=1">В корзину</button></article>
        <article><a href="/product/3"><h3>Коврик для мыши</h3></a><span>650 ₽</span><button>В корзину</button></article>
        """;
        File.WriteAllText(Path.Combine(fixture,"index.html"),html);
        File.WriteAllText(Path.Combine(fixture,"cart.html"),"""<!doctype html><meta charset="utf-8"><h1>Корзина</h1><a href="/checkout.html">Перейти к оформлению</a>""");
        File.WriteAllText(Path.Combine(fixture,"checkout.html"),"""
        <!doctype html><meta charset=utf-8><style>body{font:20px 'Segoe UI';margin:48px;color:#234}input{display:block;margin:10px;padding:8px}button{padding:16px}</style>
        <h1>Адрес доставки</h1><input placeholder="Имя получателя"><input placeholder="Телефон"><input autocomplete="street-address" placeholder="Адрес">
        <input placeholder="Промокод"><input placeholder="Код из СМС"><input placeholder="Телефон владельца карты" autocomplete="cc-number"><input type=password>
        <a href="/product/2">Мышь беспроводная Sky</a><p id=t>Итого 2 690 ₽</p><button onclick="document.body.dataset.paid=+(document.body.dataset.paid||0)+1">Оплатить</button>
        """);
        var p=new SkyPointer();
        var site=new ShopSite("Витрина","sky-store.test","/index.html?q=","/cart.html","/product/");
        var w=new ShopWindow(site,fixture);var a=new Agent(new Settings(),p){Store=w};
        using var limit=new CancellationTokenSource(65000);var ct=limit.Token;
        try{
            await w.Start(ct);
            string answer=await a.Request("найди беспроводную мышь от 2 до 3 тысяч и положи в корзину",ct);Note(answer+" active="+w.Front+" web="+w.IsCurrent);
            Require(answer.StartsWith("В корзине")&&await w.View.ExecuteScriptAsync("document.body.dataset.count")=="\"1\"","found one product at 2690 ₽");
            var review=await a.Request("проверь продавца и рейтинг",ct);
            Require(review.Contains("Витрина 24")&&review.Contains("52")&&review.Contains("649"),"distinct seller vs product ratings");
            Require(SiteReview.Inspect("https://www.ozon.ru.mirror.invalid/").Contains("Осторожно"),"mistyped site flagged");
            Destination.Save(new(){["name"]="Тест Доставки",["phone"]="000000",["city"]="Пример",["street"]="Морская",["house"]="5",["secret"]="ignored"});
            Require(!File.ReadAllText(Paths.Data("delivery.sky")).Contains("000000")&&!Destination.Read().ContainsKey("secret"),"delivery stored encrypted and limited to expected fields");
            answer=await a.Request("заполни адрес доставки",ct);Note(answer+" fixture "+new Uri(w.Location).AbsolutePath+" "+await w.View.ExecuteScriptAsync("Array.from(document.querySelectorAll('input'),i=>!!i.value)"));
            Require(await w.View.ExecuteScriptAsync("Array.from(document.querySelectorAll('input'),i=>!!i.value)")== "[true,true,true,false,false,false,false]","shipping only, skipped payment, password and SMS");
            var quote=await w.Read("payment",ct);
            Require(quote.total==2690&&quote.goods.Length==1,"verified total and item");
            await w.View.ExecuteScriptAsync("document.querySelector('#t').textContent='Итого 3 990 ₽'");
            Require((await w.Read("payment",ct,commit:quote)).error=="changed","price change blocked");
            await w.View.ExecuteScriptAsync("document.querySelector('#t').textContent='Итого 2 690 ₽'");
            async Task SimulateChoice(bool allow)
            {
                for(int i=0;i<60;i++){
                    await Task.Delay(80,ct);
                    if(Application.Current.Windows.OfType<GlassSheet>().FirstOrDefault(d=>d.IsVisible) is not {} dialog)continue;
                    await Task.Delay(220,ct);
                    if(!allow)Snapshot((FrameworkElement)dialog.Content,"Payment");
                    static IEnumerable<Button> Buttons(DependencyObject parent){
                        if(parent is Button b)yield return b;
                        for(int j=0;j<VisualTreeHelper.GetChildrenCount(parent);j++)
                            foreach(var x in Buttons(VisualTreeHelper.GetChild(parent,j)))yield return x;
                    }
                    var target=Buttons(dialog).Single(b=>b.Content?.ToString()==(allow?"Разрешить оплату":"Отмена"));
                    target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;
                }
                throw new Exception("missing payment dialog");
            }
            foreach(bool allow in new[]{false,true}){
                if(w.Site.Host!="sky-store.test"||!w.IsCurrent)throw new Exception("fixture only");
                var choice=SimulateChoice(allow);
                var result=await a.Request("оплати заказ",ct);Note(result);await choice;
                Require(await w.View.ExecuteScriptAsync("Number(document.body.dataset.paid||0)")== (allow?"1":"0"),"test payment clicks "+(allow?1:0));
            }
        }finally{a.CloseShop();p.Close();Destination.Save([]);}
    }
    static async Task CheckShops()
    {
        foreach(var site in ShopSite.Stores)
        {
            var w=new ShopWindow(site);
            using var timeout=new CancellationTokenSource(23000);
            try{
                await w.Start(timeout.Token);
                var core=w.View.CoreWebView2;
                core.NavigationStarting+=(_,e)=>Note(new Uri(e.Uri).Host+" allow="+!e.Cancel);
                core.NavigationCompleted+=(_,e)=>Note("status "+e.HttpStatusCode+" "+e.WebErrorStatus);
                try{await w.Go(site.Search("беспроводные наушники"),timeout.Token);}catch(InvalidOperationException){if(!w.IsCurrent)throw;}
                await Task.Delay(site==ShopSite.Ozon?5800:3100,timeout.Token);
                var r=await w.Read("search",timeout.Token);
                if(r.error==""&&r.items.Length==0){await Task.Delay(3600,timeout.Token);r=await w.Read("search",timeout.Token);}
                Note(site.Host+" "+r.error+" offers="+r.items.Length+" add="+r.items.Count(i=>i.canAdd)+" example "+r.items.FirstOrDefault()?.title+" "+r.items.FirstOrDefault()?.price);
                Note(await w.View.ExecuteScriptAsync("""
                  (()=>{
                    const l=document.querySelector('a[href^="/product/"],article a[href*="/detail.aspx"],a[href^="/card/"]');
                    if(!l)return ['no product'];
                    let n=l;while(n.parentElement && !n.parentElement.querySelector('a[href^="'+l.pathname.split('/').slice(0,2).join('/')+'/"]:not([href^="'+l.pathname+'"])') && n.parentElement!==document.body)n=n.parentElement;
                    const node=l.closest('article,[data-index],[data-sku]')||n;
                    return [node.tagName,node.innerText.slice(0,250),Array.from(node.querySelectorAll('a,button,[role=button]'),b=>[b.tagName,b.title,b.getAttribute('aria-label'),b.innerText.slice(0,35),b.className.slice?.(0,145),b.href?b.pathname?.slice(0,15):'',b.querySelector('svg')?.getAttribute('data-icon')]).slice(0,8)];
                  })()
                """));
            }
            catch(Exception e){Note(site.Host+" "+e.GetType().Name+" "+e.Message);}
            finally{w.Close();}
        }
    }
}
