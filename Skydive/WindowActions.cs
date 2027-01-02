using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
namespace Skydive;
internal sealed partial class Agent
{
    [DllImport("user32.dll")] static extern bool IsZoomed(nint hwnd);
    internal static string NameKey(string s)
    {
        s=Regex.Replace(s,@"\b(?:окн(?:о|а|у|е)|приложени[еяю]|программу|процесс|окошко|все|мо[еёий]|текущее|активное|это|мне|там|пожалуйста|сейчас|у меня|в|на|для|с)\b"," ",RI).Trim(' ','!','?','.',',');
        var key=Catalog.Key(s);
        return key switch
        {
            "телеги" or "тележки" or "тгшки" or "телеграмма" or "телеграма" or "тележку" or "телегой" or "тгшку" or "тг"=>"telegram",
            "дискорда" or "дискортика" or "дискордика" or "диса" or "дс"=>"discord",
            "браузера" or "браузере" or "браузеры"=>"браузер","хрома" or "гулхрома"=>"googlechrome","эджа" or "еджа"=>"microsoftedge",
            "блокнота" or "блокнотик" or "блокнотика"=>"блокнот","калькулятора"=>"калькулятор","проводника"=>"проводник",
            "стима" or "стимчик"=>"steam","пейнта" or "пэйнта"=>"paint","параметров" or "настройки"=>"параметры",
            "ютуба" or "ютубчик"=>"youtube","яндексмузыки"=>"яндексмузыка",
            _=>Catalog.Canonical(Catalog.Alias(s))
        };
    }
    static string DisplayApp(Target w)=>Catalog.Canonical(Catalog.Key(w.Exe)) switch
    {
        "microsoftedge"=>"Edge","googlechrome"=>"Chrome","проводник"=>"Проводник","блокнот"=>"Блокнот",
        "калькулятор"=>"Калькулятор","параметры"=>"Параметры","outlook"=>"Outlook","paint"=>"Paint",_=>w.Exe
    };
    static bool IsActiveWord(string k)=>k is "" or "его" or "её" or "ее" or "это" or "их" or "активное" or "текущее" or "здесь" or "тут" or "текущую" or "эту" or "текущий";
    internal static void Hotkey(Target w,params ushort[] keys)
    {
        CheckFront(w);
        if(Win.Down(17)||Win.Down(18)||Win.Down(16)||Win.Down(91)||Win.Down(92))
            throw new InvalidOperationException("Нажата служебная клавиша. Отпусти её и повтори просьбу.");
        Win.Send(keys.Select(k=>new Win.Input{Type=1,Virtual=k}).Concat(keys.Reverse().Select(k=>new Win.Input{Type=1,Virtual=k,KeyFlags=2})).ToArray());
    }
    async Task Foreground(Target w,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(!w.Alive||w.Sensitive||w.Console)throw new InvalidOperationException("Это окно недоступно для ввода.");
        BeforeDesktop();Win.Activate(w);
        for(int i=0;i<20&&(Win.IsIconic(w.Hwnd)||Win.GetForegroundWindow()!=w.Hwnd);i++)
        {await Task.Delay(50,ct);if(i==5)Win.Activate(w);}
        CheckFront(w);working=LastWindow=w;
        await Observe(w,ct);
    }
    internal static async Task<bool> WaitUntil(Func<bool> test,CancellationToken ct,int ms=1600)
    {
        var end=Environment.TickCount64+ms;
        while(!test()){ct.ThrowIfCancellationRequested();if(Environment.TickCount64>=end)return false;await Task.Delay(65,ct);}
        return true;
    }
    private Func<string,CancellationToken,Task<string>>? continuation;
    long followExpiry;
    string AskNext(string question,Func<string,CancellationToken,Task<string>> next)
    {continuation=next;followExpiry=Environment.TickCount64+120000;return question;}
    internal static int OptionIndex(string text)=>Catalog.Key(text) switch{
        "1" or "первое" or "первый" or "первую" or "один" or "раз"=>0,
        "2" or "второе" or "второй" or "вторую" or "два"=>1,
        "3" or "третье" or "третий" or "третью" or "три"=>2,
        "4" or "четвертое" or "четвертый" or "четвертую" or "четыре"=>3,_=>-1};
    async Task<string?> WindowAction(string line,CancellationToken ct)
    {
        if(Regex.IsMatch(line,@"\b(?:вкладк\w*|табы?|табов)\b",RI))return await TabAction(line,ct);
        string s=Language.Strip(line);
        var match=Regex.Match(s,@"^(?:(?:ты |можно |пора |давай |заодно |лучше |просто |возьми и )*)(закро(?:й|ем|ешь)|закрыть|закрывай|выруби|выключи|выйди из|заверши(?: работу)?|сверни|свернуть|минимизируй|скрой|разверни|развернуть|раскрой|восстанови|верни|переключись на|перейди в)(?:-ка)?(?:\s+|$)(.*)$",RI);
        if(!match.Success){
            match=Regex.Match(s,@"^(.{2,55}?)\s+(?:можно |можешь |уже |пожалуйста )*(закрой|закрыть|сверни|разверни|выруби|закрывай)[.!?]*$",RI);
            if(!match.Success)return null;
            return await WindowAction(match.Groups[2].Value+" "+match.Groups[1].Value,ct);
        }
        var verb=match.Groups[1].Value.ToLowerInvariant();string name=match.Groups[2].Value.Trim();
        if(Regex.IsMatch(name,@"\b(комп\w*|пк|ноут\w*|зву\w*|экран\w*|монитор\w*|диспле\w*|музыку|видео|микрофон|яркост\w*|команд\w*|режим\w*|прослушивани\w*)\b",RI))return null;
        if(Regex.IsMatch(verb,@"^(?:перейди|переключись)",RI))return null;
        var kind=verb.StartsWith("свер")||verb is "скрой" or "минимизируй"?"min":verb.StartsWith("развер")||verb=="раскрой"?"max":verb is "верни" or "восстанови"?"restore":"close";
        var key=NameKey(name);
        bool all=Regex.IsMatch(name,@"\bвсе\b",RI);
        string action=kind switch{"min"=>"Свернуть","max"=>"Развернуть","restore"=>"Восстановить",_=>"Закрыть"};
        if(preview||guide)return action+" "+(name.Length>0?name:"активное окно")+".";
        var windows=Win.Windows().Where(w=>w.Alive&&!w.Sensitive).ToArray();
        Target[] matches;
        if(IsActiveWord(key))
        {
            if(all&&kind=="min"){Win.Send(new Win.Input{Type=1,Virtual=91},new Win.Input{Type=1,Virtual=77},new Win.Input{Type=1,Virtual=77,KeyFlags=2},new Win.Input{Type=1,Virtual=91,KeyFlags=2});return "Передал Windows сворачивание всех окон.";}
            if(all)return AskNext("Окна какого приложения закрыть?",(n,c)=>WindowRequired(verb+" все окна "+n,c));
            matches=working==null?[]:windows.Where(w=>w.Hwnd==working.Hwnd).ToArray();
        }
        else
        {
            var mapped=Apps.Entries.Where(e=>Catalog.Canonical(e.Key)==key||Catalog.Canonical(e.ProcessKey)==key).ToArray();
            matches=windows.Where(w=>Catalog.Canonical(Catalog.Key(w.Exe))==key||key=="браузер"&&Catalog.Browser(w)||mapped.Any(a=>Catalog.Matches(a,w))).ToArray();
            if(matches.Length==0&&key.Length>=3)matches=windows.Where(w=>Catalog.Key(w.Title.Split(" - ")[0])==key).ToArray();
        }
        if(matches.Length==0)
            return "Не нашёл открытое окно "+(name.Length>0?"«"+name+"»":"в выбранном приложении")+". Другие окна не трогал.";
        if(!all&&matches.Length>1)
        {
            var active=matches.FirstOrDefault(t=>t.Hwnd==working?.Hwnd);
            if(active!=null)matches=[active];
            else return AskNext("Какое окно?\n"+string.Join("\n",matches.Take(4).Select((x,i)=>$"{i+1}. {x.Title[..Math.Min(62,x.Title.Length)]}")),
                (n,c)=>PickWindow(matches,kind,n,c));
        }
        var messages=new List<string>();
        foreach(var w in matches)messages.Add(await ChangeWindow(w,kind,ct));
        return string.Join("\n",messages);
    }
    async Task<string> WindowRequired(string line,CancellationToken ct)=>await WindowAction(line,ct)??"Какое приложение ты имеешь в виду?";
    async Task<string> PickWindow(Target[] targets,string kind,string answer,CancellationToken ct)
    {
        int i=OptionIndex(answer);var matches=targets.Where(t=>Catalog.Key(t.Title).Contains(Catalog.Key(answer))).ToArray();
        var w=i>=0&&i<targets.Length?targets[i]:matches.Length==1?matches[0]:null;
        return w==null?"Не смог отличить эти окна. Укажи название точнее.":await ChangeWindow(w,kind,ct);
    }
    async Task<string> ChangeWindow(Target w,string kind,CancellationToken ct)
    {
        BeforeDesktop();
        if(!w.Alive||Win.Inspect(w.Hwnd) is not {Sensitive:false} active||active.Pid!=w.Pid)return "Окно уже недоступно.";
        var title=DisplayApp(w);
        if(!Win.IsIconic(w.Hwnd)&&w.Bounds.Width>160)
        {
            var p=new Point(w.Bounds.Right-(kind=="min"?115:kind=="close"?24:72),w.Bounds.Top+20);
            if(Win.Exposed(w,p))
            {
                await Observe(w,ct);await Travel(w,p,false,ct);
                await pointer.Pulse(PointerState.Press,title,80,ct);
            }
        }
        ct.ThrowIfCancellationRequested();
        if(!w.Alive||w.Sensitive||!Win.IsWindowEnabled(w.Hwnd))return "У "+title+" открыт диалог или окно уже закрылось.";
        if(kind=="close"){
            if(!CloseWindow.Try(w,out bool denied))return denied
                ?"Windows защищает это окно. Закрой его вручную через Alt+F4."
                :"Windows не приняла запрос на закрытие "+title+".";
            bool closed=await WaitUntil(()=>!w.Alive||!Win.IsWindowVisible(w.Hwnd)||Win.IsIconic(w.Hwnd),ct);
            if(!closed)return title+" всё ещё открыт. Проверь, не ждёт ли приложение сохранения документа.";
            if(Selected?.Hwnd==w.Hwnd)Selected=null;
            if(LastWindow?.Hwnd==w.Hwnd)LastWindow=working=null;
            return !w.Alive?"Закрыл окно "+title+".":"Окно "+title+" скрыто. Приложение осталось в фоне.";
        }
        Win.ShowWindowAsync(w.Hwnd,kind=="min"?6:kind=="max"?3:9);
        bool ok=await WaitUntil(()=>kind=="min"?Win.IsIconic(w.Hwnd):!Win.IsIconic(w.Hwnd)&&IsZoomed(w.Hwnd)==(kind=="max"),ct);
        if(ok&&kind!="min")Win.Activate(w);
        return ok?(kind=="min"?"Свернул ":kind=="max"?"Развернул ":"Восстановил ")+title+".":title+" не изменил состояние окна.";
    }
    internal sealed record BrowserTab(string Name,string Id,Hit Control,bool Selected);
    internal static List<BrowserTab> Tabs(Target w)
    {
        if(!Catalog.Browser(w))return [];
        Controls.Check(w);
        var bounds=w.Bounds;
        var list=new List<BrowserTab>();
        var desktop=AutomationElement.FromHandle(w.Hwnd);
        var tabs=desktop.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem));
        foreach(AutomationElement el in tabs)
        {
            try
            {
                var c=el.Current;var area=c.BoundingRectangle;
                if(c.IsPassword||!c.IsEnabled||area.IsEmpty||c.Name.Length==0)continue;
                var parent=el;bool web=false;
                for(int i=0;i<16;i++){
                    parent=TreeWalker.ControlViewWalker.GetParent(parent);
                    if(parent==null||parent.Current.NativeWindowHandle==w.Hwnd)break;
                    if(parent.Current.ControlType==ControlType.Document){web=true;break;}
                }
                if(web)continue;
                if(!el.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var sel))continue;
                bool selected=((SelectionItemPattern)sel).Current.IsSelected;
                var h=new Hit(w,el,c.Name,c.AutomationId,c.ControlType,area,c.NativeWindowHandle);
                list.Add(new BrowserTab(c.Name,string.Join(".",el.GetRuntimeId()),h,selected));
            }catch(ElementNotAvailableException){}
        }
        return list;
    }
    async Task ActivateTab(Target w,BrowserTab tab,CancellationToken ct)
    {
        CheckFront(w);
        if(tab.Selected)return;
        if(!tab.Control.Area.IsEmpty&&Win.Exposed(w,tab.Control.Spot))await Travel(w,tab.Control.Spot,false,ct);
        await Ui(()=>{
            ct.ThrowIfCancellationRequested();CheckFront(w);
            var el=tab.Control.Element;
            if(el.Current.Name!=tab.Name)throw new InvalidOperationException("Список вкладок изменился.");
            ((SelectionItemPattern)el.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();return true;
        },ct);
        await Task.Delay(170,ct);
        if(!await Ui(()=>Tabs(w).Any(t=>t.Selected&&t.Id==tab.Id),ct))throw new InvalidOperationException("Вкладка не активировалась.");
    }
    async Task<string?> TabAction(string request,CancellationToken ct)
    {
        string s=Language.Strip(request);
        if(Regex.IsMatch(s,@"^(?:как|объясни|почему|расскажи|напиши|набери|скажи|отправь|напечатай|придумай|нарисуй|запиши|запомни|не )\b",RI))return null;
        bool close=Regex.IsMatch(s,@"\b(?:закр(?:ой|ыть|оем|ывай|оешь)|убери|убрать|смахни|выруби|прибери|позакрывай|прикрой|удали)\b",RI);
        bool show=Regex.IsMatch(s,@"\b(?:какие|список|перечисли|покажи все|назови|сколько)\b",RI);
        bool restore=Regex.IsMatch(s,@"\b(?:верни|отмени закрытие|восстанови)\b",RI);
        bool open=Regex.IsMatch(s,@"\b(?:нов\w+ вкладк|вкладк\w* нов|создай|добавь вклад)",RI);
        bool select=Regex.IsMatch(s,@"\b(?:открой|покажи|включи|переключ\w+|перейди|выбери|зайди|следующ\w+|предыдущ\w+)\b",RI);
        if(!close&&!restore&&!open&&!select&&!show)return null;
        bool keep=Regex.IsMatch(s,@"\b(?:остальн\w*|другие|кроме (?:этой|текущей|активной))\b",RI);
        bool multiple=keep||Regex.IsMatch(s,@"\b(?:все|всё|вкладки|табы|вкладок)\b",RI);
        string who=Regex.Replace(s,@"\b(?:закрой|закрыть|закроем|закроешь|закрывай|убери|прикрой|убрать|смахни|выруби|удали|позакрывай|открой|переключись|покажи|выбери|перейди|включи|зайди|остальные|другие|все|вкладк\w*|таб(?:ы|ов)?|мою|мои|ты|текущ\w*|активн\w*|эту|этой|открыт\w*|на|под|названием|и|кроме|страниц[ыу]|в|со?|про|у|меня|мне|там|уже|прямо|сейчас|пожалуйста|браузер\w*|хром[ае]?|эдж[еа]?|edge|chrome|firefox|первую|последнюю|следующую|предыдущую|вторую|третью|четвертую)\b"," ",RI);
        var key=NameKey(who);
        if(key=="ютуб")key="youtube";
        if(key=="гугл")key="google";
        if(preview||guide)return close?"Закрыть "+(multiple?"вкладки":"вкладку")+(keep?" кроме текущей":"")+(key==""?".":" · "+key):"Работа с вкладками браузера.";
        var explicitBrowser=Regex.Match(s,@"\b(?:хром[ае]?|эдж[еа]?|edge|chrome|firefox)\b",RI);
        var windows=Win.Windows().Where(w=>Catalog.Browser(w)&&(!explicitBrowser.Success||Catalog.Canonical(Catalog.Key(w.Exe))==NameKey(explicitBrowser.Value))).OrderByDescending(t=>t.Hwnd==working?.Hwnd).ToList();
        if(windows.Count==0)
        {
            if(open||restore){var launched=await Open(Apps.Resolve("браузер"),true,ct);if(launched.Item2!=null)windows.Add(launched.Item2);}
            if(windows.Count==0)return "Нет открытого окна браузера.";
        }
        var w=windows[0];await Foreground(w,ct);
        if(open||restore)
        {
            var n=await Ui(()=>Tabs(w).Count,ct);
            if(restore)Hotkey(w,17,16,84);else Hotkey(w,17,84);
            await Task.Delay(390,ct);
            return (await Ui(()=>Tabs(w).Count,ct))>n?(restore?"Восстановил закрытую вкладку.":"Открыл новую вкладку."):"Браузер не показал новую вкладку.";
        }
        var tabs=await Ui(()=>Tabs(w),ct);
        if(tabs.Count==0)return "Браузер не показал панель вкладок. Выйди из полноэкранного режима.";
        if(show&&!close)return $"Вкладок {tabs.Count}.\n"+string.Join("\n",tabs.Take(18).Select((t,i)=>$"{i+1}. {t.Name}"));
        var current=tabs.FindIndex(t=>t.Selected);
        if(current<0)return "Не определил активную вкладку.";
        int index=Regex.IsMatch(s,"следующ",RI)?(current+1)%tabs.Count:Regex.IsMatch(s,"предыдущ",RI)?(current+tabs.Count-1)%tabs.Count:Regex.IsMatch(s,"последн",RI)?tabs.Count-1:OptionIndex(Regex.Match(s,@"\b(?:первую|вторую|третью|четвертую|\d+)\b",RI).Value);
        var found=index>=0?tabs.Skip(index).Take(1).ToList():tabs.Where(t=>key.Length==0||Catalog.Key(t.Name).Contains(key)).ToList();
        if(keep)found.RemoveAll(t=>t.Selected);
        else if(!multiple&&key==""&&index<0)found=[tabs[current]];
        if(found.Count==0)return keep?"Других вкладок не нашёл.":"Такой вкладки не вижу.";
        if(!multiple&&found.Count>1)return AskNext("Какая из вкладок?\n"+string.Join("\n",found.Take(4).Select((t,i)=>$"{i+1}. {t.Name}")),async(n,c)=>{
            int k=OptionIndex(n);if(k<0||k>=found.Count)return "Не смог выбрать вкладку.";
            await Foreground(w,c);return await ActTabs(w,[found[k]],close,c);
        });
        return await ActTabs(w,found,close,ct);
    }
    async Task<string> ActTabs(Target w,List<BrowserTab> items,bool close,CancellationToken ct)
    {
        int count=0;
        foreach(var item in items.AsEnumerable().Reverse())
        {
            ct.ThrowIfCancellationRequested();
            if(!w.Alive)break;
            var tabs=await Ui(()=>Tabs(w),ct);
            var target=tabs.FirstOrDefault(t=>t.Id==item.Id);
            if(target==null)break;
            await ActivateTab(w,target,ct);
            if(!close)return "Перешёл на вкладку «"+target.Name+"».";
            if(Win.Exposed(w,target.Control.Spot))await Travel(w,target.Control.Spot,false,ct);
            ct.ThrowIfCancellationRequested();
            var active=await Ui(()=>Tabs(w).SingleOrDefault(t=>t.Selected),ct);
            if(active?.Id!=target.Id)break;
            Hotkey(w,17,87);
            bool changed=false;
            for(int i=0;i<12;i++)
            {
                await Task.Delay(95,ct);
                if(!w.Alive||!Win.IsWindowVisible(w.Hwnd)){changed=tabs.Count==1;break;}
                if(!Win.IsWindowEnabled(w.Hwnd))break;
                var after=await Ui(()=>Tabs(w),ct);
                if(after.Count<tabs.Count&&after.All(t=>t.Id!=target.Id)){changed=true;break;}
            }
            if(!changed)break;
            count++;
        }
        if(count!=items.Count)return $"Закрыто {count} из {items.Count}. Панель изменилась или браузер ждёт ответа.";
        return count==1?"Закрыл вкладку «"+items[0].Name+"».":$"Закрыл вкладок — {count}.";
    }
}
