namespace Skydive;

internal sealed partial class Agent
{
    internal ShopWindow? Store;
    internal void CloseShop(){if(Store is {Dead:false})Store.Close();Store=null;}
    ShopQuery? lastShop;
    ShopItem[] offers=[];
    long listed;
    static string ShopError(string code)=>code switch{
        "human"=>"Проверка сайта ещё не пройдена. Корзину повторно не менял.",
        "blocked"=>"Магазин ограничил доступ. Могу поискать в другом магазине.",
        "total"=>"Не вижу однозначную сумму к оплате. Платёж не выполнял.",
        "goods"=>"Сайт не показал состав заказа. Не стал оплачивать.",
        "unfocused"=>"Изменилось активное окно. Остановился.",
        "origin" or "changed"=>"Изменились страница, товар или сумма. Остановился.",
        "obscured"=>"Кнопка перекрыта. Закрой всплывающее окно магазина.",
        "multiple" or "manual"=>"Не смог однозначно определить кнопку заказа. Страница оставлена открытой.",
        _=>"Не нашёл доступную кнопку на странице. Оставил её открытой."
    };
    internal async Task<ShopWindow> GetStore(ShopSite site,CancellationToken ct)
    {
        if(Store!=null&&!Store.Dead&&Store.Site==site)return Store;
        CloseShop();offers=[];lastShop=null;compared=[];
        Store=new ShopWindow(site){GlassEnabled=prefs.Glass};Store.Optic.ActiveGlass=prefs.Glass;
        try{await Store.Start(ct);return Store;}
        catch{CloseShop();throw;}
    }
    internal async Task<ShopReply> ShopClick(ShopWindow w,string kind,CancellationToken ct,ShopItem? item=null)
    {
        var hit=await w.Ready(kind,ct,item,2200,Progress);
        if(!hit.ok||hit.inCart)return hit;
        var rev=w.Revision;
        if(kind=="payment"){
            if(!GlassSheet.Payment(w.Site.Host,hit,prefs.Glass,w,ct))return new(){error="denied"};
            ct.ThrowIfCancellationRequested();w.Activate();await Task.Delay(130,ct);
        }
        if(!w.IsCurrent||w.WindowState==System.Windows.WindowState.Minimized||rev!=w.Revision)return new(){error="unfocused"};
        var point=w.Spot(hit);
        bool show=w.Front;
        if(show)await pointer.MoveAsync(Origin(),point,kind=="payment"?"Оплата":"Скай",false,ct,null,prefs.ReducedMotion);
        if(!w.IsCurrent||w.Revision!=rev||w.WindowState==System.Windows.WindowState.Minimized||(w.Spot(hit)-point).Length>2)return new(){error="changed"};
        var result=await w.Read(kind,ct,item,hit);
        if(show&&result.clicked)await pointer.Pulse(PointerState.Press,"Скай",120,ct);else pointer.Dismiss();
        return result;
    }
    static double Relevance(ShopItem p,string text)
    {
        static string Fold(string s)=>Regex.Replace(s.ToLowerInvariant().Replace('ё','е'),@"[^a-z0-9а-я]","").Replace("блютуз","bluetooth").Replace("тайпси","typec").Replace("вайфай","wifi").Replace("юсб","usb").Replace("логитеч","logitech").Replace("логитек","logitech").Replace("рейзер","razer").Replace("эппл","apple").Replace("клаву","клавиатура").Replace("телик","телевизор").Replace("моник","монитор").Replace("кроссы","кроссовки").Replace("мышк","мыш").Replace("мышь","мыш").Replace("мыши","мыш");
        static string Stem(string word)=>word.Length<=4?word:Regex.Replace(word,"(?:ые|ие|ий|ый|ую|ая|ый|ой|ое|ее|ию|яя|ов|ев|ам|ом|ами|ку|а|у|ы|и|я)$","");
        var parts=Regex.Split(ProductText(text),@"[^\p{L}\d]+").Select(Fold).Where(t=>t.Length>=2&&!Regex.IsMatch(t,"^(?:или|для|на|под|как|без|по|чтобы|со|от|цвета|который|типа|мне|до)$")).Select(Stem).Distinct().ToArray();
        string title=Fold(ProductText(p.title));
        return parts.Length==0?0:parts.Count(word=>title.Contains(word))/(double)parts.Length;
    }
    static string ShowOffers(IEnumerable<ShopItem> entries)=>string.Join("\n",entries.Take(4).Select((p,i)=>(i+1)+". "+p.title[..Math.Min(p.title.Length,86)]+" · "+p.price.ToString("0.##")+" ₽"+(p.conditional?" со скидкой по карте":"")+(p.itemRating>0?$" · ★ {p.itemRating:0.##}":"")+(p.seller!=""?" · "+p.seller:"")));
    internal async Task<string?> Shopping(string input,CancellationToken ct)
    {
        if(Regex.IsMatch(input,@"^(?:открой |запомни |изменить |измени |настрой |поменяй |укажи |сохрани )?(?:мой )?адрес (?:для )?доставки[!.?]*$",RI)){
            if(preview||guide)return "Адрес доставки";
            return GlassSheet.Address(prefs.Glass)?"Сохранил адрес в твоём профиле Windows.":"Закрыл настройки доставки.";
        }
        var active=Store is {Dead:false}?Store.Site:null;
        var q=ShopQuery.Parse(input,active);
        var openChoice=Regex.Match(input.Trim(),@"^(?:покажи|открой|зайди в)\s+(?:товар |вариант |карточку )?(перв\w*|втор\w*|трет\w*|четв\w*|[1-4])(?: вариант| товар| карточку)?[.!]?$",RI);
        if(openChoice.Success&&compared.Length>0&&lastShop!=null&&Environment.TickCount64-listed<300000){
            var pick=ShopQuery.Parse("добавь "+openChoice.Groups[1].Value,lastShop.Site);
            if(pick!=null)return preview||guide?"Карточка товара":await UseOffer(pick.Choice-1,pick with{Basket=false},ct);
        }
        if(active!=null&&offers.Length>0&&lastShop!=null&&Environment.TickCount64-listed<300000){
            var pick=Regex.Match(input.Trim(),@"^(?:а |тогда |давай )?(перв\w*|втор\w*|трет\w*|четв[её]рт\w*|[1-4])(?: вариант| товар)?[.!]?$",RI);
            if(pick.Success&&lastShop.Basket)q=ShopQuery.Parse("добавь "+pick.Groups[1].Value,active);
            if(q==null&&Regex.IsMatch(input,@"^(?:а |тогда |теперь )?(?:до |от \d|максимум |дешевле |не дороже |в пределах )",RI))
                q=ShopQuery.Parse("найди "+lastShop.Text+" "+Regex.Replace(input,@"^(?:а |тогда |теперь )","",RI),active);
        }
        if(q==null)return null;
        if(lastShop!=null&&Environment.TickCount64-listed<300000&&q.Text==lastShop.Text&&q.Sources.Length==0&&lastShop.Sources.Length>0&&ShopSite.From(input)==null)
            q=q with{Sources=lastShop.Sources,ByPrice=lastShop.ByPrice,Exclude=lastShop.Exclude,Rating=lastShop.Rating};
        if(q.High>0&&q.Low>q.High)return "Нижняя цена больше верхней. Какой нужен диапазон?";
        if(q.Text.Length>260)return "Сократи описание товара до 260 символов.";
        if(preview||guide)return "Магазин · "+q.Site.Name+" · "+q.Text+" "+q.Range+(q.Basket?" · в корзину":"")+(q.Delivery?" · доставка":"")+(q.Pay?" · оплата с разрешения":"");
        BeforeDesktop();CloseFeed();
        try{
            if(q.Text.Length>0&&q.Sources.Length>1)return await CompareStores(q,ct);
            if(compared.Length>0&&q.Text==""&&q.Basket&&!q.OpenBasket)
                return await UseOffer(Math.Max(0,q.Choice-1),q,ct);
            return await ShopWork(q,ct);
        }
        catch(Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException){return "Для окна магазина нужен Microsoft Edge WebView2 Runtime. Запусти обновлённый установщик.";}
        catch(TimeoutException){return "Сайт долго не отвечает. Повторно на кнопки не нажимал.";}
        catch(ObjectDisposedException){return "Окно магазина закрыто.";}
    }
    async Task<string> ShopWork(ShopQuery q,CancellationToken ct)
    {
        if(q.Text==""&&!q.OpenBasket&&!q.Pay&&!q.Delivery&&(offers.Length==0||Store?.Site!=q.Site||Environment.TickCount64-listed>300000))
            return AskNext("Что положить в корзину и сколько можно потратить?",(s,c)=>ShopWork(ShopQuery.Parse("добавь в корзину "+s,q.Site)??q,c));
        State(Mood.Work,"Открываю "+q.Site.Name);
        var w=await GetStore(q.Site,ct);w.Activate();
        if(q.OpenBasket){
            await w.Go(q.Site.Root+q.Site.BasketUrl,ct);
            var view=await w.Ready("page",ct,notice:Progress);
            return view.ok?"Открыл корзину · "+q.Site.Name+".":ShopError(view.error);
        }
        string message="";
        ShopItem? selected=null;
        if(q.Text!="")
        {
            offers=[];compared=[];lastShop=q;
            Progress("Ищу в "+q.Site.Name+" · "+q.Range);
            await w.Go(q.Site.Search(ProductText(q.Text)),ct);
            var results=await w.Ready("search",ct,timeout:10500,notice:Progress);
            if(!results.ok)return ShopError(results.error);
            if(results.items.Length==0)return "Открыл поиск "+q.Site.Name+". Не вижу доступных карточек с ценой.";
            offers=Rank(q,results.items.Select(p=>new Offer(q.Site,p))).Select(x=>x.Product).ToArray();
            if(offers.Length==0&&q.Arrival!="")return ChoiceText(q,[]);
            if(offers.Length==0)return "На странице не вижу вариантов по описанию «"+q.Text+"» "+q.Range+".";
            listed=Environment.TickCount64;
            compared=offers.Select(p=>new Offer(q.Site,p)).ToArray();SaveComparison(q,q.Site.Name);
            if(!q.Basket)return q.Site.Name+" · "+q.Range+"\n"+CompareText();
            if(!Automatic(offers[0],q))
                return "Нашёл похожие варианты. Назови номер для корзины.\n"+ShowOffers(offers);
            selected=offers[0];
        }
        else if(q.Basket){
            if(offers.Length==0||Environment.TickCount64-listed>300000||lastShop==null||lastShop.Site!=q.Site)return "Список устарел. Какой товар найти?";
            if(q.Choice>offers.Length)return "Такого номера в списке нет.";
            selected=offers[Math.Max(q.Choice-1,0)];q=q with{Low=lastShop.Low,High=lastShop.High};
        }
        if(selected!=null){
            string row=selected.title+" · "+selected.price.ToString("0.##")+" ₽";
            if(selected.conditional&&q.High>0&&(q.Pay||q.Delivery))return "Цена «"+row+"» зависит от способа оплаты. Нужна обычная цена из карточки.";
            Progress("Проверяю цену и товар");
            bool detail=!selected.canAdd&&!selected.inCart;
            if(detail)await w.Go(selected.url,ct);
            var added=await ShopClick(w,detail?"detail":"add",ct,selected);
            if(!detail&&!added.clicked&&!added.inCart&&added.error is "missing" or "obscured"){
                detail=true;await w.Go(selected.url,ct);added=await ShopClick(w,"detail",ct,selected);
            }
            if(detail&&!added.clicked&&!added.inCart&&added.error=="missing")return "Открыл «"+row+"». В карточке не совпали условия или нужно выбрать вариант.";
            if(added.inCart)message="Уже в корзине · "+row+".";
            else if(!added.clicked)return ShopError(added.error);
            else{
                await Task.Delay(420,ct);
                var verify=await w.Ready(detail?"detailAdded":"added",ct,selected,3600,Progress);
                if(!verify.inCart)return "Нажал кнопку корзины для «"+row+"». Магазин не подтвердил добавление. Второй раз не нажимал.";
                message="В корзине · "+row+"."+(selected.conditional?" Это цена с картой или кошельком. Обычная может отличаться.":"");
            }
            if(!q.Delivery&&!q.Pay)return message+"\n"+SiteReview.Seller(selected);
        }
        if(q.Delivery||q.Pay){
            if(!w.IsCurrent||!Regex.IsMatch(new Uri(w.Location).AbsolutePath,@"checkout|basket|order|delivery|cart|address",RI))
                await w.Go(q.Site.Root+q.Site.BasketUrl,ct);
            var page=await w.Ready("page",ct,notice:Progress);
            if(!page.ok)return ShopError(page.error);
            if(Regex.IsMatch(new Uri(w.Location).AbsolutePath,@"basket|cart",RI)){
                string from=w.Location;
                var clicked=await ShopClick(w,"checkout",ct);
                if(clicked.clicked){
                    await WaitUntil(()=>w.Location!=from||w.Dead,ct,3500);
                    await Task.Delay(380,ct);
                    var current=await w.Ready("page",ct,notice:Progress);
                    if(!current.ok)return ShopError(current.error);
                }
                else if(clicked.error!="manual")return ShopError(clicked.error);
            }
            if(!w.IsCurrent)return ShopError("origin");
            if(q.Delivery&&(!q.Pay||selected!=null)){
                var profile=Destination.ForForm();
                if(profile.Count==0){
                    if(!GlassSheet.Address(prefs.Glass,w))return message+" Адрес не указан.";
                    profile=Destination.ForForm();
                }
                var form=await w.Read("delivery",ct,profile:profile);
                if(!form.ok)return (message+" Открыл оформление. Пока не вижу доступных полей доставки. Если магазин просит войти или выбрать пункт на карте, сделай это в окне.").Trim();
                message+=" Заполнил полей доставки · "+form.count+".";
                if(form.conflict>0)return message+" На сайте уже есть другие данные, я их сохранил без изменений.";
                if(!q.Pay)return message.Trim();
                await Task.Delay(550,ct);
            }
            if(q.Pay){
                if(!w.IsCurrent||!Regex.IsMatch(new Uri(w.Location).AbsolutePath,@"checkout|basket|order|cart|payment",RI))return message+" Оформление ещё не открыто.";
                var receipt=await ShopClick(w,"payment",ct);
                if(receipt.error=="denied")return "Платёж отменён.";
                if(!receipt.clicked)return (message+" "+ShopError(receipt.error)).Trim();
                return "Передал заказ магазину один раз. Проверь статус оплаты на странице.";
            }
        }
        return message.Trim();
    }
}
