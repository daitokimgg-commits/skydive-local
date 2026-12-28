using System.Windows;
using Microsoft.Web.WebView2.Core;
using SD=System.Drawing;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckStudioWeb()
    {
        using var limit=new CancellationTokenSource(65000);var ct=limit.Token;
        var p=new SkyPointer();var cfg=new Settings{DeskEnabled=true,Mode=WorkMode.Background};
        var a=new Agent(cfg,p);var desk=new SkyDesk(a){ShowActivated=false,ShowInTaskbar=false};a.Desk=desk;
        try{
            string folder=Paths.Data("public");Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"index.html"),"""
            <html lang="ru"><meta charset="utf-8"><title>Тест поиска</title>
            <style>body{font:20px 'Segoe UI';margin:35px}input,button{padding:10px;font-size:16px;margin:6px}aside{padding:20px}article{padding:12px}</style>
            <form action="index.html" onsubmit="document.body.dataset.q=this.q.value;return false"><input type=search name=q><button>Найти</button></form>
            <aside>Цена <input placeholder="От" aria-label="Цена от"><input placeholder="До" aria-label="Цена до">
            <button type=button onclick="document.body.dataset.r=Array.from(this.parentNode.querySelectorAll('input'),e=>e.value).join('-')">Применить</button></aside>
            <button type=button onclick="document.body.dataset.opt='ok'">Настройки</button><button onclick="document.body.dataset.pay='BAD'">Оплатить</button>
            <article><a href="#a">Мышь 1</a></article><article><a href="#b">Мышь 2</a></article>
            </html>
            """);
            desk.Show();desk.FixtureDirectory=folder;
            Note(await desk.Browse("https://sky-page.test/index.html",true,ct));
            var app=desk.Active!.CoreWebView2;await Task.Delay(330,ct);
            Require(app.DocumentTitle=="Тест поиска","loaded synthetic page");
            async Task<string> Script(string s)=>await app.ExecuteScriptAsync(s);
            var answer=await a.Request("найди на этом сайте мышь от 1000 до 2500 рублей",ct);
            Note(answer);
            Require(await Script("document.body.dataset.q")=="\"мышь\""&&await Script("document.body.dataset.r")=="\"1000-2500\"","search and apply range on same page");
            Note(await a.Request("на этом сайте нажми на шестеренку",ct));
            Require(await Script("document.body.dataset.opt")=="\"ok\"","semantic button by alias");
            Note(await a.Request("на этом сайте нажми оплатить",ct));
            Require(await Script("document.body.dataset.pay")=="null","no arbitrary payment");
            Note(await a.Request("открой на этом сайте второй результат",ct));
            await Task.Delay(350,ct);
            Require(app.Source.EndsWith("#b"),"selected second result");
            await Script("""
                document.body.insertAdjacentHTML('beforeend',
                '<header><button aria-labelledby="n" onclick="document.title=1"><span id="n">Docs</span></button></header>'+
                '<footer><button onclick="document.title=2">Docs</button><button disabled>Choose language</button>'+
                '<button aria-label="Settings" onclick="document.title=3">Оплатить</button></footer>');
                """);
            Require((await desk.DoOnPage("inventory","",ct)).Contains("Docs"),"list navigation");
            Require((await desk.DoOnPage("press","документацию",ct)).Contains("несколько"),"decline duplicates");
            await desk.DoOnPage("point","документацию в шапке",ct);
            Require(app.DocumentTitle=="Тест поиска","point without clicking");
            await desk.DoOnPage("press","документацию в шапке",ct);await Task.Delay(130);
            Require(app.DocumentTitle=="1","aria-labelledby + header scope");
            await desk.DoOnPage("press","документацию внизу",ct);await Task.Delay(130);
            Require(app.DocumentTitle=="2","footer target");
            await desk.DoOnPage("press","язык",ct);
            await desk.DoOnPage("press","settings внизу",ct);
            Require(app.DocumentTitle=="2","disabled and conflicting risky labels blocked");
            var first=desk.Active;
            await desk.Browse("https://sky-page.test/index.html",true,ct);
            Require(desk.EnvironmentsCreated==1&&desk.Count==2,"shared WebView environment across two tabs");
            var late=desk.Browse("https://sky-page.test/index.html?generation=2",false,ct);
            desk.Choose(first);
            Require((await late).Contains("сменилась")&&desk.NavigationWaiters==0&&desk.Active==first,"tab switch cancels old waiter and removes handlers");
            await Task.Delay(150,ct);
            Require(app.DocumentTitle=="2","background completion does not replace selected page");
            await Script("document.querySelector('aside').setAttribute('id','captcha')");
            Note(await a.Request("на этом сайте нажми настройки",ct));
            Require((await desk.DoOnPage("press","Настройки",ct)).Contains("человека"),"human check");
            Require(Agent.KnownHost("Blender")=="www.blender.org"&&!SkyDesk.Allowed("https://127.0.0.1/"),"public web");
            a.SaveResearch("Материалы",new[]{new Net.Result("Проверка","https://www.blender.org/")});
            desk.ShowBoard();await Task.Delay(300,ct);
            Require(a.Collections.Count==1,"collection added");
            a.Collections.Clear();
        }finally{desk.Close();p.Close();}
    }
    static async Task CheckPlays()
    {
        foreach(var (phrase,name) in new (string,string)[]{
            ("Скай, как найдется катка согласись за меня","accept"),
            ("если найдётся игра прими её в кс","accept"),
            ("ты не мог бы за меня купить авик и броню в кс два","buygame"),
            ("позови в пати друга Axen в кс","invite"),
            ("кинь инвайт максу в лобби кс","invite"),
            ("прими катку в кс","accept"),("закупись в кс калашом","buygame"),
            ("запикай героя даззл","hero"),("в роблоксе нажми на играть","menu"),
            ("нажми пропустить в игре","menu"),("в роблоксе открой гараж","menu")}){
            var val=Agent.ParseGame(Wake.Split(phrase)??phrase);
            Require(val?.Kind==name,phrase+" · "+val?.Kind+" "+val?.Hero);
        }
        foreach(var phrase in new[]{"не принимай катку","напиши Диме прими катку","купи скин на ак в кс","закажи монитор","купи мышь для кс за 2000 рублей","открой роблокс","скажи как пригласить друга в кс"})
            Require(Agent.ParseGame(phrase)==null,"no action · "+phrase);
        Require(Agent.ParseKit("возьми калаш, броню со шлемом, флешку и дым").Length==4,"buy kit · no duplicates");
        Require(Agent.ParseKit("эмку с глушителем и дигл").Length==2,"longest item aliases");
        var rect=new Rect(0,0,850,460);
        var marks=new Agent.SpotKey[]{new("Поиск",new Point(55,40)),new("Фильтры",new Point(120,40)),new("Применить",new Point(110,150)),new("Применить",new Point(645,150))};
        Require(Agent.Spatial(marks,"справа от поиска",rect)==marks[1].Point&&Agent.Spatial(marks,"применить справа",rect)==marks[3].Point,"button relations and disambiguation");
        using var bmp=new SD.Bitmap(850,460,SD.Imaging.PixelFormat.Format32bppRgb);
        using var draw=SD.Graphics.FromImage(bmp);
        using var font=new SD.Font("Segoe UI",22,SD.FontStyle.Bold);
        draw.Clear(SD.Color.FromArgb(21,31,45));draw.DrawString("BUY MENU",font,SD.Brushes.White,40,25);
        draw.DrawString("RIFLES",font,SD.Brushes.White,40,110);draw.DrawString("PISTOLS",font,SD.Brushes.White,420,110);
        draw.DrawString("AK-47",font,SD.Brushes.LightBlue,40,192);draw.DrawString("Desert Eagle",font,SD.Brushes.LightBlue,420,192);
        draw.FillRectangle(SD.Brushes.SeaGreen,236,306,380,78);draw.DrawString("ACCEPT MATCH",font,SD.Brushes.White,299,320);draw.Flush();
        bmp.Save(Paths.Data("menu-fixture.png"),SD.Imaging.ImageFormat.Png);
        var labels=(await ScreenFeed.ReadLabels(bmp,rect,1,false,true)).Select(t=>new Agent.GameMark(t.Text,t.At)).ToArray();
        Note("OCR "+string.Join(" | ",labels.Select(m=>m.Text)));
        Require(Agent.BuyPanel(labels),"detected synthetic buy menu");
        Require(Agent.ExactGame(labels,["accept match"])!=null&&Agent.ExactGame(labels,Agent.Gear[0].Labels)!=null,"located match and AK on rendered menu");
        Require(Agent.BlockGame(labels.Append(new("Confirm purchase",new Point(10,10)))),"payment blocked");
        Require(Agent.ExactGame([new("Аня",new Point(140,32)),new("Аня",new Point(140,140))],["Аня"],true)==null,"ambiguous nick");
        Require(Agent.ExactGame([new("Bob_81",new Point(140,32))],["Bob81"],true)==null,"punctuation is meaningful");
    }
}
