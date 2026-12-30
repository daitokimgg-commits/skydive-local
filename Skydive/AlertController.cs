using System.Windows.Interop;
using Windows.UI.Notifications.Management;
namespace Skydive;

internal sealed partial class Controller
{
    readonly NoticeQueue inbox=new();
    WindowsAlerts listener=new();
    readonly CancellationTokenSource stopPolling=new();
    long nextAlert,releaseBy;
    bool reading,replyRegistered;
    bool noticeConnected;
    internal static string NoticeState(bool quiet,bool focused)=>quiet
        ?"«Не мешай» скрывает сообщения. Они остаются в ленте."
        :focused?"Игра или видео · сообщения временно попадают только в ленту."
        :"Подключено к уведомлениям Windows · Telegram и Discord";
    void RefreshNoticeState()
    {
        if(!Settings.ChatAlerts||!noticeConnected)return;
        var state=NoticeState(Settings.Quiet,quietSession);
        if(Studio.NoticeStatus.Text!=state)Studio.NoticeStatus.Text=state;
    }
    int holdKey;
    void Privacy(bool hide){
        Settings.PrivateAlerts=hide;
        Island.MaskNotices=hide;
        Studio.MaskAlerts.IsChecked=hide;
        if(!testing)Settings.Save();
        if(hide&&Island.VisibleNotice!=null&&!Island.IsEditing)Island.HideNotice();
    }
    void BindAlerts()
    {
        Studio.MaskAlerts.IsChecked=Island.MaskNotices=Settings.PrivateAlerts;
        Studio.MaskAlerts.Click+=(_,_)=>Privacy(Studio.MaskAlerts.IsChecked==true);
        Studio.Alerts.IsChecked=Settings.ChatAlerts;
        Studio.NoticeStatus.Text=Settings.ChatAlerts?"Проверяю уведомления Windows…":"Уведомления отключены.";
        Studio.Alerts.Click+=async(_,_)=>{
            bool on=Studio.Alerts.IsChecked==true;
            Studio.Alerts.IsEnabled=false;
            if(on&&!testing&&!await WindowsAlerts.Request()){
                on=false;
                Studio.NoticeStatus.Text="Windows не дала доступ. Разреши чтение уведомлений в настройках конфиденциальности.";
            }else Studio.NoticeStatus.Text=on?"Проверяю подключение…":"Уведомления отключены.";
            if(disposed)return;
            Studio.Alerts.IsEnabled=true;Studio.Alerts.IsChecked=Settings.ChatAlerts=on;
            noticeConnected=false;listener=new();ClearNotifications();nextAlert=0;
            if(on){Settings.Quiet=false;Studio.SyncFocus();}
            if(!on)Island.HideNotice();
            if(!testing)Settings.Save();
        };
        Studio.ResumeAlerts.Click+=async(_,_)=>{
            if(!testing&&WindowsAlerts.Access()!=UserNotificationListenerAccessStatus.Allowed&&!await WindowsAlerts.Request()){
                Studio.NoticeStatus.Text="Windows не дала доступ. Разреши Sky читать уведомления в параметрах Windows.";return;
            }
            if(disposed)return;
            Settings.ChatAlerts=true;Studio.Alerts.IsChecked=true;Settings.Quiet=false;
            if(quietSession)Settings.AutoQuiet=false;
            quietSession=false;nextQuiet=0;nextAlert=0;Studio.SyncFocus();
            if(!testing)Settings.Save();
            Studio.NoticeStatus.Text="Проверяю подключение…";RefreshNoticeState();
        };
        Studio.TestNotice.Click+=(_,_)=>{
            if(Busy||voice.Mode==ListenMode.Enroll||Island.VisibleNotice!=null){Studio.NoticeStatus.Text="Сначала закончи текущее действие или ответ.";return;}
            if(voice.Mode is ListenMode.Once or ListenMode.Hold)Resume();
            Collapse();
            Island.Display(new("try","Telegram","Мини-Скай","Как насчёт кино сегодня вечером?",true,true));
        };
        Island.NoticeVisibility=opened=>{
            if(testing||hwnd==0)return;
            if(opened&&Island.ReplyPossible){
                string key=replyRegistered?dictationShortcut:"Ctrl + Alt + Пробел";
                Island.AnswerButton.ToolTip="Ответить · удерживай "+key;
                Island.ReplyMic.ToolTip="Надиктовать ответ · "+key;
            }
        };
        Island.DictateReply=hold=>{
            if(Busy||voice.Mode==ListenMode.Enroll){Island.EndDictation("","Дождись завершения текущего действия.");return;}
            replies.Cancel();voice.Follow(0);StartMix();
            if(hold&&holdKey==0)holdKey=0x46;
            releaseBy=Environment.TickCount64+61000;
            voice.Change(hold?ListenMode.DictateHold:ListenMode.Dictate,Settings.Microphone);
        };
        Island.StopDictating=()=>{
            Island.EndDictation("",null,false);holdKey=0;
            if(!disposed)Resume();
        };
        Island.PostReply=PostNotice;
    }

    async Task<ReplyResult> PostNotice(ChatNotice item,string text)
    {
        if(item.Demo)return new(true,"Тренировка · никому не отправлено");
        if(Busy||disposed||!Settings.ChatAlerts||Island.VisibleNotice!=item)return new(false,"Дождись завершения действия.");
        using var c=new CancellationTokenSource(TimeSpan.FromSeconds(40));
        job=c;Island.Busy=true;replies.Cancel();
        try{
            var result=await Agent.SendNotice(item,text,c.Token);
            if(result.Sent)WindowsAlerts.RemoveIfSame(item);
            return result;
        }
        catch(OperationCanceledException){return new(false,"Остановлено. Проверь чат перед повтором.",true);}
        catch(Exception){return new(false,"Не смог проверить чат. Текст сохранён в поле.");}
        finally{job=null;Island.Busy=false;Pointer.Dismiss();MoodOf(Mood.Idle);Studio.Live.Text=Settings.Listen?"Слушаю «Скай»":"Микрофон выключен";}
    }
    void CapsuleTick(long now)
    {
        if(testing)return;
        TickExtras(now);
        if(holdKey!=0&&(!Win.Down(holdKey)||now>releaseBy)){
            holdKey=0;if(voice.Mode==ListenMode.DictateHold)voice.Release();
        }
        if(!fetchingWeather&&DateTimeOffset.UtcNow>=checkWeather)_=RefreshWeather();
        if(Settings.ChatAlerts){
            if(!reading&&now>=nextAlert)_=CollectAlerts(now);
            if(desktopCapture==null&&desktopDraft==null&&!Settings.Quiet&&!quietSession&&Island.CanReceive&&voice.Mode is ListenMode.Wake or ListenMode.Off&&inbox.Next(now) is {} next)
                Island.Display(next);
        }
    }

    async Task CollectAlerts(long now)
    {
        reading=true;nextAlert=now+1000;
        var current=listener;
        try{
            if(WindowsAlerts.Access()!=UserNotificationListenerAccessStatus.Allowed){
                noticeConnected=false;Studio.NoticeStatus.Text="Нет разрешения Windows. Выключи и включи этот переключатель, чтобы запросить доступ.";
                inbox.Clear();nextAlert=now+30000;return;
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stopPolling.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            var entries=await current.Read(timeout.Token);
            if(disposed||current!=listener||!Settings.ChatAlerts)return;
            foreach(var entry in entries){historyFeed.Add(entry,now);if(!Settings.Quiet&&!quietSession)inbox.Add(entry,now);}
            noticeConnected=true;RefreshNoticeState();
        }catch(Exception){
            if(!disposed&&current==listener){
                noticeConnected=false;Studio.NoticeStatus.Text="Windows не вернула уведомления. Проверю ещё раз.";
                nextAlert=now+10000;
            }
        }finally{reading=false;if(current==listener)nextAlert=Math.Max(nextAlert,Environment.TickCount64+1000);}
    }
    void CloseCapsule()
    {
        if(replyRegistered)Win.UnregisterHotKey(hwnd,53);
        mixDown.Dispose();historyFeed.Clear();stopPolling.Cancel();stopPolling.Dispose();climate?.Cancel();climate?.Dispose();inbox.Clear();
    }
}
