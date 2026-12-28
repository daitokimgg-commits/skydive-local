using System.Runtime.InteropServices;
using System.Windows;
using Forms=System.Windows.Forms;
namespace Skydive;

internal sealed partial class Agent
{
    string previousIntent="",failure="",stage="",attempt="";
    long correctionUntil,failedAt;
    bool retryAllowed;
    Target? failedWindow;
    static readonly Regex RepeatStep=new(@"^(?:повтори (?:только )?(?:последний |этот |неудачный )?(?:шаг|действие)|попробуй этот шаг снова|почему (?:не (?:вышло|сработало|получилось)|ты (?:не смог|остановился))|что (?:пошло не так|случилось с задачей)|на ч[её]м остановился)[?.!]*$",RI);
    internal void StepName(string caption){if(caption.Length>0)stage=caption;}
    internal static bool Replayable(string s)
    {
        if(Regex.IsMatch(s,@"\b(?:отправ|куп|удал|заказ|оплат|корзин|плат|подтверд|введи|пиши|добав|замени|отключ|перемест|созда)|[;\n]|(?:и |потом |затем )(?:откро|закро|введ|наж|найд|запусти|включ)",RI))return false;
        return Regex.IsMatch(s,@"^(?:погода|какая погода|найди (?:в интернете|на сайте)|поищи |новости|загугли|переведи выделенное|покажи где |подсвети |покажи сначала |опиши экран|найди кнопку |где кнопка |найди папку |сколько стоит|что на экране|открой (?:папку|окно) |включи фильм)",RI);
    }
    void Failed(string message)
    {
        failure=message.Split('\n')[0];if(failure.Length>170)failure=failure[..170]+"…";
        failedAt=Environment.TickCount64;failedWindow=working;retryAllowed=Replayable(attempt);
        failedStage=string.IsNullOrWhiteSpace(stage)?"выполнение просьбы":stage;
        retryRequest=retryAllowed?attempt:"";
    }
    string failedStage="",retryRequest="";
    async Task<string> TraceRequest(string raw,CancellationToken ct)
    {
        string clean=Language.Strip(Wake.Split(raw)??raw);
        if(RepeatStep.IsMatch(clean)){
            if(failure==""||Environment.TickCount64-failedAt>300000)return "За последние пять минут нет сохранённой ошибки.";
            if(!Regex.IsMatch(clean,"^(?:повтори|попробуй)",RI))
                return $"Остановился на шаге «{failedStage}». {failure} "+(retryAllowed?"Скажи «повтори шаг».":"Не буду дублировать действие. Проверь результат и скажи, что делать дальше.");
            if(unknownWrite||!retryAllowed)return "Для этого шага нужен новый запрос, чтобы не повторить уже выполненное действие.";
            if(failedWindow!=null&&Regex.IsMatch(retryRequest,"кнопк|экран|выдел|подсвет|покажи где",RI)&&(!failedWindow.Alive||failedWindow.Hwnd!=(Selected??LastWindow)?.Hwnd))return "Активное окно изменилось. Покажи нужное окно и повтори просьбу.";
            raw=retryRequest;clean=raw;retryAllowed=false;continuation=null;waitingApp=null;
        }
        attempt=clean;stage="разбор запроса";
        try{
            string result=await RequestCore(raw,ct);
            if(LastStep==null&&Regex.IsMatch(result,@"^(?:Не (?:вижу|наш[её]л|смог|получилось|удалось|получил|открыл|распознал)|Ошибка|Остановился|Нет доступа|Кнопка .*исчезла|Сайт долго)",RI))Failed(result);
            else if(retryRequest==raw){failure="";retryRequest="";}
            return result;
        }catch(Exception e)when(!ct.IsCancellationRequested){
            Failed(e is InvalidOperationException or TimeoutException?e.Message:"Приложение не подтвердило результат.");
            throw;
        }finally{
            if(!Regex.IsMatch(clean,@"^(?:нет[, ]|не то|запомни|отмена|почему )",RI)){
                var launch=Regex.Match(clean,@"^(?:открой|запусти|включи|покажи окно) (?:приложение |программу )?([^,:;!?]{2,52})[.!?]?$",RI);
                previousIntent=launch.Success?launch.Groups[1].Value:"";
                if(previousIntent==""&&Regex.IsMatch(clean,@"^(?:напиши|отправь|передай|сообщи) ",RI)){
                    try{previousIntent=MessageParser.Parse(clean)?.Person??"";}catch{}
                }
                correctionUntil=Environment.TickCount64+100000;
            }
        }
    }
    internal string? LearnCorrection(string line)
    {
        if(Regex.IsMatch(line,@"^забудь (?:мои )?(?:названия программ|названия приложений|псевдонимы приложений)$",RI)){
            if(!preview&&!guide){prefs.AppNames.Clear();prefs.Save();}
            return "Псевдонимы приложений сброшены.";
        }
        var save=Regex.Match(line,@"^(?:запомни[ ,]+(?:что )?|когда я говорю |называй )(?:(?:контакт|приложение|программу) )?(.{2,48}?)(?:\s+это\s+|\s*[-—=]\s*|,?\s+(?:имею в виду|я имею в виду|значит) )(.{2,85})$",RI);
        var fix=Regex.Match(line,@"^(?:(?:нет|не то|не туда)[, ]+)?(?:я (?:имел|имела|имею) в виду|я про|имел в виду|я говорил про|я хотел открыть)\s+(.+)$",RI);
        if(!save.Success&&!fix.Success)return null;
        string label=save.Success?save.Groups[1].Value:Environment.TickCount64<correctionUntil?previousIntent:"";
        string value=(save.Success?save.Groups[2].Value:fix.Groups[1].Value).Trim(' ','«','»','"','.',',');
        label=label.Trim(' ','«','»','"',',');
        if(label.Length is <2 or >45||value.Length>90||value.Contains("://"))return "Скажи оба названия, например «запомни, синяя музыка это Dotify».";
        var channel=MessageParser.Channel(value);
        string actual=Regex.Replace(value,@"(?:^|\s+)(?:из |в |на )?(?:телеграм\w*|телег[аиуе]|тг|дискорд\w*|дс|telegram|discord)(?=\s|$)"," ",RI).Trim();
        if(actual==""&&channel!="")actual=label;
        var matches=Book.Resolve(actual,channel);
        if(channel!=""&&matches.Length==0&&actual==label&&Catalog.Alias(value) is "telegram" or "discord")channel="";
        var apps=Apps.Search(value,6).Where(a=>a.CanRun&&!a.NeedsCheck&&(a.Key==Catalog.Key(value)||a.Key==Catalog.Alias(value)||a.ProcessKey==Catalog.Alias(value))).DistinctBy(a=>a.Key).ToArray();
        if(matches.Length==1&&(channel!=""||apps.Length==0)){
            var c=matches[0];
            if(!preview&&!guide){Book.Remember(c.App,[c.Title],label);pending=null;drafted=null;waitingApp=null;continuation=null;}
            return $"«{label}» теперь означает «{c.Title}» в {c.App}.";
        }
        if(channel==""&&apps.Length==1){
            if(!preview&&!guide){prefs.AppNames[Catalog.Key(label)]=apps[0].Name;prefs.Save();waitingApp=null;continuation=null;}
            return $"«{label}» теперь означает {apps[0].Name}.";
        }
        return "Не смог однозначно сопоставить название. Укажи точное имя из «Программ» или имя чата вместе с мессенджером.";
    }
    async Task<string?> PreviewButton(string original,CancellationToken ct)
    {
        var prefix=Regex.Match(original,@"\b(?:сначала покажи|покажи (?:мне )?сначала|покажи (?:мне )?без (?:нажатия|клика)|подсвети без клика)[ ,:]*(?:(?:куда нажм[её]шь|где находится|где|нажать|нажми|кликни|ты нажм[её]шь|на|кнопк[уа]|значок|иконку|мне)\s+)*(.*)$",RI);
        if(!prefix.Success)return null;
        var label=prefix.Groups[1].Value.Trim(' ','.','?');
        if(label=="")return "Какую кнопку подсветить?";
        if(preview)return "Подсветить «"+label+"» без нажатия.";
        stage="поиск кнопки";BeforeDesktop();var w=Window();
        
        Hit? hit=await SpatialHit(w,label,ct)??await CachedButton(w,label,ct);
        if(hit==null)try{hit=await Ui(()=>Controls.Find(w,label),ct);}catch(InvalidOperationException){}
        hit??=await Locate(w,label,ct);
        if(hit==null)return "Не вижу подходящей кнопки. Уточни её место в окне.";
        await Travel(w,hit.Spot,true,ct);pointer.Finish(true,"Здесь");
        string reason=hit.Name!=""?"подпись элемента":hit.VisualIcon!=""?"форма значка":hit.Hint!=""?"подсказка приложения":"положение в окне";
        return $"«{hit.Label}» в {w.Exe}. Ориентир - {reason}. Только подсветил.";
    }
    [DllImport("user32.dll",EntryPoint="SetWindowPos",SetLastError=true)]
    static extern bool ArrangeWindow(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
    readonly List<(Target Window,Rect Bounds,bool Maximized)> oldLayout=[];
    static bool Place(Target win,Rect rect)=>win.Alive&&!win.Sensitive&&ArrangeWindow(win.Hwnd,0,(int)rect.X,(int)rect.Y,(int)rect.Width,(int)rect.Height,0x0014);
    internal static Rect[] Tiles(Rect region,int count)
    {
        double g=8,w=Math.Floor((region.Width-g*(count+1))/count),h=region.Height-2*g;
        if(count==2||region.Width>2200&&count==3)return Enumerable.Range(0,count).Select(i=>new Rect(region.X+g+i*(w+g),region.Y+g,w,h)).ToArray();
        w=Math.Floor((region.Width-3*g)/2);
        return Enumerable.Range(0,count).Select(i=>new Rect(region.X+g+(count==3?(i>0?1:0):i%2)*(w+g),region.Y+g+(count==3?(i==2?1:0):i/2)*(h+g)/2,w,count==3&&i==0?h:(h-g)/2)).ToArray();
    }
    async Task<string?> WorkspaceCommand(string line,CancellationToken ct)
    {
        if(Regex.IsMatch(line,@"^(?:верни окна(?: на место)?|восстанови расположение окон|отмени расстановку окон)$",RI)){
            if(preview||guide)return "Вернуть окна в прежнее положение.";
            int restored=0;
            foreach(var item in oldLayout)if(Place(item.Window,item.Bounds)){restored++;if(item.Maximized)Win.ShowWindowAsync(item.Window.Hwnd,3);}
            oldLayout.Clear();return "Восстановил окон: "+restored+".";
        }
        var m=Regex.Match(line,@"^(?:собери (?:мне )?(?:рабочий стол|рабочее место)|расставь окна|разложи окна|подготовь рабочий стол)[,: ]*(?:для )?(.*)$",RI);
        if(!m.Success)return null;
        string custom=m.Groups[1].Value.Trim(' ','.',':');
        string[] names=Catalog.Key(custom) switch{
            "учебы" or "учеба" or "занятий"=>["Word","Калькулятор"],
            "игры" or "игр" or "гейминга"=>["Steam","Discord"],
            "работы" or "работа" or ""=>["Word","Excel"],
            _=>Regex.Split(custom,@"(?:[,;+]|\s+и\s+|\s+рядом с\s+)",RI).Select(q=>q.Trim()).Where(q=>q!="").ToArray()};
        if(names.Length is <2 or >4)return "Назови от двух до четырёх приложений. Например, «расставь окна Word и Excel».";
        var apps=names.Select(Apps.Resolve).DistinctBy(x=>x.Key).ToArray();
        if(apps.Length!=names.Length||apps.Any(x=>x.NeedsCheck||!x.CanRun))return "Нужны разные приложения из раздела «Программы».";
        string list=string.Join(", ",apps.Select(x=>x.Name));
        if(preview||guide)return "Расположить рядом "+list+".";
        BeforeDesktop();var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        List<Target> windows=[];
        foreach(var app in apps){
            ct.ThrowIfCancellationRequested();stage="поиск окна "+app.Name;
            var w=Win.Windows().FirstOrDefault(t=>Catalog.Matches(app,t))??(await Open(app,true,ct)).Item2;
            if(w==null||w.Sensitive||w.Pid==Environment.ProcessId||windows.Any(t=>t.Hwnd==w.Hwnd))return "Не смог выбрать отдельное окно "+app.Name+".";
            windows.Add(w);
        }
        var layout=Tiles(new Rect(area.X,area.Y,area.Width,area.Height),windows.Count);
        oldLayout.Clear();
        for(int i=0;i<windows.Count;i++){
            ct.ThrowIfCancellationRequested();var target=windows[i];bool max=IsZoomed(target.Hwnd);
            if(max||Win.IsIconic(target.Hwnd)){Win.ShowWindowAsync(target.Hwnd,9);await Task.Delay(180,ct);}
            oldLayout.Add((target,target.Bounds,max));
            if(!Place(target,layout[i]))return "Не удалось переместить "+target.Exe+". Для возврата скажи «верни окна».";
        }
        return "Расставил окна рядом. "+list+". Скажи «верни окна», чтобы вернуть расположение.";
    }
}
