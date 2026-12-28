namespace Skydive;
internal static partial class Diagnostics
{
    static async Task NewIntents()
    {
        var p=new SkyPointer();
        try{
            var a=new Agent(new Settings{Mode=WorkMode.Preview},p);
            int bad=0;
            async Task Expect(string text,string expected,bool fresh=true){
                if(fresh)a.ForgetRequest();
                string answer;
                try{answer=await a.Request(text,default);}
                catch(Exception e){answer="error "+e.GetType().Name;}
                bool ok=answer.Contains(expected,StringComparison.OrdinalIgnoreCase);
                if(!ok)bad++;
                Note((ok?"ok ":"MISS ")+text+" -> "+answer.Split('\n')[0][..Math.Min(106,answer.Split('\n')[0].Length)]);
            }
            await Expect("браза, включи фильм на вечер","Кино на вечер");
            await Expect("ну давай второй","Интерстеллар",false);
            await Expect("что бы нам посмотреть сегодня вечером","Кино на вечер");
            await Expect("покажи ещё варианты","Ещё три",false);
            await Expect("включи первый","Зелёная книга",false);
            await Expect("посоветуй какое-нибудь аниме на вечер","Аниме на вечер");
            await Expect("Твоё имя","включить аниме · Твоё имя",false);
            await Expect("включи аниме унесенные призраками","аниме · Унесённые призраками");
            await Expect("найди сайт для просмотра аниме и включи там Ходячий замок","аниме · Ходячий замок");
            await Expect("включи фильм Достать ножи","кино · Достать ножи");
            await Expect("посмотреть фильм «Три орешка для Золушки»","кино · Три орешка для Золушки");
            await Expect("хочу посмотреть что-нибудь смешное","Кино на вечер");
            await Expect("давай включи аниме Наруто 2 сезон 3 серию","Наруто · сезон 2 · серия 3");
            await Expect("вруби третью серию аниме Наруто","Наруто · серия 3");
            await Expect("включи фильм Дюна 2021 года на иви","Дюна (2021)");
            await Expect("включи Интерстеллар","кино · Интерстеллар");
            await Expect("у тебя есть доступ к интернету?","Проверить интернет");
            await Expect("почему ты не можешь искать в интернете?","Проверить интернет");
            await Expect("Скай, какая сегодня погода?","погоду");
            await Expect("можешь глянуть в инете когда выйдет новая версия Blender","Поиск в интернете");
            await Expect("скажи что нового в мире сегодня","Новости");
            await Expect("подскажи, кто вчера выиграл в финале чемпионата","Поиск в интернете");
            await Expect("посмотри в интернете, что такое северное сияние","Поиск в интернете");
            await Expect("скажи, какой сейчас курс доллара","Поиск в интернете");
            await Expect("найди в интернете мой пароль от сайта","личные данные");
            foreach(string non in new[]{"не включай фильм","напиши Варе включи фильм на вечер","нарисуй аниме девушку","открой папку фильмы","включи на ютубе путешествие","поставь музыку в дотифай","скачай фильм","нажми вторую кнопку","как мне включить фильм в браузере","создай файл кино.txt","покажи мне фильм на экране","поставь на паузу фильм","найди в папке фильмы видео","запусти Roblox","фильм в папке","включи музыку для вечера"}){
                if(Cinema.Parse(Language.Strip(non)) is {} unexpected){bad++;Note("MISS non-cinema "+non+" -> "+unexpected.Name);}
            }
            Require(bad==0,"natural routing, misses "+bad);
        }finally{p.Close();}
    }

    static async Task LiveWebCheck()
    {
        using var limit=new CancellationTokenSource(90000);
        var ct=limit.Token;
        var p=new SkyPointer();
        var a=new Agent(new Settings{Mode=WorkMode.Background},p);
        try{
            foreach(string request in new[]{"у тебя есть доступ к интернету?","узнай в интернете что такое солнечное затмение","какая погода в Москве сегодня","расскажи что нового в мире сегодня"}){
                var clock=Stopwatch.StartNew();
                string answer=await a.Request(request,ct);
                Note(request+" → "+answer.Replace("\n"," ")[..Math.Min(answer.Length,136)]+" · "+clock.ElapsedMilliseconds+" ms");
                Require(!answer.Contains("нет доступа",StringComparison.OrdinalIgnoreCase)&&answer.Length>24,"real network answer");
            }
        }finally{a.Media.Dispose();a.CloseDesk();p.Close();}
    }

    static async Task CatalogueCheck()
    {
        using var limit=new CancellationTokenSource(85000);var ct=limit.Token;
        var ptr=new SkyPointer();var a=new Agent(new Settings{DeskEnabled=true},ptr);
        var w=new SkyDesk(a){ShowActivated=false,ShowInTaskbar=false};a.Desk=w;
        try{
            w.Show();int verified=0;
            foreach(string name in new[]{"Иван Васильевич меняет профессию","Унесённые призраками","Наруто","Интерстеллар"}){
                var item=new Screening(name,name is "Наруто" or "Унесённые призраками");
                var options=await Cinema.Discover(item,ct);
                Note(name+" → "+string.Join(", ",options.Where(c=>!c.Search).Select(c=>c.Site+" "+c.Year)));
                if(!options.Any(x=>!x.Search))continue;
                verified++;
                var first=options.First();
                await w.Browse(first.Url,w.Active==null,ct);
                await Task.Delay(1800,ct);
                var action=await w.PlayerStep(w.Active!,first,item,false,false,false,false,ct);
                if(action.state is "moving" or "missing" or "loading"){await Task.Delay(1300,ct);action=await w.PlayerStep(w.Active!,first,item,false,false,false,false,ct);}
                if(action.state is "missing" or "loading"){
                    var labels=await w.Active!.CoreWebView2.ExecuteScriptAsync("[...document.querySelectorAll('h1,button')].map(e=>e.innerText).filter(t=>t&&/смотр|наруто|трейлер|унес|интерсте|сери|купить/i.test(t)).slice(0,6)");
                    Note(labels[..Math.Min(180,labels.Length)]);
                }
                Note(first.Site+" · read only · "+action.state+" "+action.label+" | "+w.Active!.CoreWebView2.DocumentTitle[..Math.Min(77,w.Active.CoreWebView2.DocumentTitle.Length)]);
            }
            Require(verified>=3,"live title matches "+verified);
        }finally{w.Close();ptr.Close();a.Media.Dispose();}
    }

    static async Task CheckCinema()
    {
        using var limit=new CancellationTokenSource(66000);var ct=limit.Token;
        var p=new SkyPointer();var a=new Agent(new Settings{DeskEnabled=true,Mode=WorkMode.Background},p);
        var desk=new SkyDesk(a){ShowActivated=false,ShowInTaskbar=false};a.Desk=desk;
        try{
            Require(Cinema.Card("https://wink.ru/movies/test")&&!Cinema.Card("https://wink.ru.example.test/movies/test")&&!Cinema.Card("https://okko.tv/movie/trailer")&&!Cinema.Card("https://user@wink.ru/movies/test"),"fixed provider destinations");
            string folder=Paths.Data("public");Directory.CreateDirectory(folder);Directory.CreateDirectory(Path.Combine(folder,"movies"));
            void Fixture(string rel,string markup)=>File.WriteAllText(Path.Combine(folder,rel),"""
                <!doctype html><html lang="ru"><meta charset="utf-8"><title>Орбита</title>
                <style>body{background:#0d1638;color:white;font:18px 'Segoe UI';margin:25px}button,a{color:white;background:#236acf;padding:12px;border-radius:20px;margin:10px;font-size:16px;display:inline-block}video{display:block;width:440px;height:265px}</style>
                <h1>Орбита</h1>
                """+markup+"</html>");
            Fixture("gate.html","<button data-test='media-item-btn-purchase-option' onclick='localStorage.bad=1'>Смотреть фильм</button>");
            Fixture("trail.html","<button onclick='localStorage.bad=1'>Смотреть трейлер</button>");
            Fixture("wrong.html","<script>document.title='Орбита 2';document.querySelector('h1').textContent='Орбита 2'</script><button>Смотреть фильм</button>");
            Fixture("search.html","<script>document.title='Поиск'</script><a href='/movies/wrong.html'>Орбита 2</a><a href='/movies/film.html'>Орбита</a>");
            Fixture("movies/film.html","""
                <button onclick="localStorage.bad=1">Смотреть трейлер</button>
                <button id="whole" onclick="start()">Смотреть фильм</button><video muted playsinline controls></video>
                <script>
                function start(){
                  const v=document.querySelector('video'),c=document.createElement('canvas'),g=c.getContext('2d');
                  c.width=640;c.height=380;let t=0;
                  setInterval(()=>{t+=.05;g.fillStyle='#19264b';g.fillRect(0,0,640,380);g.fillStyle='#6ccaff';g.beginPath();g.arc(322+154*Math.cos(t),190+84*Math.sin(t),52,0,7);g.fill()},40);
                  v.srcObject=c.captureStream(24);v.play();localStorage.full=1;
                }
                </script>
                """);
            Fixture("series.html","<button aria-selected='true'>Сезон 2</button><button>Серия 1</button><button>Серия 3</button>");
            desk.ScreenLog=Note;desk.FixtureDirectory=folder;desk.Show();desk.Activate();
            CinemaPage Page(string path)=>new("Тест","https://sky-page.test/"+path+".html",path=="search");
            var item=new Screening("Орбита",false);
            foreach(var pair in new[]{("trail","trailer"),("gate","gate"),("wrong","missing"),("series","launch")}){
                var link=Page(pair.Item1);
                await desk.Browse(link.Url,desk.Active==null,ct);
                await Task.Delay(180,ct);
                var hit=await desk.PlayerStep(desk.Active!,link,pair.Item1=="series"?item with{Season=2,Episode=3}:item,false,false,false,false,ct);
                Require(hit.state==pair.Item2&&(pair.Item1!="series"||hit.label=="серия 3"),pair.Item1+" / "+hit.state+" / "+hit.label);
            }
            await desk.Active!.CoreWebView2.ExecuteScriptAsync("localStorage.clear()");
            string result=await desk.Screen(item,[Page("gate"),Page("search")],Note,ct);
            Note(result);
            var app=desk.Active!.CoreWebView2;
            var click=await app.ExecuteScriptAsync("[localStorage.bad||'safe',localStorage.full||'no',document.querySelector('video')?.currentTime]");
            Note("player state "+click);
            Require(result.StartsWith("Идёт")&&click.Contains("\"safe\",\"1\""),"fallback, matching card, safe click, verified playback");
        }finally{desk.Close();p.Close();a.Media.Dispose();}
    }
}
