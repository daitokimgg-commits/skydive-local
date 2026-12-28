namespace Skydive;
internal sealed partial class Agent
{
    internal static bool SameHeader(string a,string b)=>a.Trim().Normalize().Equals(b.Trim().Normalize(),StringComparison.OrdinalIgnoreCase);
    async Task<bool> ExactRecipient(Target w,Draft d,CancellationToken ct)
    {
        if(AppOf(w)!=d.App||Catalog.Browser(w)||!w.Alive)return false;
        CheckFront(w);
        var headers=await HeaderNames(w,ct);
        return headers.Any(t=>SameHeader(t,d.Person));
    }

    internal static async Task FocusConversation(Target target,CancellationToken ct)
    {
        if(!target.Alive||target.Sensitive)return;
        Win.Activate(target);
        for(int i=0;i<18&&Win.GetForegroundWindow()!=target.Hwnd;i++){
            await Task.Delay(105,ct);
            if(i==2&&target.Alive&&!Win.IsIconic(target.Hwnd)&&Win.GetForegroundWindow()!=target.Hwnd){
                try{System.Windows.Automation.AutomationElement.FromHandle(target.Hwnd)?.SetFocus();}catch{}
            }
        }
        CheckFront(target);
    }

    internal async Task<ReplyResult> SendNotice(ChatNotice item,string text,CancellationToken ct,bool markRead=false)
    {
        if(item.Demo||!item.CanReply||item.App is not ("Discord" or "Telegram")||string.IsNullOrWhiteSpace(text)||
           text.Length>2000||text.Any(char.IsControl)||item.Title.Any(char.IsControl))return new(false,"Не удалось проверить адресата или текст.");
        if(prefs.Mode is WorkMode.Preview or WorkMode.Guide)return new(false,"Для отправки выйди из режима подсказок или предпросмотра.");
        var d=new Draft(item.App,item.Title,text,"",Send:true,FromNotice:true);
        var previous=mode;var previousWorking=working;var selected=Selected;
        bool attempted=false,cleared=false;
        try{
            mode=prefs.Mode;
            var windows=Win.Windows().Where(w=>!Catalog.Browser(w)&&AppOf(w)==item.App&&!w.Sensitive).ToArray();
            if(windows.Length>1)return new(false,"Открыто несколько окон "+item.App+". Оставь нужное окно.");
            Target? target=windows.SingleOrDefault();
            if(target==null){
                var app=Apps.Resolve(item.App);
                target=(await Open(app,true,ct)).Item2;
            }
            if(target==null||AppOf(target)!=item.App||Catalog.Browser(target))return new(false,"Открой приложение "+item.App+" и повтори.");
            await FocusConversation(target,ct);
            working=LastWindow=target;
            if(markRead){
                await Observe(target,ct);
                if(!await ExactRecipient(target,d,ct))await SelectContact(target,d,ct);
                if(!await ExactRecipient(target,d,ct))return new(false,"Не смог проверить точную переписку.");
                var mark=Unique((await Visible(target,ct)).Where(b=>!b.IsEdit&&Regex.IsMatch(b.Name,@"^(?:отметить (?:как )?прочитанн(?:ым|ое|ыми)|mark as read)$",RI)&&b.Spot.X>target.Bounds.Left+target.Bounds.Width*.45));
                if(mark!=null&&mark.Spot.Y<target.Bounds.Top+target.Bounds.Height*.85){
                    await Click(mark,false,ct);
                    return new(true,"Нажал «Прочитано»");
                }
                if(item.App=="Discord"){
                    var current=await Visible(target,ct,180);
                    bool callOrSearch=current.Any(t=>IsSearch(t)&&t.Element.Current.HasKeyboardFocus||
                        Regex.IsMatch(t.Name,@"^(?:ответить на звонок|отклонить звонок|входящий вызов|принять вызов|incoming call|decline call|accept call)$",RI));
                    if(!callOrSearch&&current.Any(t=>t.IsEdit&&IsMessage(t))&&await ExactRecipient(target,d,ct)){
                        ct.ThrowIfCancellationRequested();
                        Hotkey(target,27);
                        return new(true,"Команда прочтения · Discord");
                    }
                }
                return new(true,"Открыл чат · "+item.App);
            }
            string result=await ComposeIn(target,d,ct,()=>attempted=true,()=>cleared=true);
            if(cleared)return new(true,item.Title+" · поле ввода очистилось",true);
            if(!attempted)return new(false,result);
        }
        catch(InvalidOperationException e)when(!attempted){return new(false,e.Message);}
        catch(Exception)when(attempted){}
        finally{mode=previous;working=previousWorking;Selected=selected;}
        return new(false,"Проверь чат в "+item.App+". Повторно не отправляю.",true);
    }
}
