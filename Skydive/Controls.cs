using System.Windows;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using Condition=System.Windows.Automation.Condition;
using A=System.Windows.Automation.AutomationElement;

namespace Skydive;

internal sealed record Hit(Target Window, A Element,string Name,string Id,ControlType Type,Rect Area,int Handle,bool Custom=false)
{
    internal Point Spot=>Win.Center(Area);
    internal int[]? Runtime {get;init;}
    internal string FullName {get;init;}="";
    internal string Hint {get;init;}="";
    internal string IconClass {get;init;}="";
    internal string VisualIcon {get;init;}="";
    internal string Label=>Name.Length>0?Name:VisualIcon!=""?VisualIcon:IconSemantics.Resolve(Hint)?.Label??Id;
    internal bool IsEdit=>Type==ControlType.Edit || Type==ControlType.Document;
    internal bool Risk=>Window.Console || Custom || Controls.Risky(Name+" "+Id+" "+Hint);
}

internal static class Controls
{
    static readonly ControlType[] Types=[ControlType.Button,ControlType.CheckBox,ControlType.ComboBox,ControlType.Hyperlink,ControlType.ListItem,ControlType.MenuItem,ControlType.RadioButton,ControlType.SplitButton,ControlType.TabItem,ControlType.TreeItem,ControlType.Edit,ControlType.Document,ControlType.Menu,ControlType.Slider,ControlType.Spinner];
    private static readonly Condition Targets=new OrCondition(Types.Select(t=>(Condition)new PropertyCondition(A.ControlTypeProperty,t)).ToArray());
    static readonly HashSet<string> NumberWords=["ноль","один","два","три","четыре","пять","шесть","семь","восемь","девять"];
    static readonly Dictionary<string,int> Numbers=NumberWords.Select((s,i)=>(s,i)).ToDictionary(q=>q.s,q=>q.i);
    internal static bool Risky(string text)=>Regex.IsMatch(text,
        @"(?i)(?:отправ|подтвер[дж]|удал|удали|купить|оплат|плат[её]ж|перевести деньги|подписа|заказать|публико|опублик|завершить|питание|сбросить|закры|выход|выйти|удаление|очистить историю|изменить пароль|войти|регистрац|установить|запустить код|выполнить|принять|разрешить|перезапис|сохранить|создать аккаунт|применить изменения|форматир|send|submit|publish|discard|purchase|sign ?in|log ?out|shut ?down|install|reset|delete|remove|publish|confirm|checkout|place order|pay ?now|buy|close|quit|exit|save|allow|approve|accept|runcommand|(?:^|\s)(?:да|yes|ok|ок|согласен|далее|next|продолжить|применить|запуск|run|ввод|enter)(?:\s|$))");
    public static bool Secure(string name)=>Regex.IsMatch(name,@"(?i)парол|пин.код|пинкод|одноразовый код|секретн.*ключ|password|passcode|security code|one.time code|credit card|cvv|secret.key");
    internal static void Check(Target w)
    {
        if(!w.Alive || Win.IsIconic(w.Hwnd) || !Win.IsWindowVisible(w.Hwnd) || !Win.IsWindowEnabled(w.Hwnd))
            throw new InvalidOperationException("Целевое окно недоступно. Разверни его и повтори команду.");
        if(w.Sensitive || (Win.Inspect(w.Hwnd)?.Sensitive??true)) throw new InvalidOperationException("Это защищённое окно.");
    }
    internal static List<Hit> List(Target w,bool includeNames=false,bool buttonsOnly=false)
    {
        Check(w);
        var bounds=w.Bounds;
        var root=A.FromHandle(w.Hwnd);
        var output=new List<Hit>();
        var cache=new CacheRequest {TreeScope=TreeScope.Element};
        foreach(var prop in new[]{A.RuntimeIdProperty,A.ControlTypeProperty,A.IsOffscreenProperty,A.IsEnabledProperty,A.NameProperty,A.AutomationIdProperty,A.BoundingRectangleProperty,A.NativeWindowHandleProperty,A.IsPasswordProperty,A.HelpTextProperty,A.ClassNameProperty})cache.Add(prop);
        using var active=cache.Activate();
        var items=root.FindAll(TreeScope.Descendants,buttonsOnly?new OrCondition(Types.Where(t=>t!=ControlType.Edit&&t!=ControlType.Document&&t!=ControlType.ListItem&&t!=ControlType.TreeItem&&t!=ControlType.Menu&&t!=ControlType.Slider&&t!=ControlType.Spinner).Select(t=>(Condition)new PropertyCondition(A.ControlTypeProperty,t)).ToArray()):includeNames?new OrCondition(Targets,new PropertyCondition(A.ControlTypeProperty,ControlType.Text)):Targets);
        foreach(A item in items)
        {
            try
            {
                var info=item.Cached;
                if(info.IsOffscreen||!info.IsEnabled||info.IsPassword)continue;
                var r=info.BoundingRectangle;
                if(r.IsEmpty||r.Width<2||r.Height<2||!bounds.Contains(Win.Center(r)))continue;
                string name=info.ControlType==ControlType.Document?"Документ":info.Name.Trim();
                if(Secure(name)||Secure(info.AutomationId))continue;
                bool button=info.ControlType==ControlType.Button||info.ControlType==ControlType.SplitButton||info.ControlType==ControlType.MenuItem||info.ControlType==ControlType.Hyperlink;
            string help=button?(info.HelpText??"").Trim():"";
            if(help.Length>159)help="";
            if(button&&Secure(help))continue;
            output.Add(new Hit(w,item,name[..Math.Min(name.Length,110)],info.AutomationId,info.ControlType,r,info.NativeWindowHandle){
                Runtime=item.GetCachedPropertyValue(A.RuntimeIdProperty) as int[],FullName=name,Hint=help,IconClass=button?info.ClassName??"":""
            });
                if(output.Count>=750)break;
            }
            catch(ElementNotAvailableException){ }
        }
        return output;
    }

    static string CalcButton(string name)
    {
        var key=Catalog.Key(name);
        if(Numbers.TryGetValue(key,out var n))key=n.ToString();
        if(key.Length==1 && char.IsDigit(key[0]))return "num"+key+"button";
        return (name.Trim() switch
        {
            "+"=>"plusbutton","-"=>"minusbutton","×" or "*"=>"multiplybutton","/" or "÷"=>"dividebutton","="=>"equalbutton","," or "."=>"decimalseparatorbutton",_=>""
        }) is {Length:>0} sign?sign:key switch
        {
            "плюс" or "сложить" or "добавить" or "plus"=>"plusbutton",
            "минус" or "вычесть" or "minus"=>"minusbutton",
            "умножить" or "умножитьна" or "умножение"=>"multiplybutton",
            "разделить" or "делить" or "разделитьна" or "деление"=>"dividebutton",
            "равно" or "равняется" or "итог" or "результат"=>"equalbutton",
            "очистить" or "очисти" or "сброс" or "c" or "с"=>"clearbutton","запятая" or "точка"=>"decimalseparatorbutton",_=>""
        };
    }
    internal static Hit Find(Target window,string text,bool edit=false)
    {
        var choices=List(window);
        string query=Catalog.Words(text);
        string k=Catalog.Key(query);
        bool calculator=window.Exe.Equals("CalculatorApp",StringComparison.OrdinalIgnoreCase)||window.Title.Contains("Калькулятор",StringComparison.OrdinalIgnoreCase);
        string calc=calculator?CalcButton(text):"";
        var exact=choices.FirstOrDefault(e=>calc.Length>0 && e.Id.Equals(calc,StringComparison.OrdinalIgnoreCase));
        if(exact!=null)return exact;
        if(!edit&&k.Length>0&&choices.Count(h=>Catalog.Key(h.Name)==k)>1)
            throw new InvalidOperationException("В окне несколько одинаковых элементов. Уточни расположение.");
        var semantic=edit?null:Agent.MatchButton(choices,text);if(semantic!=null)return semantic;
        var aliases=k switch
        {
            "поиск" or "найти" or "поиска" or "search"=>new[]{"поиск","search","найти","find","искать","полепоиска"},
            "меню"=>new[]{"меню","menu","гамбургер","навигация","navigation"},
            "настройки" or "параметры"=>new[]{"настройки","параметры","settings","preferences"},
            "новаявкладка" or "новуювкладку"=>new[]{"новаявкладка","newtab","добавитьвкладку"},
            "файл"=>new[]{"файл","file"}, "назад"=>new[]{"назад","back"},
            "плюс"=>new[]{"плюс","plus","добавить","+"}, "воспроизвести"=>new[]{"воспроизвести","play","пуск"},
            _=>new[]{k}
        };
        int Score(Hit h)
        {
            if(edit && !h.IsEdit)return 100;
            var name=Catalog.Key(h.Name);var id=Catalog.Key(h.Id);
            if(edit && k.Length==0)return h.Element.Current.HasKeyboardFocus?0:h.Type==ControlType.Document?1:2;
            if(h.Name.Equals(text.Trim(),StringComparison.OrdinalIgnoreCase))return 0;
            if(k.Length==0)return 100;
            if(name==k)return 1;
            if(id==k||aliases.Contains(name))return 2;
            if(aliases.Any(a=>a.Length>=3 && (name.StartsWith(a)||id.StartsWith(a))))return 4;
            if(aliases.Any(a=>a.Length>=3 && (name.Contains(a)||id.Contains(a))))return 6;
            return 100;
        }
        var ranked=choices.Select(e=>(e,s:Score(e))).Where(x=>x.s<100).OrderBy(x=>x.s).ToList();
        if(ranked.Count==0)
            throw new InvalidOperationException(edit?"Не нашёл доступного поля ввода. Выбери его и повтори.":$"Не вижу элемента «{text}» в окне {window.Exe}.");
        if(ranked.Count>1 && ranked[0].s==ranked[1].s && (ranked[0].e.Spot-ranked[1].e.Spot).Length>12)
            throw new InvalidOperationException("В окне несколько подходящих элементов. Уточни название.");
        return ranked[0].e;
    }
    internal static Hit PointAt(Target w,Point p,bool explicitPoint=true)
    {
        Check(w);
        if(!w.Bounds.Contains(p)||!Win.Exposed(w,p))throw new InvalidOperationException("Точка перекрыта или вышла за пределы окна.");
        var el=A.FromPoint(p);
        if(el.Current.IsPassword||Secure(el.Current.Name))throw new InvalidOperationException("Защищённое поле.");
        var c=el.Current;
        return new Hit(w,el,c.Name,c.AutomationId,c.ControlType,new Rect(p.X-1,p.Y-1,2,2),c.NativeWindowHandle,explicitPoint);
    }
    internal static void Validate(Hit h)
    {
        Check(h.Window);
        var c=h.Element.Current;
        if(h.Runtime is {Length:>0} identity&&!identity.SequenceEqual(h.Element.GetRuntimeId())||c.ControlType!=h.Type)
            throw new InvalidOperationException("Элемент заменён. Повтори команду.");
        if(!c.IsEnabled||c.IsOffscreen||c.IsPassword||Secure(c.AutomationId)||Secure(c.Name))
            throw new InvalidOperationException("Элемент больше недоступен.");
        if(!h.Custom&&!h.IsEdit&&h.Name.Length==0&&(h.Hint!=""||h.IconClass!=""||!string.IsNullOrEmpty(h.VisualIcon))&&
            (c.Name.Trim()!=""||h.IconClass!=""&&c.ClassName!=h.IconClass||h.Hint!=(c.HelpText??"").Trim()&&(h.Hint!=""||!string.IsNullOrWhiteSpace(c.HelpText))))
            throw new InvalidOperationException("Назначение кнопки изменилось. Ничего не нажал.");
        if(!c.BoundingRectangle.Contains(h.Spot) || !h.Window.Bounds.Contains(h.Spot) ||
           (!h.Custom && h.Type!=ControlType.Document && (c.AutomationId!=h.Id||c.Name.Trim()!=(h.FullName!=""?h.FullName:h.Name.Trim()))))
            throw new InvalidOperationException("Интерфейс изменился. Повтори команду.");
    }
    internal static void Invoke(Hit h, bool drive,CancellationToken cancel=default,Action? commit=null)
    {
        Validate(h);
        void Dispatch(){cancel.ThrowIfCancellationRequested();commit?.Invoke();}
        if(drive)
        {
            if(Win.GetForegroundWindow()!=h.Window.Hwnd || !Win.Exposed(h.Window,h.Spot) || (Win.Mouse-h.Spot).Length>3)
                throw new InvalidOperationException("Фокус или мышь изменились. Остановился.");
            Dispatch();Win.Send(new Win.Input{MouseFlags=2},new Win.Input{MouseFlags=4});
            return;
        }
        if(!h.Custom)
        {
            if(h.Element.TryGetCurrentPattern(InvokePattern.Pattern,out var inv)){Dispatch();((InvokePattern)inv).Invoke();return;}
            if(h.Element.TryGetCurrentPattern(TogglePattern.Pattern,out var tog)){Dispatch();((TogglePattern)tog).Toggle();return;}
            if(h.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var sel)){Dispatch();((SelectionItemPattern)sel).Select();return;}
            if(h.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var xp))
            {
                var item=(ExpandCollapsePattern)xp;
                var expanded=item.Current.ExpandCollapseState==ExpandCollapseState.Expanded;Dispatch();if(expanded)item.Collapse();else item.Expand();
                return;
            }
        }
        // Coordinate delivery is window-local, never use a global fallback in background mode.
        var pt=new Win.XY(h.Spot);
        if(!Win.Exposed(h.Window,h.Spot))throw new InvalidOperationException("Точка скрыта другим окном.");
        var hwnd=Win.WindowFromPoint(pt);
        if(Win.GetAncestor(hwnd,2)!=h.Window.Hwnd || !Win.ScreenToClient(hwnd,ref pt))throw new InvalidOperationException("Окно изменилось.");
        nint coord=(pt.X&0xffff)|(pt.Y<<16);
        Dispatch();if(!Win.PostMessageW(hwnd,0x201,1,coord)||!Win.PostMessageW(hwnd,0x202,0,coord))throw new InvalidOperationException("Приложение отклонило щелчок.");
    }
    static void CheckField(Hit h)
    {
        Validate(h);
        if(!h.IsEdit||h.Window.Console||h.Window.Sensitive||h.Window.Exe.Equals("WindowsTerminal",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ввод доступен в обычном текстовом поле.");
        if(h.Element.Current.IsPassword||Secure(h.Name+" "+h.Id))throw new InvalidOperationException("Защищённое поле.");
    }
    internal static void Type(Hit h,string text,bool drive,CancellationToken cancel,bool focusedOnly=false)
    {
        cancel.ThrowIfCancellationRequested();
        CheckField(h);
        if(text.Length==0||text.Length>2500||text.Any(char.IsControl))throw new InvalidOperationException("Для диктовки нужна одна строка до 2500 символов.");
        if(drive)
        {
            if(Win.GetForegroundWindow()!=h.Window.Hwnd)throw new InvalidOperationException("Окно больше не активно.");
            cancel.ThrowIfCancellationRequested();
            if(!focusedOnly)h.Element.SetFocus();
            if(!h.Element.Current.HasKeyboardFocus || A.FocusedElement.Current.IsPassword)throw new InvalidOperationException("Не получил фокус ввода.");
            foreach(var part in text.Chunk(20))
            {
                cancel.ThrowIfCancellationRequested();
                if(Win.GetForegroundWindow()!=h.Window.Hwnd||!h.Element.Current.HasKeyboardFocus||h.Element.Current.IsPassword||
                    focusedOnly&&h.Runtime!=null&&!A.FocusedElement.GetRuntimeId().SequenceEqual(h.Runtime))
                    throw new InvalidOperationException("Фокус изменился.");
                cancel.ThrowIfCancellationRequested();
                Win.Send(part.SelectMany(c=>new[]{new Win.Input{Type=1,Scan=c,KeyFlags=4},new Win.Input{Type=1,Scan=c,KeyFlags=6}}).ToArray());
            }
            return;
        }
        var hwnd=(nint)h.Handle;
        if(hwnd!=0 && Win.GetAncestor(hwnd,2)==h.Window.Hwnd && Regex.IsMatch(Win.Class(hwnd),@"(?i)^(?:edit$|richedit)"))
        {
            cancel.ThrowIfCancellationRequested();
            if(Win.SendMessageTimeoutW(hwnd,0xc2,1,text,2,1400,out _)==0)throw new InvalidOperationException("Окно не приняло текст.");
            return;
        }
        if(h.Element.TryGetCurrentPattern(ValuePattern.Pattern,out var pattern))
        {
            var value=(ValuePattern)pattern;
            if(!value.Current.IsReadOnly)
            {
                var old=value.Current.Value;
                if(old.Length>12000)throw new InvalidOperationException("Большой документ. Используй режим «Мышь».");
                cancel.ThrowIfCancellationRequested();
                value.SetValue(old+text);
                if(!value.Current.Value.EndsWith(text,StringComparison.Ordinal))throw new InvalidOperationException("Поле не подтвердило ввод.");
                return;
            }
        }
        throw new InvalidOperationException("Нет фонового ввода у этого поля. Выбери режим «Мышь».");
    }
    internal static void Scroll(Target w,Point p,int amount,bool drive)
    {
        Check(w);
        if(!Win.Exposed(w,p))throw new InvalidOperationException("Место прокрутки перекрыто.");
        var pt=new Win.XY(p);
        if(drive)
        {
            if(Win.GetForegroundWindow()!=w.Hwnd || (Win.Mouse-p).Length>3)throw new InvalidOperationException("Положение мыши изменилось.");
            Win.Send(new Win.Input{MouseFlags=0x800,MouseData=unchecked((uint)(amount*120))});return;
        }
        var el=A.FromPoint(p);
        for(int i=0;i<8 && el!=null;i++)
        {
            if(el.TryGetCurrentPattern(ScrollPattern.Pattern,out var sp)&&((ScrollPattern)sp).Current.VerticallyScrollable)
            {
                var scroll=(ScrollPattern)sp;
                scroll.Scroll(ScrollAmount.NoAmount,amount<0?ScrollAmount.LargeIncrement:ScrollAmount.LargeDecrement);return;
            }
            if(el.Current.NativeWindowHandle==w.Hwnd)break;
            el=TreeWalker.ControlViewWalker.GetParent(el);
        }
        var hwnd=Win.WindowFromPoint(pt);
        if(Win.GetAncestor(hwnd,2)!=w.Hwnd||!Win.PostMessageW(hwnd,0x20a,(amount*120)<<16,(pt.X&0xffff)|(pt.Y<<16)))throw new InvalidOperationException("Прокрутка недоступна.");
    }
}
