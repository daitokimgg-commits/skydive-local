using System.Windows;

namespace Skydive;

internal static class CardStore
{
    const string FileName="payment.sky";
    internal static bool LegacyExists=>File.Exists(Paths.Data(FileName));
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
            if(!preview&&!guide)ShowPage("personal");return "Раздел «Мои данные». Реквизиты вводятся на стороне банка.";
        }
        if(Regex.IsMatch(s,@"^(?:покажи |открой |запусти )?(?:мои пароли|менеджер паролей|сохран[её]нные пароли|хранилище паролей)[.!]*$",RI)){
            if(!preview&&!guide)Passwords();return "Менеджер паролей Windows или Edge.";
        }
        bool card=Regex.IsMatch(s,@"^(?:введи|подставь|впиши|заполни|укажи).*(?:мою карту|данные карты|реквизиты карты|номер карты|банковск\w+ карт\w*)",RI);
        bool signup=Regex.IsMatch(s,@"^(?:зарег\w*|создай (?:мне )?(?:аккаунт|уч[её]тную запись)|заполни (?:форму )?регистрац)",RI);
        bool signIn=Regex.IsMatch(s,@"^(?:авторизуй\w*|выполни вход|войти в аккаунт|залогинься|войди в (?:мой )?(?:аккаунт|профиль)|войди (?:на|в) (?:озон|вб|вайлдберриз|яндекс маркет|ozon|wildberries))",RI);
        if(card)return "Используй автозаполнение браузера на странице банка. Скай не обрабатывает реквизиты.";
        if(!signup&&!signIn)return null;
        if(preview||guide)return signup?"Заполнение формы регистрации":"Вход через сохранённый профиль";
        var site=ShopSite.From(s);
        if(site==null&&Store is not {IsCurrent:true})return "В каком магазине открыть форму входа или регистрации?";
        BeforeDesktop();CloseFeed();
        var w=site!=null?await GetStore(site,ct):Store!;
        if(!w.IsCurrent)await w.Go(w.Site.Root+"/",ct);
        if(!w.IsCurrent||!w.ProtectedNavigation)return "Проверка сайта недоступна.";
        w.Activate();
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
}
