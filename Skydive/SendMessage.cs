using System.Windows.Automation;
using System.Windows;
namespace Skydive;
internal sealed partial class Agent
{
    static bool ShowsRecipient(List<Hit> elements,Draft d)
    {
        if(d.Current&&!Mail(d.App))return true;
        if(Mail(d.App))return Address(d.Person)&&elements.Any(h=>h.Name.Contains(d.Person,StringComparison.OrdinalIgnoreCase)||
            h.IsEdit&&Regex.IsMatch(h.Name,@"^(кому|to|получатели|recipients)\b",RI)&&ReadField(h)==d.Person);
        var names=MessageParser.Variants(d.Person);
        return elements.Any(h=>h.IsEdit&&IsMessage(h)&&names.Any(n=>h.Name.Contains(n,StringComparison.OrdinalIgnoreCase))||
           h.Type==ControlType.Text&&MatchesName(h.Name,names)&&h.Spot.Y<h.Window.Bounds.Top+144&&h.Spot.X>h.Window.Bounds.Left+h.Window.Bounds.Width*.34);
    }
    static bool SendIcon(Hit h)
    {
        if(h.Type!=ControlType.Button&&h.Type!=ControlType.SplitButton&&h.Type!=ControlType.Hyperlink)return false;
        string name=h.Name.Trim();
        if(IconSemantics.FromControl(h)?.Key=="send")return true;
        return Regex.IsMatch(name,@"^(?:отправить(?: сообщение| письмо)?|отправка сообщения|отправить сейчас|send(?: message| email| now)?|самол[её]тик|paper.?plane|➤|✈️?|➢|➜)(?:\s*(?:[\(\[].*|ctrl\s*\+\s*enter|enter))?$",RI)
            ||Regex.IsMatch(h.Id,@"^(?:btn[-_]?send|send[-_]?(?:btn|button|message|mail|messagebutton)?|paper[-_]?plane|compose[-_]?send|submit[-_]?message)$",RI);
    }
    internal static Hit? SendNear(List<Hit> ui,Hit? editor)
    {
        var buttons=ui.Where(SendIcon).Where(b=>!Checkout.MayCharge(b,"")&&!b.Window.Sensitive).ToArray();
        if(editor!=null){
            var adjacent=Unique(buttons.Where(b=>Math.Abs(b.Spot.Y-editor.Spot.Y)<Math.Max(85,editor.Area.Height)&&b.Spot.X>editor.Area.Left));
            return adjacent;
        }
        return Unique(buttons);
    }
    internal async Task<string> SendOpen(Target w,string channel,CancellationToken ct)
    {
        if(w.Sensitive||w.Console||channel=="")return "Открой чат с набранным сообщением.";
        await Foreground(w,ct);
        var ui=await Visible(w,ct);
        var editors=ui.Where(h=>h.IsEdit&&!IsSearch(h)&&!Controls.Secure(h.Label)&&h.Area.Height<w.Bounds.Height*.85).ToList();
        var input=Unique(editors.Where(IsMessage))??Unique(editors.Where(e=>!Mail(channel)&&e.Spot.Y>w.Bounds.Top+w.Bounds.Height*.68&&e.Type==ControlType.Edit));
        var send=SendNear(ui,input);
        if(input!=null){
            var draft=await Ui(()=>{Controls.Validate(input);return ReadField(input);},ct);
            if(string.IsNullOrWhiteSpace(draft))return "Поле сообщения пустое или текст недоступен. Повторно ничего не отправляю.";
            if(!Mail(channel))return await Deliver(new(channel,"",draft,"",true,Send:true),input,ct);
            var to=Unique(editors.Where(h=>Regex.IsMatch(h.Name,@"^(кому|to|получатели|recipients)\b",RI)));
            if(to!=null&&await Ui(()=>ReadField(to),ct) is {} address&&Address(address))
                return await Deliver(new(channel,address,draft,"",true,Send:true),input,ct);
            return "Не смог проверить адресата письма.";
        }
        // Some messenger clients expose a Send button but hide the rich editor from UI Automation.
        if(!Mail(channel)&&send!=null&&send.Spot.Y>w.Bounds.Top+w.Bounds.Height*.55){
            string title=Win.Title(w.Hwnd);
            await Travel(w,send.Spot,false,ct);
            var fresh=SendNear(await Visible(w,ct),null);
            if(title!=Win.Title(w.Hwnd)||fresh==null||(send.Spot-fresh.Spot).Length>4)return "Чат изменился, ничего не отправил.";
            await Ui(()=>{CheckFront(w);ct.ThrowIfCancellationRequested();Controls.Invoke(fresh,drive);return true;},ct);
            await pointer.Pulse(PointerState.Press,"Отправка",160,ct);
            return "Нажал кнопку отправки в "+channel+". Не вижу подтверждения доставки.";
        }
        return "Не нашёл поле и кнопку отправки в открытом чате.";
    }

    internal async Task<string> Deliver(Draft d,Hit h,CancellationToken ct,Action? onSubmit=null,Action? onClear=null)
    {
        var w=h.Window;
        if(guide||preview)return "Отправить подготовленное сообщение.";
        CheckFront(w);ct.ThrowIfCancellationRequested();
        if(!h.IsEdit||w.Sensitive||w.Console||d.Body.Length==0)return "Не вижу проверенного текста для отправки.";
        var ui=await Visible(w,ct);
        if(d.FromNotice?!await ExactRecipient(w,d,ct):!ShowsRecipient(ui,d))
        {
            if(d.FromNotice||Mail(d.App)||!await IsRecipient(w,d,ct))return "Адресат не совпал. Текст остался в черновике.";
        }
        var button=SendNear(ui,h);
        if(button==null&&!Mail(d.App)&&h.Spot.Y>w.Bounds.Top+w.Bounds.Height*.55){
            var possible=ui.Where(b=>b.Type==ControlType.Button&&!Checkout.MayCharge(b,"")&&
                b.Spot.X>h.Area.Right-45&&Math.Abs(b.Spot.Y-h.Spot.Y)<65&&b.Area.Width<105&&!Controls.Risky(b.Label)).ToList();
            if(possible.Count>0){
                try{
                    var icon=Eyes==null?null:await PictureButton(Eyes,w,"самолётик",possible,ct);
                    if(icon?.VisualIcon=="send")button=icon;
                    else icon=await Locate(w,"Именно кнопка с бумажным самолётиком или стрелкой отправки справа от непустого поля чата. Не голос, не вложение. Если не видишь такую, ответь found=false.",ct);
                    if(icon!=null&&button==null)button=Unique(possible.Where(b=>b.Area.Contains(icon.Spot)));
                }catch(Exception e)when(e is not OperationCanceledException){Paths.Log("send-icon",e);}
            }
        }
        if(Mail(d.App)&&button==null)return "Не нашёл одну кнопку отправки письма. Оставил черновик.";
        var initialTitle=Win.Title(w.Hwnd);
        if(button!=null)await Travel(w,button.Spot,false,ct);
        else await Travel(w,h.Spot,false,ct);
        ct.ThrowIfCancellationRequested();
        await Ui(()=>{
            Controls.Validate(h);CheckFront(w);
            if(initialTitle!=Win.Title(w.Hwnd))throw new InvalidOperationException("Сменился чат. Сообщение не отправлено.");
            if(ReadField(h)!=d.Body)throw new InvalidOperationException("Содержимое черновика изменилось. Ничего не отправлял.");
            if(button==null&&!h.Element.Current.HasKeyboardFocus)h.Element.SetFocus();
            return true;
        },ct);
        // Consume once before delivery. A slow or uncertain response must never cause a retry.
        if(button!=null)await RecheckPicture(button,ct);
        if(d.FromNotice){
            if(!await ExactRecipient(w,d,ct))return "Переписка сменилась перед отправкой.";
        }else{draftedAt=null;drafted=null;pending=null;pendingUntil=editUntil=0;}
        ct.ThrowIfCancellationRequested();
        await Ui(()=>{
            CheckFront(w);ct.ThrowIfCancellationRequested();
            if(ReadField(h)!=d.Body)throw new InvalidOperationException("Черновик изменился.");
            if(button!=null){onSubmit?.Invoke();Controls.Invoke(button,drive);}
            else
            {
                if(!h.Element.Current.HasKeyboardFocus||h.Element.Current.IsPassword||IsSearch(h))throw new InvalidOperationException("Изменился фокус поля.");
                onSubmit?.Invoke();Hotkey(w,13);
            }
            return true;
        },ct);
        await pointer.Pulse(PointerState.Press,"Отправка",125,ct);
        bool cleared=false;
        for(int i=0;i<13;i++)
        {
            await Task.Delay(105,ct);
            try
            {
                if(!w.Alive)break;
                if(await Ui(()=>ReadField(h)=="",ct)){cleared=true;break;}
            }
            catch(ElementNotAvailableException){break;}
        }
        if(!cleared)return "Передал отправку в "+d.App+". Приложение не подтвердило результат. Повторно не отправляю.";
        onClear?.Invoke();pointer.Finish(true,"Отправлено");
        return "Передал сообщение в "+d.App+(d.Person!=""?" · "+d.Person:"")+". Поле ввода очистилось.";
    }
}
