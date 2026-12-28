using System.Windows;
using System.Windows.Automation;
namespace Skydive;

internal sealed partial class Agent
{
    private Draft? pending, drafted;
    private Hit? draftedAt;
    private long pendingUntil,editUntil;
    private const RegexOptions RI=Language.I;
    private static bool Mail(string channel)=>channel is "Outlook" or "Gmail";
    private static bool Address(string value)=>Regex.IsMatch(value,@"^[\p{L}0-9._%+\-]+@[\p{L}0-9.\-]+\.[\p{L}]{2,}$");
    internal static string CorrectText(string text,string correction)
    {
        string c=Regex.Replace(correction,@"^(?:(?:нет|ну|ой|все таки|вс[её]-таки|а|хотя|лучше|погоди|стоп|вместо этого|давай|сделай|пусть будет|напиши|исправь|поменяй|замени|там|тогда)[,\s:]+)+","",RI);
        var pair=Regex.Match(c,@"^(?:вместо )?(.+?)\s+на\s+(.+)$",RI);
        if(pair.Success&&text.Contains(pair.Groups[1].Value,StringComparison.OrdinalIgnoreCase))
            return text.Replace(pair.Groups[1].Value,pair.Groups[2].Value,StringComparison.OrdinalIgnoreCase);
        if(Regex.IsMatch(c,@"^(?:добавь|допиши|и ещ[её])\s+",RI))return text+" "+Regex.Replace(c,@"^(?:добавь|допиши|и ещ[её])\s+","",RI);
        const string n=@"(?:\d{1,4}|пять|десять|пятнадцать|двадцать|тридцать|сорок|полчаса|час|два|три|четыре|шесть|семь|восемь|девять|пару)";
        var number=Regex.Match(c,@"^(?:на |через |в )?("+n+@")(?: минут[ыау]?)?[.!]?$",RI);
        if(number.Success&&Regex.Matches(text,@"\b"+n+@"\b",RI).Count==1)
            return Regex.Replace(text,@"\b"+n+@"\b",number.Groups[1].Value,RI);
        return MessageParser.Plain(c);
    }
    private async Task<string?> TryDraft(string line,CancellationToken ct)
    {
        long now=Environment.TickCount64;
        if(now>pendingUntil)pending=null;
        if(now>editUntil){drafted=null;draftedAt=null;}
        var p=pending;
        if(Regex.IsMatch(line,@"^(?:(?:да|давай|теперь|ну|ладно|его|вс[её])[, ]+)*(?:отправить|отправь|отправляй|посылай|отошли|скидывай|шли|жми (?:на )?самол[её]тик|нажми (?:на )?(?:самол[её]тик|отправить))(?: (?:это|его|уже|сообщение|письмо|теперь|давай|черновик|отсюда|в этом чате))*[.!]*$",RI))
        {
            if(preview||guide)return "Отправить заполненный черновик.";
            if(working is {} hereNow&&AppOf(hereNow) is {Length:>0} appNow&&(draftedAt==null||draftedAt.Window.Hwnd!=hereNow.Hwnd)&&p==null)return await SendOpen(hereNow,appNow,ct);
            if(draftedAt!=null&&drafted!=null)
            {
                var h=draftedAt;
                if(!h.Window.Alive||AppOf(h.Window)!=drafted.App)return "Окно с сообщением изменилось.";
                await Foreground(h.Window,ct);
                return await Deliver(drafted,h,ct);
            }
            if(p!=null)return await ContinueDraft(p with{Send=true},ct);
            return "Какое сообщение и кому отправить?";
        }
        bool here=Regex.IsMatch(line,@"^(?:(?:да|уже|прямо|напиши|теперь|вот)\s+)*(?:сюда|тут|здесь|в этот чат|в этом чате|я выбрал|я открыл|открыл|выбрал|вот сюда|в открытый чат|в этот диалог|в текущий чат)[.!]*$",RI);
        bool edit=Regex.IsMatch(line,@"^(?:нет[, ]|хотя\b|лучше\b|поменяй\b|измени\b|замени\b|исправь\b|допиши\b|добавь в конце\b|вместо\b|давай на\b|ой[, ]|погоди\b)",RI);
        if(edit&&(p??drafted) is Draft last&&last.Body!=""&&!Regex.IsMatch(line,@"\b(?:открой|запусти|нарисуй|загугли|покажи|включи)\b",RI))
        {
            string channel=MessageParser.Channel(line);
            if(channel!=""&&line.Length<42)return await ContinueDraft(last with{App=channel,Current=false,Replace=false},ct);
            if(Regex.IsMatch(line,@"\b(?:не надо|не нужно|не пиши|отмена|перестань)\b",RI)){ForgetRequest();return "Отменил. Ничего не отправлял.";}
            string changed=CorrectText(last.Body,line);
            if(changed=="")return "Что поменять в сообщении?";
            return await ContinueDraft(last with{Body=changed,Replace=p==null||last.Replace},ct);
        }
        var fresh=MessageParser.Parse(line);
        if(p!=null&&here)return await ContinueDraft(p with{Current=true,Replace=false},ct);
        if(p!=null&&fresh==null&&!Regex.IsMatch(Language.Normalize(line),@"^(открой|запусти|нажми|включи|нарисуй|покажи|загугли|найди|что на экране|кто|сколько|расскажи|почему|объясни|как мне|где)\b",RI))
        {
            if(p.App=="")
            {
                string app=MessageParser.Channel(line);
                if(app=="")return "Где написать? Могу в Telegram, Discord, Outlook или Gmail.";
                return await ContinueDraft(p with{App=app},ct);
            }
            if(!p.Current&&(p.Person==""||Mail(p.App)&&!Address(p.Person)))
                return await ContinueDraft(p with{Person=MessageParser.ToName(line)},ct);
            if(p.Body=="")return await ContinueDraft(p with{Body=MessageParser.Plain(Regex.Replace(line,@"^(?:напиши|вот что|скажи|текст такой|текст|пиши)[,\s:]+","",RI))},ct);
        }
        pending=null;
        if(fresh==null){drafted=null;draftedAt=null;return null;}
        if(p!=null)fresh=fresh with{Send=fresh.Send||p.Send&&!Regex.IsMatch(line,@"не отправ|черновик",RI),App=fresh.App==""?p.App:fresh.App,Person=fresh.Person==""?p.Person:fresh.Person,Body=fresh.Body==""?p.Body:fresh.Body};
        return await ContinueDraft(fresh,ct);
    }
    static string AppOf(Target? w)
    {
        if(w==null)return "";
        var exe=w.Exe.ToLowerInvariant();
        if(exe is "telegram" or "ayugram" or "kotatogram")return "Telegram";
        if(exe is "discord" or "discordcanary" or "discordptb")return "Discord";
        if(exe is "outlook" or "olk" or "hxoutlook")return "Outlook";
        return Catalog.Browser(w)?MessageParser.Channel(Win.Title(w.Hwnd)):"";
    }
    private async Task<string> ContinueDraft(Draft d,CancellationToken ct)
    {
        if(d.Current&&d.App=="")d=d with{App=AppOf(working)};
        pending=d;pendingUntil=Environment.TickCount64+180000;previousDrawing=null;
        if(d.App==""&&!d.Current&&d.Person!="")return await ResolveRecipient(d,ct);
        if(!d.Current&&d.App is "Telegram" or "Discord"&&d.Person!=""){
            var exact=Book.Resolve(d.Person,d.App);
            if(exact.Length==1)d=d with{Person=exact[0].Title};
            else if(exact.Length>1)return await ResolveRecipient(d,ct);
            pending=d;
        }
        if(d.App=="")return "Где написать"+(d.Person==""?"":" для «"+d.Person+"»")+"? Например, в телеге или в Дискорде.";
        if(!d.Current&&Mail(d.App)&&!Address(d.Person))return "На какой адрес написать письмо?";
        if(!d.Current&&d.Person=="")return $"Кому написать в {d.App}? Можно назвать имя или выбрать переписку и сказать «сюда».";
        if(d.Body=="")return "Что написать"+(d.Current?" в открытом чате":" для «"+d.Person+"»")+"?";
        if(preview||guide){pending=null;return $"{(d.Send?"Отправить":"Черновик")} · {d.App} · {(d.Current?"текущий чат":d.Person)}\n{d.Body}";}
        if(d.Person.Length>120||d.Body.Length>2500||(d.Person+d.Subject+d.Body).Any(char.IsControl))
            return "Для ввода нужен текст в одну строку до 2500 знаков.";
        BeforeDesktop();
        try
        {
            if(d.Replace)
            {
                if(draftedAt==null||drafted==null||!draftedAt.Window.Alive||AppOf(draftedAt.Window)!=d.App)
                    return "Окно с черновиком изменилось. Ничего не заменил.";
                Win.Activate(draftedAt.Window);await Task.Delay(120,ct);
                await Observe(draftedAt.Window,ct);
                await PutDraft(draftedAt,d.Body,ct,drafted.Body);
                drafted=d with{Replace=false};editUntil=Environment.TickCount64+120000;pending=null;
                return "Поправил черновик. Не отправлял.";
            }
            Target? w=AppOf(working)==d.App?working:Win.Windows().FirstOrDefault(t=>AppOf(t)==d.App);
            if(w==null&&!d.Current)
            {
                AppEntry app;
                try{app=Apps.Resolve(d.App);}
                catch(InvalidOperationException)when(d.App=="Outlook")
                {
                    app=Apps.Entries.FirstOrDefault(e=>e.CanRun&&!e.NeedsCheck&&e.Key.StartsWith("outlook"))??throw new InvalidOperationException("Не нашёл Outlook.");
                }
                w=(await Open(app,true,ct)).Item2;
            }
            if(w==null)throw new InvalidOperationException($"Открой нужный диалог {d.App}.");
            Win.Activate(w);
            for(int i=0;i<24&&(Win.GetForegroundWindow()!=w.Hwnd||AppOf(w)!=d.App);i++)await Task.Delay(120,ct);
            if(AppOf(w)!=d.App)throw new InvalidOperationException("Не смог проверить приложение.");
            working=LastWindow=w;
            return await ComposeIn(w,d,ct);
        }
        catch(Exception ex)when(ex is InvalidOperationException or ElementNotAvailableException or TimeoutException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception)
        {
            Paths.Log("draft",ex);pendingUntil=Environment.TickCount64+180000;
            string reason=ex is InvalidOperationException?ex.Message:"Не вижу доступное поле ввода.";
            return reason+(d.Replace?" Не менял другой текст.":" Выбери переписку и поставь курсор в пустое поле. Скажи «сюда» — текст помню.");
        }
    }
    static void CheckFront(Target w)
    {
        Controls.Check(w);
        if(Win.GetForegroundWindow()!=w.Hwnd||w.Console)throw new InvalidOperationException("Сменилось активное окно. Остановился.");
    }
    static string? ReadField(Hit h)
    {
        if(h.Element.TryGetCurrentPattern(ValuePattern.Pattern,out var value))return ((ValuePattern)value).Current.Value.TrimEnd('\r','\n','\u200b');
        if(h.Element.TryGetCurrentPattern(TextPattern.Pattern,out var text))return ((TextPattern)text).DocumentRange.GetText(2600).TrimEnd('\r','\n','\u200b');
        return null;
    }
    async Task PutDraft(Hit h,string body,CancellationToken ct,string expected="")
    {
        var w=h.Window;
        CheckFront(w);Controls.Check(w);
        if(!h.IsEdit||h.Risk||!Win.Exposed(w,h.Spot)||Controls.Secure(h.Label))throw new InvalidOperationException("Поле ввода недоступно.");
        await Travel(w,h.Spot,false,ct);
        await Ui(()=>{
            ct.ThrowIfCancellationRequested();CheckFront(w);Controls.Validate(h);
            if(ReadField(h)!=expected)throw new InvalidOperationException(expected==""?"В поле уже есть текст или его нельзя проверить.":"Текст уже изменён. Не перезаписываю.");
            Controls.Invoke(h,drive);
            return true;
        },ct);
        await Task.Delay(60,ct);
        await pointer.Pulse(PointerState.Press,"Пишу",90,ct);
        await Ui(()=>{
            CheckFront(w);
            if(!h.Element.Current.HasKeyboardFocus)h.Element.SetFocus();
            return true;
        },ct);
        bool hasValue=await Ui(()=>h.Element.TryGetCurrentPattern(ValuePattern.Pattern,out var value)&&!((ValuePattern)value).Current.IsReadOnly,ct);
        if(!hasValue&&expected!=""){
            if(!IsSearch(h))throw new InvalidOperationException("Приложение не даёт безопасно исправить черновик.");
            CheckFront(w);
            if(!await Ui(()=>h.Element.Current.HasKeyboardFocus&&ReadField(h)==expected,ct))throw new InvalidOperationException("Поисковая строка изменилась.");
            Hotkey(w,17,65);
        }
        string prefix="";
        int chunk=Math.Clamp(body.Length/35,2,52);
        for(int i=0;i<body.Length;)
        {
            int end=Math.Min(body.Length,i+chunk);
            if(end<body.Length&&char.IsLowSurrogate(body[end]))end++;
            string part=body[i..end];
            await Ui(()=>{
                ct.ThrowIfCancellationRequested();CheckFront(w);
                var info=h.Element.Current;
                if(info.IsPassword||info.IsOffscreen||!info.HasKeyboardFocus||!Win.Exposed(w,h.Spot)||!info.BoundingRectangle.Contains(h.Spot))
                    throw new InvalidOperationException("Поле ввода изменилось. Проверь черновик.");
                if(ReadField(h)!=expected)throw new InvalidOperationException("Текст изменился. Ввод остановлен.");
                if(hasValue)((ValuePattern)h.Element.GetCurrentPattern(ValuePattern.Pattern)).SetValue(prefix+part);
                else
                {
                    if(Win.Down(17)||Win.Down(18)||Win.Down(91)||Win.Down(92))throw new OperationCanceledException();
                    Controls.Type(h,part,true,ct);
                }
                return true;
            },ct);
            i=end;expected=prefix+=part;
            await Task.Delay(prefs.ReducedMotion?12:38,ct);
        }
        if(!await Ui(()=>ReadField(h)==body,ct))throw new InvalidOperationException("Не смог подтвердить текст. Проверь поле.");
    }
    static bool IsSearch(Hit h)=>Regex.IsMatch(h.Name+" "+h.Id,@"поиск|найти |искать|search|quick.?switch|найдите или|перейти к|find or start|where would you|find a conversation|куда (?:вы )?хотите",RI);
    static bool IsMessage(Hit h)=>Regex.IsMatch(h.Name+" "+h.Id,@"написать|сообщени|напишите|чат|message|chat.?input|compose.?box|текст письма|текст сообщения|letter.?body|редактор письма|введите текст|введите сообщение|reply|ответить|отправляемый текст",RI);
    static bool MatchesName(string label,string[] names)
    {
        string first=label.Split(['\r','\n',',','•','·'],2)[0].Trim();
        return names.Any(n=>Catalog.Key(n).Length>1&&Catalog.Key(first)==Catalog.Key(n)&&(!n.StartsWith('@')||first.StartsWith('@')));
    }
    static Hit? Unique(IEnumerable<Hit> values)
    {
        var items=values.DistinctBy(x=>((int)(x.Spot.X/5),(int)(x.Spot.Y/5))).ToArray();
        return items.Length==1?items[0]:null;
    }
    async Task<List<Hit>> Visible(Target w,CancellationToken ct,int delay=0)
    {
        if(delay!=0)await Task.Delay(delay,ct);
        CheckFront(w);
        return await Ui(()=>Controls.List(w,true),ct);
    }
    async Task SelectContact(Target w,Draft d,CancellationToken ct)
    {
        var names=d.FromNotice?[d.Person]:MessageParser.Variants(d.Person);
        var b=w.Bounds;
        State(Mood.Work,"Ищу "+d.Person);
        bool Left(Hit h)=>h.Spot.X<b.Left+b.Width*.54&&h.Spot.Y>b.Top+30;
        bool Match(Hit h)=>!h.IsEdit&&!h.Risk&&MatchesName(h.Name,names);
        var ui=await Visible(w,ct);
        var rows=AppOf(w)==d.App?await ChatRows(w,d.App,ct):[];
        var known=rows.Where(r=>MatchesName(r.Title,names)).Select(r=>r.Item).ToArray();
        var found=known.Length>0?known:ui.Where(h=>Match(h)&&Left(h)).OrderByDescending(h=>h.Area.Width).ToArray();
        var result=Unique(found);
        if(found.Length>1&&result==null)throw new InvalidOperationException("Нашёл несколько совпадений для «"+d.Person+"».");
        if(result==null)
        {
            var search=ui.Where(h=>h.IsEdit&&IsSearch(h)&&h.Spot.Y<b.Top+b.Height*.38&&h.Spot.X<b.Left+b.Width*.65).OrderBy(h=>h.Area.Width).FirstOrDefault();
            if(search==null&&d.App=="Discord"&&AppOf(w)=="Discord"&&!Catalog.Browser(w))
            {
                ct.ThrowIfCancellationRequested();CheckFront(w);
                Win.Send(new Win.Input{Type=1,Virtual=17},new Win.Input{Type=1,Virtual=75},new Win.Input{Type=1,Virtual=75,KeyFlags=2},new Win.Input{Type=1,Virtual=17,KeyFlags=2});
                ui=await Visible(w,ct,360);
                search=Unique(ui.Where(h=>h.IsEdit&&!h.Risk&&h.Element.Current.HasKeyboardFocus&&IsSearch(h)));
            }
            if(search==null)throw new InvalidOperationException("Не нашёл поиск контактов в "+d.App+".");
            var queryNames=new[]{d.Person}.Concat(names.Skip(1)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var direct=Book.Resolve(d.Person,d.App).FirstOrDefault(t=>Catalog.Key(t.Title)==Catalog.Key(d.Person));
            if(!d.FromNotice&&direct==null&&queryNames.Count>1&&Regex.IsMatch(d.Person,@"[еую]$",RI))queryNames.Add(queryNames[0]);
            if(direct==null&&queryNames.Count>1&&queryNames[^1]==queryNames[0])queryNames.RemoveAt(0);
            string expected="";
            foreach(var query in queryNames.Take(4)){
                await PutDraft(search,query,ct,expected);
                expected=query;
                result=await FindResult(w,search,names,d.App,ct);
                if(result!=null)break;
            }
            if(result==null&&expected!=""&&Win.GetForegroundWindow()==w.Hwnd){
                await Ui(()=>{if(ReadField(search)==expected&&search.Element.TryGetCurrentPattern(ValuePattern.Pattern,out var v)&&!((ValuePattern)v).Current.IsReadOnly)((ValuePattern)v).SetValue("");return true;},ct);
            }
            if(result==null)throw new InvalidOperationException("Не нашёл единственного совпадения для «"+d.Person+"».");
        }
        CheckFront(w);
        await Click(result,false,ct);
        var loaded=await Visible(w,ct,300);
        bool title=loaded.Any(h=>!h.IsEdit&&h.Spot.Y<b.Top+Math.Min(185,b.Height*.34)&&h.Spot.X>result.Spot.X+45&&MatchesName(h.Name,names));
        bool editor=loaded.Any(h=>h.IsEdit&&IsMessage(h)&&names.Any(n=>h.Name.Contains(n,StringComparison.OrdinalIgnoreCase)));
        if(!title&&!editor&&Eyes!=null)
        {
            var r=new Rect(b.Left+b.Width*.32,b.Top,b.Width*.68,Math.Min(145,b.Height*.24));
            var words=await Eyes.Words(r,false).WaitAsync(TimeSpan.FromSeconds(2),ct);
            title=words.Any(t=>MatchesName(t.Text,names)&&t.At.X>result.Spot.X+70);
        }
        if(!title&&!editor)title=await IsRecipient(w,d,ct);
        if(!title&&!editor){await Task.Delay(350,ct);title=await IsRecipient(w,d,ct);}
        if(!title&&!editor)throw new InvalidOperationException("Не смог проверить имя в заголовке переписки.");
    }
    async Task MailFields(Target w,Draft d,CancellationToken ct)
    {
        var ui=await Visible(w,ct,220);
        var compose=ui.FirstOrDefault(h=>!h.IsEdit&&!h.Risk&&Regex.IsMatch(h.Name,@"^(?:создать письмо|написать(?: письмо)?|создать сообщение|создать почтовое сообщение|новое письмо|новое сообщение|compose|new (?:email|message|mail))\b",RI));
        if(compose==null)throw new InvalidOperationException("Не нашёл кнопку нового письма.");
        await Click(compose,false,ct);
        for(int i=0;i<7;i++)
        {
            ui=await Visible(w,ct,260);
            var to=Unique(ui.Where(h=>h.IsEdit&&Regex.IsMatch(h.Name,@"^(кому|to|получатели|recipients|добавить адресатов)\b",RI)));
            if(to==null)continue;
            await PutDraft(to,d.Person,ct);
            if(d.Subject!="")
            {
                var sub=Unique(ui.Where(h=>h.IsEdit&&Regex.IsMatch(h.Name,@"(?:^|\s)(тема|тему|subject)\b",RI)))??throw new InvalidOperationException("Не нашёл поле темы.");
                await PutDraft(sub,d.Subject,ct);
            }
            return;
        }
        throw new InvalidOperationException("Не нашёл поле адресата.");
    }
    internal async Task<string> ComposeIn(Target w,Draft d,CancellationToken ct,Action? onSubmit=null,Action? onClear=null)
    {
        CheckFront(w);
        await Observe(w,ct);
        if(!d.Current)
        {
            if(Mail(d.App))await MailFields(w,d,ct);
            else if(!d.FromNotice||!await ExactRecipient(w,d,ct))await SelectContact(w,d,ct);
        }
        var ui=await Visible(w,ct,175);
        var editors=ui.Where(h=>h.IsEdit&&!h.Risk&&!IsSearch(h)&&!Regex.IsMatch(h.Name+" "+h.Id,@"тема|кому|subject|адрес|address|recipient|получатель|url|omnibox|копия|^to\b",RI)).ToArray();
        var writer=Unique(editors.Where(IsMessage));
        if(writer==null&&d.Current)writer=Unique(editors.Where(h=>h.Element.Current.HasKeyboardFocus&&h.Area.Height<w.Bounds.Height*.85));
        if(writer==null&&!Mail(d.App))writer=Unique(editors.Where(h=>h.Type==ControlType.Edit&&h.Spot.Y>w.Bounds.Top+w.Bounds.Height*.75));
        if(writer==null)throw new InvalidOperationException("Не вижу однозначного поля для текста.");
        if(!d.Current&&Mail(d.App)&&!ui.Any(h=>h.Name.Contains(d.Person,StringComparison.OrdinalIgnoreCase)||h.IsEdit&&Regex.IsMatch(h.Name,@"^(кому|to|получатели|recipients)\b",RI)&&ReadField(h)==d.Person))
            throw new InvalidOperationException("Не смог проверить адресата.");
        if(d.FromNotice&&!await ExactRecipient(w,d,ct))throw new InvalidOperationException("Не совпало точное имя в шапке чата.");
        await PutDraft(writer,d.Body,ct);
        if(d.FromNotice)return await Deliver(d,writer,ct,onSubmit,onClear);
        pending=null;drafted=d;draftedAt=writer;editUntil=Environment.TickCount64+120000;
        if(prefs.IndexVisibleChats&&!d.Current&&!Mail(d.App)&&d.Person!=""&&AppOf(w)==d.App)Book.Remember(d.App,[d.Person]);
        if(d.Send)return await Deliver(d,writer,ct);
        pointer.Finish(true,"Черновик");
        return "Написал в "+d.App+(d.Current?"":" · "+d.Person)+". Не отправлял.\n"+d.Body;
    }
}
