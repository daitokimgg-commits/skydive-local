using System.Security.Cryptography;
using System.Windows;

namespace Skydive;

internal static class CardStore
{
    const string FileName="payment.sky";
    internal sealed class Entry
    {
        public string Number{get;set;}="";
        public string Expiry{get;set;}="";
        public string Holder{get;set;}="";
        public override string ToString()=>Number.Length>=4?"•••• "+Number[^4..]:"Карта не добавлена";
    }
    static bool ValidNumber(string n)
    {
        if(!Regex.IsMatch(n,@"^[0-9]{13,19}$")||n.All(x=>x==n[0]))return false;
        int sum=0;
        for(int i=0;i<n.Length;i++){var digit=n[n.Length-i-1]-'0';if(i%2==1)digit*=2;sum+=digit>9?digit-9:digit;}
        return sum%10==0;
    }
    internal static void Save(string number,string expiry,string holder)
    {
        number=Regex.Replace(number,@"[ -]","");expiry=expiry.Replace(" ","");
        if(!ValidNumber(number))throw new InvalidOperationException("Проверь номер карты.");
        if(!DateTime.TryParseExact("01/"+expiry,"dd/MM/yy",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)||date.AddMonths(1)<=DateTime.Today)throw new InvalidOperationException("Укажи действующий срок в формате ММ/ГГ.");
        if(!Regex.IsMatch(holder,@"^[\p{L}\- .']{0,55}$"))throw new InvalidOperationException("Проверь имя держателя.");
        var plain=JsonSerializer.SerializeToUtf8Bytes(new Entry{Number=number,Expiry=expiry,Holder=holder.Trim()});
        try{Paths.SaveBytes(FileName,ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static Entry? Load()
    {
        if(!File.Exists(Paths.Data(FileName)))return null;
        try{
            byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(FileName)),null,DataProtectionScope.CurrentUser);
            try{
                var saved=JsonSerializer.Deserialize<Entry>(raw);
                if(saved==null||!ValidNumber(saved.Number)||!DateTime.TryParseExact("01/"+saved.Expiry,"dd/MM/yy",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)||date.AddMonths(1)<=DateTime.Today)return null;
                return saved;
            }finally{CryptographicOperations.ZeroMemory(raw);}
        }catch(Exception e)when(e is CryptographicException or JsonException or IOException){return null;}
    }
    internal static void Forget()=>File.Delete(Paths.Data(FileName));
}

internal sealed partial class Agent
{
    internal static void Passwords()
    {
        try{Process.Start(new ProcessStartInfo("msedge.exe","edge://wallet/passwords"){UseShellExecute=true});}
        catch{Process.Start(new ProcessStartInfo("control.exe","/name Microsoft.CredentialManager"){UseShellExecute=true});}
    }
    async Task<string?> PersonalTask(string s,CancellationToken ct)
    {
        string k=Catalog.Key(s);
        if(k is "моиданные" or "откроймоиданные" or "добавькарту" or "сохраникарту" or "настройкарту" or "покажимоюкарту" or "настройдоставку"){
            if(!preview&&!guide)ShowPage("personal");return "Раздел «Мои данные». Номер вводится только в защищённом поле.";
        }
        if(Regex.IsMatch(s,@"^(?:покажи |открой |запусти )?(?:мои пароли|менеджер паролей|сохран[её]нные пароли|хранилище паролей)[.!]*$",RI)){
            if(!preview&&!guide)Passwords();return "Менеджер паролей Windows или Edge.";
        }
        bool card=Regex.IsMatch(s,@"^(?:введи|подставь|впиши|заполни|укажи).*(?:мою карту|данные карты|реквизиты карты|номер карты|банковск\w+ карт\w*)",RI);
        bool signup=Regex.IsMatch(s,@"^(?:зарег\w*|создай (?:мне )?(?:аккаунт|уч[её]тную запись)|заполни (?:форму )?регистрац)",RI);
        bool signIn=Regex.IsMatch(s,@"^(?:авторизуй\w*|выполни вход|войти в аккаунт|залогинься|войди в (?:мой )?(?:аккаунт|профиль)|войди (?:на|в) (?:озон|вб|вайлдберриз|яндекс маркет|ozon|wildberries))",RI);
        if(!card&&!signup&&!signIn)return null;
        if(preview||guide)return card?"Заполнение карты на странице оплаты":signup?"Заполнение формы регистрации":"Вход через сохранённый профиль";
        var site=ShopSite.From(s);
        if(site==null&&Store is not {IsCurrent:true})return card?"Сначала открой страницу оплаты в окне магазина Ская.":"В каком магазине открыть форму входа или регистрации?";
        BeforeDesktop();CloseFeed();
        var w=site!=null?await GetStore(site,ct):Store!;
        if(!w.IsCurrent)await w.Go(w.Site.Root+"/",ct);
        if(!w.IsCurrent||!w.ProtectedNavigation)return "Проверка сайта недоступна.";
        w.Activate();
        if(card)return await FillCard(w,ct);
        var open=await w.Read("access",ct);
        if(open.ok&&!open.inCart){
            var res=await ShopClick(w,"access",ct);
            if(res.clicked)await Task.Delay(750,ct);
        }
        if(signIn){
            var result=await ShopClick(w,"login",ct);
            return result.clicked?"Передал вход на "+w.Site.Host+".":"Окно входа открыто. Выбери сохранённый профиль или пройди проверку сайта. Пароли Скай не читает.";
        }
        var form=Destination.ForForm();
        if(!form.ContainsKey("email")&&!form.ContainsKey("phone")){if(!GlassSheet.Address(prefs.Glass,w))return "Не указан телефон или почта для регистрации.";form=Destination.ForForm();}
        var details=new[]{"first","surname","name","phone","email"}.Where(form.ContainsKey).ToDictionary(key=>key,key=>form[key]);
        var reply=await w.Read("register",ct,profile:details);
        if(!reply.ok)return "Открыл сайт. Не вижу полей регистрации. Если магазин требует вход по коду, пройди проверку в его окне.";
        var done=await ShopClick(w,"signup",ct);
        return done.clicked?"Передал регистрацию на "+w.Site.Host+". Если появится проверка, заверши её на сайте.":"Заполнил полей регистрации · "+reply.count+". Проверь обязательные условия и заверши проверку сайта.";
    }
    async Task<string> FillCard(ShopWindow w,CancellationToken ct)
    {
        if(!w.IsCurrent||!w.ProtectedNavigation||!ShopSite.Stores.Contains(w.Site)||!Regex.IsMatch(new Uri(w.Location).AbsolutePath,@"^/(?:checkout|payment|pay|my/checkout|lk/basket|order)(?:/|$)",RI))return "Для карты нужна проверенная страница оплаты поддерживаемого магазина.";
        var saved=CardStore.Load();
        if(saved==null){ShowPage("personal");return "Добавь действующую карту в разделе «Мои данные».";}
        int revision=w.Revision;
        var check=await w.Read("card",ct);
        if(!check.ok||revision!=w.Revision||!w.Front)return "Нет доступной формы карты в активном окне магазина. Защищённые банковские поля заполняются на самом сайте.";
        var value=await w.Read("card",ct,profile:new(){["cc-number"]=saved.Number,["cc-exp"]=saved.Expiry,["cc-name"]=saved.Holder,["cc-exp-month"]=saved.Expiry[..2],["cc-exp-year"]="20"+saved.Expiry[3..]});
        return value.ok?"Заполнил реквизиты "+saved+". CVC и банковские коды вводятся на сайте. Оплата не выполнялась.":"Проверка полей не прошла. Платёж не выполнялся.";
    }
}
