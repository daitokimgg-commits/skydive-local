using System.Windows.Automation;
namespace Skydive;

internal static class SiteReview
{
    internal static string Inspect(string url)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||!Regex.IsMatch(uri.Scheme,"^https?$"))return "Не смог определить веб-адрес. Назови ссылку целиком.";
        var host=uri.IdnHost;
        var notes=new List<string>();
        bool known=ShopSite.Stores.Any(s=>s.Owns(url));
        if(uri.Scheme!="https")notes.Add("без HTTPS");
        if(uri.UserInfo!="")notes.Add("посторонний текст перед адресом");
        if(!uri.IsDefaultPort)notes.Add("нестандартный порт");
        if(uri.HostNameType!=UriHostNameType.Dns)notes.Add("числовой адрес вместо домена");
        if(host.Contains("xn--"))notes.Add("международное имя, проверь похожие буквы");
        if(!known&&Regex.IsMatch(host,@"(?:ozon|oz0n|wildberries|wildberrles|w[il1]ldberries|market[-.]yandex|yandex[-.]market)",RegexOptions.IgnoreCase))notes.Add("адрес отличается от поддерживаемого магазина");
        return host+" · "+(notes.Count>0?"Осторожно, "+string.Join(", ",notes)+". Не подставляю данные.":known?"HTTPS, домен совпадает с магазином.":"В адресе нет явных признаков подмены. Это не гарантия безопасности.")+" Проверил только написание адреса.";
    }
    internal static string Seller(string name,decimal stars,int votes,bool verified,string legal,decimal product,int productVotes)
    {
        static string Score(decimal n,int votes)=>n is >0 and <=5?$"{n:0.##} из 5"+(votes>0?" · оценок "+votes:""):"рейтинг не указан";
        string text="Продавец · "+(string.IsNullOrWhiteSpace(name)?"имя не видно":name)+" · "+Score(stars,votes);
        if(verified)text+=" · на сайте есть отметка проверки";
        if(!string.IsNullOrEmpty(legal))text+=" · "+legal;
        text+="\nТовар · "+Score(product,productVotes);
        if(stars is >0 and <4)text+="\nОсторожно, рейтинг продавца ниже 4.";
        else if(votes is >0 and <10)text+="\nУ продавца мало оценок.";
        if(stars==0||string.IsNullOrWhiteSpace(name))text+="\nНадёжность продавца не подтверждена.";
        return text;
    }
    internal static string Seller(ShopItem p)=>Seller(p.seller,p.sellerRating,p.sellerVotes,p.verifiedSeller,p.legal,p.itemRating,p.itemVotes);
    internal static string Seller(ShopReply p)=>Seller(p.seller,p.sellerRating,p.sellerVotes,p.verifiedSeller,p.legal,p.itemRating,p.itemVotes);
    internal static string? BrowserUrl(Target w)
    {
        if(!Regex.IsMatch(w.Exe,@"^(?:msedge|chrome|brave|firefox|browser|opera|vivaldi)$",RegexOptions.IgnoreCase)||!w.Alive)return null;
        var root=AutomationElement.FromHandle(w.Hwnd);
        var c=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
        foreach(AutomationElement e in root.FindAll(TreeScope.Descendants,c)){
            try{
                if(e.Current.IsOffscreen||e.Current.BoundingRectangle.Height<190||e.Current.BoundingRectangle.Width<w.Bounds.Width*.5)continue;
                if(e.TryGetCurrentPattern(ValuePattern.Pattern,out var p)&&((ValuePattern)p).Current.Value is {} url&&Regex.IsMatch(url,@"^https?://",RegexOptions.IgnoreCase))return url;
            }catch(ElementNotAvailableException){}
        }
        return null;
    }
}
internal sealed partial class Agent
{
    async Task<string?> ReviewSite(string s,CancellationToken ct)
    {
        if(!Regex.IsMatch(s,@"^(?:проверь|оцени|покажи|какой|посмотри|узнай|проверить|насколько|глянь|а |стоит ли доверять|можно ли доверять).*(?:продав|рейтинг|сайт|ссылку|магазин|безопасн|отзыв|над[её]жн|https?://)",RI))return null;
        if(preview||guide)return "Проверить домен, продавца и рейтинг";
        if(Regex.Match(s,@"(?:https?://|www\.)[^\s<>]+",RI) is {Success:true} url)
            return SiteReview.Inspect((url.Value.StartsWith("www.",StringComparison.OrdinalIgnoreCase)?"https://":"")+url.Value.TrimEnd('.','?',','));
        if(Store is {IsCurrent:true} store){
            if(Regex.IsMatch(s,@"продав|отзыв|рейтинг|магазин",RI)&&offers.Length>0&&lastShop?.Site==store.Site&&!store.Site.IsProduct(store.Location)){
                int i=Regex.IsMatch(s,@"втор|\b2\b",RI)?1:Regex.IsMatch(s,@"трет|\b3\b",RI)?2:0;
                if(i>=offers.Length)return "Нет такого товара в списке.";
                var item=offers[i];
                if(item.seller!=""&&item.sellerRating>0)return store.Site.Host+" · "+item.title+"\n"+SiteReview.Seller(item);
                if(store.Site.IsProduct(item.url)){
                    BeforeDesktop();await store.Go(item.url,ct);await Task.Delay(1300,ct);
                }
            }
            if(!store.ProtectedNavigation)return "Проверка сайта недоступна. Данные не заполняю.";
            var rating=await store.Ready("review",ct,notice:Progress);
            if(!rating.ok)return ShopError(rating.error);
            return store.Site.Host+" · HTTPS, включена проверка SmartScreen.\n"+SiteReview.Seller(rating);
        }
        var active=working??LastWindow;
        var link=active==null?null:await Ui(()=>SiteReview.BrowserUrl(active),ct);
        return link==null?"Пришли ссылку для проверки или открой товар через поиск Ская.":SiteReview.Inspect(link);
    }
}
