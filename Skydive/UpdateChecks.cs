using System.Windows;
using System.Windows.Controls;

namespace Skydive;

internal static partial class Diagnostics
{
    static async Task TransferChecks()
    {
        var dir=Paths.Data("Downloads");
        const string url="https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf";
        var first=await SkyDownload.Save(url,dir,_=>{},default);
        var second=await SkyDownload.Save(url,dir,_=>{},default);
        Require(first!=second&&File.ReadAllBytes(first).AsSpan().StartsWith("%PDF"u8),"PDF, unique names");
        Require(File.ReadAllText(first+":Zone.Identifier").Contains("ZoneId=3"),"internet zone");
        var ptr=new SkyPointer();var a=new Agent(new Settings(),ptr);
        var desk=new SkyDesk(a){ShowActivated=false,ShowInTaskbar=false};a.Desk=desk;
        try{
            const string page="https://sky-page.test/watch.html";
            string folder=Paths.Data("public");Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"watch.html"),"""
            <html><meta charset="utf-8"><dialog open><form method="post" onsubmit="event.preventDefault();document.title='done'">
            <input type=email required><button>Зарегистрироваться</button></form></dialog></html>
            """);
            desk.FixtureDirectory=folder;desk.Show();await desk.Browse(page,true);await Task.Delay(350);
            var core=desk.Active!.CoreWebView2;
            async Task<string> Probe(string contact)=>await core.ExecuteScriptAsync(AccessProgram()+"("+JsonSerializer.Serialize(new{url=page,origin="https://sky-page.test",contact})+")");
            string AccessProgram()=>SkyDesk.AccessProgram.Value;
            Require(await Probe("")=="\"manual\"","no signup without a configured contact");
            Require(await Probe("test@example.invalid")=="\"sent\""&&core.DocumentTitle=="done","local registration form without network");
            await core.ExecuteScriptAsync("document.querySelector('input').autocomplete='one-time-code'");
            Require(await Probe("test@example.invalid")=="\"manual\"","one-time code remains manual");
            await core.ExecuteScriptAsync("document.querySelector('dialog').innerHTML='<button onclick=\\\"document.title=123\\\">Войти и смотреть</button>'");
            Require(await Probe("")=="\"opened\"","ordinary login CTA");
            await core.ExecuteScriptAsync("document.querySelector('dialog').innerHTML='<button>Оформить подписку</button>'");
            Require(await Probe("")=="\"stop\"","no paid subscription");
        }finally{desk.Close();a.Media.Dispose();ptr.Close();}
    }

    static async Task LiveNavigation()
    {
        using var limit=new CancellationTokenSource(90000);
        var ct=limit.Token;
        var ptr=new SkyPointer();var a=new Agent(new Settings(),ptr);
        var desk=new SkyDesk(a){ShowActivated=false,ShowInTaskbar=false};a.Desk=desk;
        try{
            int ok=0;
            desk.Show();
            foreach(var (url,request) in new[]{("https://www.python.org/","поиск"),("https://www.postgresql.org/","документация"),("https://www.php.net/","документация"),("https://www.sqlite.org/","документация")}){
                await desk.Browse(url,false,ct);
                await Task.Delay(750,ct);
                var core=desk.Active!.CoreWebView2;
                if(new Uri(core.Source).Host!=new Uri(url).Host)continue;
                var args=new{mode=request=="поиск"?"search":"point",text=request,url=core.Source,keys=Agent.PageAliases(request),searchKeys=Agent.PageAliases("поиск"),commit=false};
                var result=await core.ExecuteScriptAsync(SkyDesk.PageProgram.Value+"("+JsonSerializer.Serialize(args)+")");
                using var json=JsonDocument.Parse(result);
                if(json.RootElement.TryGetProperty("ok",out _)){
                    ok++;Note(url+" · "+request+" → "+json.RootElement.GetProperty("label").GetString());
                }else Note(url+" · "+json.RootElement.GetProperty("error").GetString());
            }
            Require(ok>=2,"live public navigation, preview only "+ok);
        }finally{desk.Close();ptr.Close();a.Media.Dispose();}
    }

    static async Task UpdateChecks()
    {
        foreach(var (phrase,size,slides) in new[]{
            ("Сделай доклад про Байкал на три страницы по ГОСТу",3,false),
            ("Сделай презентацию про Байкал на двенадцать слайдов",12,true),
            ("на двух страницах",2,false),("на двадцать два слайда",22,true),("10",10,true),
            ("пять по госту",5,false),("на 7 стр.",7,false),("на 10 слайдов", -1,false),
            ("доклад про 1812 год",-1,false),("про Байкал",-1,true)})
            Require(Agent.Extent(phrase,slides,true)==size,phrase);
        Require(Agent.OfficeTitle("Сделай доклад про Байкал на три страницы по ГОСТу")=="Байкал","remove page count & style");
        Require(Agent.OfficeTitle("Сделай презентацию на 12 слайдов про Байкал с картинками")=="Байкал","remove slide count & style");
        var ptr=new SkyPointer();var cfg=new Settings();var a=new Agent(cfg,ptr);
        try{
            foreach(var (text,seek) in new[]{("Сделай доклад о Байкале","Сколько страниц"),("Подготовь презентацию про космос","Сколько слайдов"),("Напиши эссе про дружбу","Сколько страниц")}){
                a.ForgetRequest();var prompt=await a.Request(text,default);
                Require(prompt.Contains(seek)&&a.Waiting,text+" => "+prompt);
                var retry=await a.Request("0",default);
                Require(retry.Contains(seek)&&a.Waiting,"invalid extent stays in dialog");
                await a.Request("отмена",default);
                Require(!a.Waiting,"cancel brief");
            }
            foreach(var (request,kind,arg) in new[]{("выключи компьютер","shutdown","/s"),("перезагрузи ПК","restart","/r"),("перезапусти ноутбук","restart","/r")}){
                Require(Device.Parse(request)?.Kind==kind,"power parse "+request);
                var cmd=Device.PowerCommand(kind);
                Require(!cmd.UseShellExecute&&cmd.Verb==""&&cmd.ArgumentList.SequenceEqual(new[]{arg,"/t","0"}),"asInvoker, no forced close");
            }
            foreach(var command in new[]{"не выключай пк","перезагрузи страницу","перезапусти игру","как перезагрузить компьютер","напиши выключи компьютер","перезагрузи компьютер через час"})
                Require(Device.Parse(command)==null,"no power "+command);
            cfg.Mode=WorkMode.Preview;
            foreach(var (phrase,key) in new[]{("перезагрузи компьютер","Перезагрузить ПК"),("выключи пк","Завершить работу ПК"),("найди аниме Attack on Titan 2 сезон 3 серия","Атака титанов"),("найди фильм Дюна 2021","Дюна (2021)")})
            {
                a.ForgetRequest();
                var result=await a.Request(phrase,default);
                Require(result.Contains(key),phrase+" => "+result);
            }
        }finally{a.Media.Dispose();ptr.Close();}
        foreach(var (cmd,name,anime,season,episode,year) in new[]{
            ("найди аниме ван пис S02E03","Ван-Пис",true,2,3,0),
            ("включи аниме Naruto сезон два эпизод пять","Наруто",true,2,5,0),
            ("включи фильм Дюна 1984","Дюна",false,0,0,1984),
            ("найди фильм Дюна 2","Дюна: Часть вторая",false,0,0,0),
            ("найди фильм Бегущий по лезвию 2049","Бегущий по лезвию 2049",false,0,0,0),
            ("включи аниме Demon Slayer","Клинок, рассекающий демонов",true,0,0,0)}){
            var v=Cinema.Parse(cmd);
            Require(v!=null&&v.Name==name&&v.Anime==anime&&v.Year==year&&v.Season==season&&v.Episode==episode,cmd+" => "+v);
        }
        Require(Cinema.Parse("найди фигурку аниме Наруто на Озоне")==null,"shopping vs anime");
        Require(CatalogData.Titles("Дюна").Select(x=>x.Year).Distinct().Count()==2,"remake ambiguity");
        Require(CatalogData.Current.Value.Cards.All(x=>Cinema.Card(x.Url)),"all sample URLs in provider list");
        foreach(var (ask,good,bad) in new[]{
            ("логитек g102","Мышь Logitech G102 Lightsync","Ножки для мыши Logitech G102"),
            ("беспроводная мышка","Мышь беспроводная Logitech M185","Мышь проводная Logitech G102"),
            ("iPhone 15 Pro 128 ГБ","Смартфон Apple iPhone 15 Pro 128GB","Смартфон iPhone 15 Pro Max 128 ГБ"),
            ("айфон 15","Телефон Apple iPhone 15","Apple iPhone 15 защитное стекло"),
            ("Redmi Buds 5 Pro","Наушники Xiaomi Redmi Buds 5 Pro","Xiaomi Redmi Buds 5 Pro запасной чехол"),
            ("мышь g102","Мышь Logitech G102","Мышь Logitech G1020"),
            ("чехол для айфон 15","Чехол для iPhone 15","iPhone 15")
        }){
            var query=new ShopQuery(ShopSite.Ozon,ask,0,2000,false,false,false,false);
            Agent.Offer Offer(string name,int id,decimal price)=>new(ShopSite.Ozon,new("https://www.ozon.ru/product/"+id,name,price,false,true));
            var ranked=Agent.Rank(query,[Offer(bad,1,100),Offer(good,2,1600),Offer(good,3,2001)]);
            Require(ranked.Length==1&&ranked[0].Product.title==good,"exact offer "+ask+" => "+string.Join(",",ranked.Select(x=>x.Product.title)));
        }
        Require(Agent.PageAliases("документацию").Contains("docs")&&Agent.PageAliases("язык").Contains("choose language"),"real navigation labels");
        Require(Agent.CheckFacts("Масса 500 кг. Высота 123 м. Итог.","",new string(' ',110)+"123 м")=="Высота 123 м. Итог.","unsupported number removed");
        var when=new DateTimeOffset(2026,1,1,22,12,3,TimeSpan.Zero);
        Require(new Net.Observation(0,0,"",19800).Local(when).ToString("dd HH:mm")=="02 03:42","local date rollover");
        foreach(var on in new[]{true,false}){
            var saved=new Settings{TravelWeather=on,ShowWeather=on,ShowClock=!on,TwelveHour=true,ShowWeekday=true};
            saved.Save();
            var fresh=Paths.Read("sky-settings.json",new Settings());
            Require(fresh.ShowClock==!on&&fresh.ShowWeather==on&&fresh.TravelWeather==on&&fresh.TwelveHour&&fresh.ShowWeekday,"restore flags "+on);
        }
        var island=new Island{ShowActivated=false,Topmost=false};
        try{
            island.Optic.ActiveGlass=false;island.Compact(false);island.Show();
            island.Activity(true,"Слушаю «Скай»");island.UpdateWeather(new(2,-14,"Тест"),"Тест");
            async Task Shot(string name){await Task.Delay(350);Snapshot(island.Root,name);}
            await Shot("regular");Require(island.Height<98,"compact regular");
            island.Compact(true);await Shot("mini");Require(island.Height<136,"compact mini");
            island.DialSettings(new Settings{ShowWeekday=true,TwelveHour=true});await Shot("weekday");
            island.DialSettings(new Settings{ShowWeather=false,ShowClock=false});await Shot("off");
            island.Countdown("02:48");await Shot("timer");island.Countdown("");
            island.DialSettings(new Settings{ShowWeather=true,ShowClock=false});await Shot("weather");
            island.DialSettings(new Settings{ShowWeather=false,ShowClock=true});await Shot("time");
        }finally{island.Close();}
    }
}
