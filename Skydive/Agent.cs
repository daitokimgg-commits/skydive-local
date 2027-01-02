using System.Windows;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace Skydive;

internal sealed partial class Agent
{
    internal readonly Catalog Apps=new();
    internal readonly MediaHub Media=new();
    internal Action RevealPlayer=()=>{};
    internal readonly Brain Model=new();
    internal readonly LinkBridge Link;
    private readonly Settings prefs;
    private readonly SkyPointer pointer;
    internal Func<Point> Origin=()=>new Point(30,40);
    internal Action<Mood,string> State=(_,_)=>{};
    internal Action<string> Stream=_=>{};
    internal Action<string> ShowPage=_=>{};
    internal Target? LastWindow { get; set; }
    internal Target? Selected { get; set; }
    private Target? working;
    private WorkMode mode;
    private bool drive=>mode==WorkMode.Drive;
    private bool preview=>mode==WorkMode.Preview;
    private bool guide=>mode==WorkMode.Guide;
    private string history="";
    internal Agent(Settings prefs,SkyPointer pointer){Link=new LinkBridge(Model);this.prefs=prefs;this.pointer=pointer;Apps.Learned=prefs.AppNames??=new();}
    private static readonly Regex split=new(@"\s*(?:;|,?\s+(?:а\s+)?(?:потом|затем|далее|после этого)\s+|,?\s+и\s+|,\s*)(?=(?:откро[йи]|запусти|включи|нажми|кликни|выбери|прокрути|введи|напечатай|напиши|набери|покажи|нарисуй|найди|перейди|сверни|разверни|скажи|напомни|посчитай|набери|вставь)\b)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    internal static string Clean(string raw)
    {
        var s=Regex.Replace(raw.Trim(),@"^(?:(?:пожалуйста|давай|бро|ну|можешь|можно|ты можешь|хочу чтобы ты|прошу|мне)[\s,.:!-]+)+","",RegexOptions.IgnoreCase);
        s=Regex.Replace(s,@",?\s+пожалуйста[.!?\s]*$","",RegexOptions.IgnoreCase);
        return s.Trim().TrimEnd('.','!','?').Trim();
    }
    static string Arg(Match m,int index=1)=>m.Groups[index].Value.Trim(' ','«','»','"','\'','.',',','!','?');
    internal static bool StopWord(string raw)=>Catalog.Key(raw) is "стоп" or "остановись" or "хватит" or "отмена" or "отмени" or "прекрати";
    static string[] Steps(string text)
    {
        // Dictated text is data even if it contains commands.
        var parts=split.Split(text).ToList();
        var i=parts.FindIndex(t=>Regex.IsMatch(t,@"^(?:введи|напиши|напечатай|запиши|запомни|вставь|набери)\b",RegexOptions.IgnoreCase));
        if(i>=0 && i<parts.Count-1)
        {
            var sep=split.Matches(text).Cast<Match>().ToArray();
            int start=i==0?0:sep[i-1].Index+sep[i-1].Length;
            parts.RemoveRange(i,parts.Count-i);
            parts.Add(text[start..]);
        }
        if(parts.Count>12)throw new InvalidOperationException("Раздели запрос на части до 12 действий.");
        return parts.Select(Clean).Where(s=>s.Length>0).ToArray();
    }
    internal async Task<string> Run(string raw,CancellationToken cancel)
    {
        if(raw.Length>2500||raw.Any(c=>char.IsControl(c)&&c!='\n'))throw new InvalidOperationException("Введи одну команду до 2500 знаков.");
        string text=Clean(Wake.Split(raw)??raw);
        if(string.IsNullOrEmpty(text))return "Слушаю тебя.";
        working=Selected??LastWindow;
        mode=prefs.Mode;
        var parts=Steps(text);
        List<string> done=[];
        for(int i=0;i<parts.Length;i++)
        {
            cancel.ThrowIfCancellationRequested();
            stage=parts.Length>1?$"шаг {i+1} из {parts.Length}":"действие в окне";attempt=parts[i];
            if(!preview&&!guide&&parts.Length>1)
            {
                var verified=await TryCore(parts[i],cancel);
                if(verified!=null)
                {
                    done.Add(FinishStep(verified));
                    if(!verified.Success)return string.Join("\n",done);
                    if(i<parts.Length-1&&working is {Alive:true} w&&verified.Evidence.Check=="app-window")
                        await Task.Delay(w.Exe=="CalculatorApp"?460:160,cancel);
                    continue;
                }
                if(i<parts.Length-1)
                {
                    done.Add(FinishStep(ActionResult.Block("Шаг нельзя надёжно проверить. Назови его отдельно.")));
                    return string.Join("\n",done);
                }
            }
            string res=await One(parts[i],parts.Length>1,i<parts.Length-1,cancel);
            if(!string.IsNullOrWhiteSpace(res))done.Add(res);
        }
        cancel.ThrowIfCancellationRequested();
        if(working is {Alive:true})LastWindow=working;
        if(!preview)pointer.Finish(true,guide?"Вот здесь":"Готово");
        return string.Join("\n",done);
    }
    internal Func<DateTimeOffset>? DeviceTime;
    internal static string? Instant(string raw,DateTimeOffset? now=null)
    {
        string k=Catalog.Key(raw);
        return k switch
        {
            "привет" or "приветик" or "здравствуй" or "здарова" or "здорово" or "хай" or "ку" or "приветскай"=>"Привет! Слышу тебя. Что сделать?",
            "тытут" or "тыздесь" or "слышишь" or "тыслышишь" or "тыменяслышишь" or "слышишьменя" or "меняслышно"=>"Да, слышу тебя.",
            "кактебязовут" or "кто ты" or "ктоты"=>"Я Скай. Могу открыть программу, нажать кнопку или помочь с окном.",
            "спасибо" or "благодарю"=>"Всегда пожалуйста!",
            "какдела" or "какты"=>"На связи и готов помочь!",
            "скольковремени" or "которыйчас" or "время" or "сколькосейчасвремени"=>(now??DateTimeOffset.Now).ToString("Сейчас HH:mm."),
            "какаясегоднядата" or "какойсегоднядень"=>(now??DateTimeOffset.Now).ToString("Сегодня d MMMM, dddd.",CultureInfo.GetCultureInfo("ru-RU")),
            "команды" or "помощь" or "покажикоманды" or "чтоумеешь" or "чтотыумеешь" or "списоккоманд"=>
                "Обратись ко мне по имени и говори как обычно. Можешь попросить найти что-нибудь на экране, нарисовать картинку, открыть приложение или написать черновик. Если нужно уточнение, я спрошу. Дважды Esc — остановка.",
            _=>null
        };
    }

    private Target Window()
    {
        if(!prefs.AllowDesktopCommands)throw new InvalidOperationException("Команды для окон отключены.");
        if(working is not {Alive:true})throw new InvalidOperationException("Выбери программу в разделе «Программы» или сначала открой нужное окно.");
        Controls.Check(working);
        return working;
    }
    internal Func<AppEntry,CancellationToken,Task>? LaunchTransition;
    internal async Task<string> RunApp(AppEntry app,CancellationToken cancel)
    {
        mode=prefs.Mode;
        return (await Open(app,false,cancel)).Item1;
    }
    internal async Task<(string,Target?)> Open(AppEntry a,bool needWindow,CancellationToken ct)
    {
        if(preview || guide)return ($"Открыть «{a.Name}» через {a.Detail}.",null);
        if(!prefs.AllowDesktopCommands)throw new InvalidOperationException("Запуск приложений отключён.");
        State(Mood.Work,"Открываю "+a.Name);
        if(LaunchTransition!=null)await LaunchTransition(a,ct);
        var w=await Task.Run(()=>Catalog.Start(a,ct,needWindow),ct).WaitAsync(TimeSpan.FromSeconds(11),ct);
        ct.ThrowIfCancellationRequested();
        if(w==null && needWindow)throw new InvalidOperationException("Запрос на запуск отправлен, но окно не появилось. Остановился.");
        if(w!=null)
        {
            LastWindow=working=w;
            if(Selected!=null)Selected=w;
            if(needWindow)await Task.Delay(w.Exe=="CalculatorApp"?460:160,ct);
        }
        return(w==null?$"Запуск «{a.Name}» запрошен. Окно пока не видно.":$"Открыто: {a.Name}.",w);
    }

    private async Task<string> One(string raw,bool chain,bool more,CancellationToken ct)
    {
        var n=Catalog.Key(raw);
        var greet=Instant(raw,DeviceTime?.Invoke());
        if(greet!=null)return greet;
        raw=Regex.Replace(raw,@"^(?:можешь ли ты|я хочу чтобы ты|я хочу|прошу тебя|попробуй|сможешь|можешь|мог бы ты|не мог бы ты)[, ]+","",RegexOptions.IgnoreCase);
        var google=Regex.Match(raw,@"^(?:(?:открой|открыть|запусти|включи|зайди в|перейди в|найди в|поищи в|покажи)\s+(?:мне\s+)?)?(?:гугл[ае]?|гугол|google|google search|поисковик|ютуб|youtube|яндекс)(?:[,: ]+(.+))?$",RegexOptions.IgnoreCase);
        if(google.Success&&!Regex.IsMatch(raw,"хром|chrome|браузер|музык",RegexOptions.IgnoreCase))
        {
            string site=n.Contains("ютуб")||n.Contains("youtube")?"https://www.youtube.com/":n.Contains("яндекс")?"https://ya.ru/":"https://www.google.com/";
            if(google.Groups[1].Success)site+=(site.Contains("youtube")?"results?search_query=":site.Contains("ya.ru")?"search/?text=":"search?q=")+Uri.EscapeDataString(google.Groups[1].Value);
            if(!preview&&!guide)Process.Start(new ProcessStartInfo(site){UseShellExecute=true});
            return (preview||guide?"Открыть ":"Открываю ")+new Uri(site).Host;
        }
        raw=Regex.Replace(raw,@"^(?:нарисовать|рисовать|нарисуй|создай рисунок|сделай картинку|сгенерируй картинку|сделай рисунок|изобрази)(?: мне)?(?: в (?:пейнте|paint|паинте))?\s*","нарисуй ",RegexOptions.IgnoreCase);
        if(raw.Trim()=="нарисуй")raw="нарисуй что-нибудь";
        Match Match(string p)=>Regex.Match(raw,p,RegexOptions.IgnoreCase);
        Match m;
        if(n is "откройстудию" or "покажистудию" or "покажицентр"){ShowPage("home");return "Я здесь.";}
        if(n is "списокпрограмм" or "моиприложения" or "покажиприложения" or "покажипрограммы" or "чтоустановлено" or "какиепрограммыустановлены" or "какиеприложениятызнаешь")
        {
            ShowPage("apps");
            return $"В каталоге {Apps.Entries.Length} записей. Доступно для запуска или переключения — {Apps.Entries.Count(a=>a.CanRun)}.";
        }
        if(n is "настройголос" or "узнаймойголос" or "настройкиголоса"){ShowPage("voice");return "Выбери «Запомнить мой голос».";}
        if(n is "покажиуказатель" or "покажикурсор" or "гдетвойкурсор")
        {
            if(preview)return "Подсветить центр экрана.";
            var o=Origin();var screen=System.Windows.Forms.Screen.FromPoint(new((int)o.X,(int)o.Y)).WorkingArea;
            await pointer.MoveAsync(o,new Point(screen.Left+screen.Width/2,screen.Top+screen.Height/2),"Курсор Ская",true,ct,null,prefs.ReducedMotion);
            return "Показал свой курсор.";
        }
        if(n is "чтооткрыто" or "какиеокнаоткрыты" or "чтооткрытосейчас")return "Открыты: "+string.Join(", ",Win.Windows().Select(w=>w.Exe).Distinct().Take(25))+".";
        if(n is "чтотызапомнил" or "чтозапомнил" or "покажипамять")return string.Join("\n",Paths.Read<string[]>("local-memory.json",[]).DefaultIfEmpty("Память пока пуста."));
        if(n is "очистипамять" or "удалипамять" or "сотрипамять")
        {
            if(preview||guide)return "Очистить память Ская.";
            Paths.Save("local-memory.json",Array.Empty<string>());return "Память очищена.";
        }
        if((m=Match(@"^запомни[\s:]+(.+)")).Success)
        {
            if(preview||guide)return "Запомнить факт на этом ПК.";
            Paths.Save("local-memory.json",Paths.Read<string[]>("local-memory.json",[]).Append(Arg(m)).TakeLast(100));
            return "Запомнил.";
        }
        if((m=Match(@"^(?:открой|открыть|откроешь|запустить|запусти|покажи|включи|найди|переключись на|перейди в|разверни)\s+(?:мне\s+)?(?:приложение |программу |окно )?(.+)$")).Success &&
            !Regex.IsMatch(raw,@"^(?:найди|покажи (?:где|на экране|кнопку|мне где)|открой (?:поиск|заметку|эту заметку))",RegexOptions.IgnoreCase))
        {
            var name=Arg(m);
            if(name.StartsWith("сайт ",StringComparison.OrdinalIgnoreCase))name=name[5..];
            if(Regex.IsMatch(name,@"^(?:https?://)?[a-zA-Z0-9][a-zA-Z0-9.\-]*\.[a-zA-Z]{2,12}(?:/[^\s]*)?$"))
            {
                if(preview||guide)return "Открыть "+name;
                var url=new Uri(name.StartsWith("http",StringComparison.OrdinalIgnoreCase)?name:"https://"+name);
                if(!NetworkPolicy.PublicUrl(url.AbsoluteUri))throw new InvalidOperationException("Нужен публичный HTTPS-адрес.");
                await NetworkPolicy.Resolve(url.IdnHost,ct);ct.ThrowIfCancellationRequested();
                Process.Start(new ProcessStartInfo(url.AbsoluteUri){UseShellExecute=true});return "Открываю "+url.Host;
            }
            var app=Apps.Resolve(name);
            return (await Open(app,more,ct)).Item1;
        }
        if((m=Match(@"^(?:(?:поищи|найди)\s+(?:в\s+)?(?:интернете|браузере|гугле)|загугли|гугли|открой поиск по)[\s:]+(.+)$")).Success)
        {
            if(preview||guide)return "Поиск в интернете: "+Arg(m);
            Process.Start(new ProcessStartInfo("https://www.google.com/search?q="+Uri.EscapeDataString(Arg(m))){UseShellExecute=true});
            return "Открыл поиск.";
        }
        if((m=Match(@"^(?:посчитай|вычисли|сколько будет|реши)(?: в калькуляторе| на калькуляторе)?[\s:]+(.+)$")).Success)
            return await Arithmetic(Arg(m),ct);
        if((m=Match(@"^(?:в\s+)?(калькуляторе|блокноте|пейнте|браузере|телеграме|стиме|дискорде|хроме)\s+(.+)$")).Success && !chain)
        {
            var a=Apps.Resolve(Arg(m));
            working=Win.Windows().FirstOrDefault(w=>Catalog.Matches(a,w));
            if(working==null&&!guide&&!preview)await Open(a,true,ct);
            return await One(Arg(m,2),true,false,ct);
        }
        if(n is "чтонаэкране" or "чтотывидишь" or "посмотринаэкран" or "чтонамоемэкране" or "опишиокно" or "опишиэкран" or "чтоввыбранномокне" or "покажиокно" or "чтовокне" or "чтотывидишьнаэкране")
        {
            if(preview)return "Описать активное окно локально.";
            var w=Window();
            return await Describe(raw,ct);
        }
        if(await WindowAction(raw,ct) is string windowResult)return windowResult;
        if((m=Match(@"^(?:прокрути|прокрутить|пролистай|листай|скролл|скроль|скролль|мотай)(?: страницу| окно)?\s+(вниз|вверх|наверх)(?:\s+.*)?$")).Success)
        {
            if(preview)return "Прокрутить "+Arg(m);
            var w=Window();var p=Win.Center(w.Bounds);
            await Travel(w,p,guide,ct);
            if(!guide)await Task.Run(()=>Controls.Scroll(w,p,Arg(m).ToLowerInvariant()=="вниз"?-4:4,drive),ct);
            return guide?"Область прокрутки.":"Передал прокрутку "+Arg(m)+".";
        }
        if((m=Match(@"^(?:(покажи(?: мне)?(?:,? где(?: находится)?)?|где(?: находится)?|подсвети|найди кнопку|наведи(?: курсор)?)|(нажми(?:те)?|нажать|кликни|щёлкни|щелкни|выбери|жми|тыкни|тапни|отметь))\s+(?:(?:на|по|мне|в)\s+)?(?:(?:кнопк[уаеи]|пункт|вкладк[ау]|поле|значок|иконку|клавишу|цифру)\s+)?(.+)$")).Success)
        {
            var name=Arg(m,3);
            bool show=guide||m.Groups[1].Success;
            if(preview)return (show?"Показать ":"Нажать ")+name;
            if(!show&&!PolicyEngine.CanInvoke(raw,name,insidePlan))return "Уточни действие. Защищённые кнопки оставляю тебе.";
            var w=Window();Hit hit;
            if(Regex.Match(name,@"^(?:в точке\s+)?(\d{1,5})[,;: ]+(\d{1,5})$") is {Success:true} xy)
                hit=await Ui(()=>Controls.PointAt(w,new Point(int.Parse(xy.Groups[1].Value),int.Parse(xy.Groups[2].Value))),ct);
            else if(Catalog.Key(name) is "сюда" or "здесь" or "тут" or "подкурсором")
                hit=await Ui(()=>Controls.PointAt(w,Win.Mouse),ct);
            else
            {
                try{hit=await SpatialHit(w,name,ct)??await CachedButton(w,name,ct)??await Ui(()=>Controls.Find(w,name),ct);}
                catch(InvalidOperationException) when(!Controls.Secure(name) && name.Length>1)
                {
                    State(Mood.Think,"Ищу кнопку");
                    hit=await Locate(w,name,ct)??await Model.Suggest(w,name,ct)??throw new InvalidOperationException($"Не вижу «{name}» в {w.Exe}.");
                }
            }
            await Click(hit,show,ct,Controls.Risky(name),name);
            return show?$"Вот «{hit.Label}».":$"Нажал «{hit.Label}».";
        }
        if((m=Match(@"^(?:найди|поищи)\s+в\s+(телеграме|дискорде|стиме|блокноте)\s+(.+)$")).Success)
        {
            if(preview)return raw;
            var a=Apps.Resolve(Arg(m));
            working=Win.Windows().FirstOrDefault(w=>Catalog.Matches(a,w));
            if(working==null&&!guide)await Open(a,true,ct);
            return await WriteText(Arg(m,2),"поиск",ct);
        }
        if((m=Match(@"^(?:напиши|введи|запиши|напечатай|набери|вставь)(?:\s+(?:текст|фразу))?(?:\s+в\s+(поле поиска|поиск|блокнот|заметку|поле|документ))?[\s:,]+(.+)$")).Success)
        {
            var dest=Catalog.Key(Arg(m));string payload=m.Groups[2].Value.Trim(' ','«','»','"');
            if(preview)return $"Ввести «{payload}».";
            if(dest=="заметку")return Note(payload,guide);
            if(dest=="блокнот" && (working==null||!Catalog.Matches(Apps.Resolve("блокнот"),working)) && !guide)
                await Open(Apps.Resolve("блокнот"),true,ct);
            return await WriteText(payload,dest.Contains("поиск")?"поиск":"",ct);
        }
        if((m=Match(@"^(?:запиши|добавь)(?: в заметку)?[\s:]+(.+)$")).Success)return Note(Arg(m),preview||guide);
        if(n is "сохранизаметку" or "сохрани" or "откройзаметкучерезблокнот" or "откройэтузаметкувблокноте")
        {
            if(preview||guide)return "Сохранить копию заметки.";
            string file=Path.Combine(NewFolder(),"Заметка.txt");
            File.WriteAllText(file,Paths.Read("note.json",""));
            if(n.Contains("блокнот"))Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){ArgumentList={file}});
            return "Копия сохранена.\n"+file;
        }
        if((m=Match(@"^(?:в пейнте |в paint )?(?:нарисуй|рисуй|изобрази|сделай рисунок|сделай эскиз|создай картинку)[\s:]+(.+)")).Success)
            return preview||guide?"Создать рисунок и открыть его в Paint.":await CreateArt(Arg(m),false,ct);
        if(Regex.IsMatch(raw,@"^(?:построй|создай|сделай|экспортируй).*(?:3[дd]|дом|машин|пикап|джип|авто|коттедж)",RegexOptions.IgnoreCase))
            return preview||guide?"Создать GLB.":await CreateArt(raw,true,ct);
        if(chain)throw new InvalidOperationException("Не понял шаг «"+raw+"». Остановился.");
        if(preview&&Instant(raw)!=null)return Instant(raw)!;
        return await Understand(raw,ct);
    }
    private async Task<string> Converse(string raw,CancellationToken ct)
    {
        State(Mood.Think,"Думаю…");
        string hints=string.Join("; ",Paths.Read<string[]>("local-memory.json",[]).TakeLast(6));
        var ans=await Model.Ask("Ты Скай, локальный голосовой помощник на ПК Windows. Используй короткое тире - с пробелами. Без пустых вводных и повторов. Отвечай естественно по-русски в 1–3 предложениях. Веб-поиск, погода и новости доступны через встроенные функции Ская. Если нужны актуальные факты, верни единственное слово WEB_LOOKUP. Никогда не выдумывай выполненные действия или отсутствие доступа к экрану, компьютеру, интернету, окнам и приложениям. Когда цель неясна, уточни только недостающую деталь. Понимай свободную русскую речь. Если просьба неясна, задай один короткий уточняющий вопрос, не требуй шаблонных фраз. Факты владельца: "+hints[..Math.Min(620,hints.Length)],history+"\nПользователь: "+raw,ct,SearchStream);
        if(DeniesInternet(ans)){
            if(PublicQuestion(raw))return (await Online("поищи в интернете "+raw,ct))??"Что именно проверить в интернете?";
            return AskNext("У меня есть поиск по сайтам. Что именно проверить?",(n,c)=>FromFollow(n,c));
        }
        if(!ans.Contains("```"))ans=Editorial.Punctuation(ans);
        history=$"Предыдущий вопрос: {raw}\nТвой ответ: {ans}";if(history.Length>1500)history=history[..1500];
        return ans;
    }

    internal static string NewFolder()
    {
        var path=Paths.Data("Creations");
        Directory.CreateDirectory(path);
        if(new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("Папка экспорта перенаправлена.");
        string dir=Path.Combine(path,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(dir);return dir;
    }
    static string Note(string text,bool dry)
    {
        if(dry)return "Добавить в заметку: "+text;
        string old=Paths.Read("note.json","");
        Paths.Save("note.json",(old+"\n"+text).Trim());return "Добавил в заметку.";
    }
    Task? pendingWrite;
    private async Task WriteUi(Action<CancellationToken> action,CancellationToken cancel)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        var token=limit.Token;
        var worker=Task.Run(()=>action(token),token);
        _=worker.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        try{await worker.WaitAsync(token);}
        catch(OperationCanceledException)
        {
            unknownWrite=true;lastRequest="";retryAllowed=false;retryRequest="";
            if(!worker.IsCompleted)pendingWrite=worker;
            if(cancel.IsCancellationRequested)throw;
            throw new TimeoutException("Приложение не подтвердило результат. Проверь его вручную.");
        }
    }
    private static Task<T> Ui<T>(Func<T> query,CancellationToken ct)=>Task.Run(query,ct).WaitAsync(TimeSpan.FromSeconds(5),ct);
    private async Task Travel(Target w,Point p,bool show,CancellationToken ct)
    {
        if(!show)await YieldToUser(w,ct);
        State(Mood.Work,show?"Показываю":"Работаю");
        bool move=drive&&!show;
        if(move)
        {
            Win.Activate(w);
            await Task.Delay(120,ct);
            if(Win.GetForegroundWindow()!=w.Hwnd)throw new InvalidOperationException("Не получилось активировать целевое окно.");
        }
        Point last=Win.Mouse;
        uint input=Win.LastInput;
        void Physical(Point at)
        {
            if((Win.Mouse-last).Length>4 || Win.Down(1)||Win.Down(2)||Win.GetForegroundWindow()!=w.Hwnd || input!=Win.LastInput)
                throw new OperationCanceledException();
            if(!Win.SetCursorPos((int)Math.Round(at.X),(int)Math.Round(at.Y)))throw new InvalidOperationException("Windows отклонила перемещение.");
            last=at;input=Win.LastInput;
        }
        await pointer.MoveAsync(Origin(),p,mode==WorkMode.Shared?"Вместе":"Скай",show,ct,move?Physical:null,prefs.ReducedMotion);
        if(!show&&mode==WorkMode.Shared&&input!=Win.LastInput)await YieldToUser(w,ct);
    }
    private async Task Click(Hit hit,bool show,CancellationToken ct,bool explicitRisk=false,string request="")
    {
        if(!show&&Checkout.MayCharge(hit,request))throw new InvalidOperationException("Это действие может списать деньги. Остановился до оплаты.");
        if(!show&&hit.Custom&&Controls.Risky(hit.Label)&&!explicitRisk)throw new InvalidOperationException("Не могу надёжно определить нужную кнопку. Назови её точнее.");
        if(hit.Custom&&prefs.AllowVisualFallback)await Observe(hit.Window,ct);
        if(!show&&hit.Custom&&!drive&&Win.GetForegroundWindow()==hit.Window.Hwnd){
            if(Checkout.MayCharge(hit,request)||Controls.Secure(hit.Label))throw new InvalidOperationException("Защищённое действие.");
            await Ui(()=>{Controls.Validate(hit);return true;},ct);
            var prior=Win.Mouse;
            await RealTap(hit.Window,hit.Spot,"Нажимаю",ct);
            if((Win.Mouse-hit.Spot).Length<3&&mode==WorkMode.Background)Win.SetCursorPos((int)prior.X,(int)prior.Y);
            await pointer.Pulse(PointerState.Press,"Скай",115,ct);return;
        }
        await Travel(hit.Window,hit.Spot,show,ct);
        if(show)return;
        var revision=Eyes?.Revision??0;
        await RecheckPicture(hit,ct);
        await WriteUi(token=>Controls.Invoke(hit,drive,token),ct);
        if(Eyes!=null)await Eyes.After(revision,ct,200);
        await pointer.Pulse(PointerState.Press,"Скай",135,ct);
    }
    private async Task<string> WriteText(string payload,string field,CancellationToken ct)
    {
        var w=Window();
        if(w.Console || Controls.Secure(payload))throw new InvalidOperationException("Защищённое поле или консоль. Введи текст вручную.");
        var h=await Ui(()=>Controls.Find(w,field,true),ct);
        await Travel(w,h.Spot,guide,ct);
        if(guide)return "Поле ввода здесь.";
        await WriteUi(token=>Controls.Type(h,payload,drive,token),ct);
        await pointer.Pulse(PointerState.Press,"Ввод",145,ct);
        return "Ввёл текст в "+w.Exe+".";
    }
    async Task<string> Arithmetic(string expression,CancellationToken ct)
    {
        var e=expression.ToLowerInvariant();
        foreach(var (a,b) in new Dictionary<string,string>{{"плюс","+"},{"минус","-"},{"умножить на","*"},{"разделить на","/"},{"делить на","/"},{"умножить","*"},{"ноль","0"},{"один","1"},{"два","2"},{"три","3"},{"четыре","4"},{"пять","5"},{"шесть","6"},{"семь","7"},{"восемь","8"},{"девять","9"}})
            e=Regex.Replace(e,@"\b"+a+@"\b",b);
        e=Regex.Replace(e,@"\s","").Replace('×','*').Replace('÷','/');
        if(!Regex.IsMatch(e,@"^\d{1,8}[-+*/]\d{1,8}$"))throw new InvalidOperationException("Например, «посчитай 23 плюс 19».");
        if(preview||guide)return "Открыть Калькулятор и нажать "+e+"=";
        var calc=Apps.Resolve("калькулятор");
        await Open(calc,true,ct);var w=Window();
        async Task<string> Display()=>await Ui(()=>Diagnostics.CalcDisplay(w),ct);
        var before=await Display();
        foreach(var c in "C"+e+"=")
        {
            var hit=await Ui(()=>Controls.Find(w,c.ToString()),ct);
            var prior=await Display();
            await Click(hit,false,ct);
            if(char.IsDigit(c) && !(c=='0'&&prior.EndsWith(" 0")))
            {
                string after=await Display();
                for(int t=0;t<6&&!after.EndsWith(c);t++){await Task.Delay(45,ct);after=await Display();}
                if(!after.EndsWith(c))
                    throw new InvalidOperationException("Калькулятор не подтвердил ввод. Остановился.");
            }
        }
        string output=Regex.Replace(await Display(),@"^(?:Отображать как|Display is)\s*","",RegexOptions.IgnoreCase);
        return output.Length==0?"Посмотри результат в Калькуляторе.":e+" = "+output;
    }
}
