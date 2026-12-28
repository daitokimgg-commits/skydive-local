using System.Windows;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task ExtrasCheck(){
        using var limit=new CancellationTokenSource(55000);
        var ct=limit.Token;
        var timer=new SkyCountdown();
        Require(timer.Interpret("засеки две минуты и тридцать секунд",1000)!=null&&timer.Remaining(1000)=="02:30"&&timer.Due(151000),"voice countdown");
        Require(timer.Interpret("поставь таймер на 1 час 20 минут",1000)!=null&&timer.Remaining(1000)=="1:20:00","compound duration");
        timer.Interpret("отмени таймер",2000);Require(timer.Remaining(2000)==""&&timer.Interpret("не ставь таймер",0)==null,"cancel, no negated timer");
        var history=new NoticeHistory();
        for(int i=1;i<=27;i++)history.Add(new(i+"","Telegram","Тест","Текст "+i,true),i);
        var latest=history.Recent(28);Require(latest.Length==20&&latest.First().Key=="27"&&history.Recent(3600100).Length==0,"memory-only, 20 alerts, one hour");
        Require(SpeechMix.Eligible("Dotify")&&!SpeechMix.Eligible("Discord")&&SpeechMix.Unchanged(.12f,.12f)&&!SpeechMix.Unchanged(.14f,.12f),"ducking allowlist and hand adjustment");
        Require(Controller.NoticeSpeech("переведи это сообщение").Mode=="translate","translate bound notice");
        Require(Agent.Replayable("покажи где поиск")&&!Agent.Replayable("отправь ещё раз")&&!Agent.Replayable("нажми оплатить"),"safe step only");
        var movie=new Screening("Вечер",false,Season:1,Episode:2);
        var saved=new CinemaMark(movie,"Кино",523,3000);
        Require(saved.Same(movie,"Кино",3001)&&!saved.Same(movie with{Episode=3},"Кино",3001)&&!saved.Same(movie,"Кино",6000),"resume scoped to movie, provider, duration and episode");
        foreach(int n in new[]{2,3,4}){
            var bounds=new Rect(-1920,0,1920,1080);var layout=Agent.Tiles(bounds,n);
            Require(layout.Length==n&&layout.All(x=>bounds.Contains(x)&&layout.Count(y=>y.IntersectsWith(x))==1),"layout "+n);
        }
        var config=new Settings();
        var pointer=new SkyPointer();var a=new Agent(config,pointer);
        try{
            a.CapsuleTool=s=>timer.Interpret(s,1000);
            Require((await a.Request("скаЙ, засеки три минуты",ct)).Contains("03:00"),"spoken route");
            a.Book.Remember("Telegram",["Алиса"]);
            Note(a.LearnCorrection("запомни, маяк это Алиса в телеграме")??"");
            Require(a.Book.Resolve("маяк") is [{App:"Telegram",Title:"Алиса"}],"contact alias");
            await Task.Run(a.Apps.Refresh);
            Note(a.LearnCorrection("запомни, считалка это Калькулятор")??"");
            Require(a.Apps.Resolve("считалка").Name==a.Apps.Resolve("Калькулятор").Name,"app alias");
            config.Mode=WorkMode.Preview;
            foreach(string x in new[]{"напиши доклад про пчёл","составь таблицу в экселе","подготовь презентацию о Байкале","покажи сначала кнопку отправить","собери рабочий стол для учёбы"}){
                string answer=await a.Request(x,ct);Note(x+" → "+answer);
                Require(answer.StartsWith("Создать новый файл")||answer.StartsWith("Подсветить")||answer.StartsWith("Расположить рядом"),"route "+x);
            }
            Require(Editorial.Tidy("Отчёт — проверка. Веб-сайт и формула 4−1.")=="Отчёт - проверка. Веб-сайт и формула 4−1.","user punctuation");
            string translated=await a.TranslateText("See you tomorrow","на русский",ct);
            Note(translated);Require(translated.Contains("завтра",StringComparison.OrdinalIgnoreCase),"local translation");
        }finally{a.Media.Dispose();pointer.Close();}
    }
}
