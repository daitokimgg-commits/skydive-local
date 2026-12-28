using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Skydive;

// A notification is data from another person, never a command or a model prompt.
internal sealed record ChatNotice(string Key,string App,string Title,string Body,bool CanReply,bool Demo=false)
{
    internal static string? Channel(string name,string id)
    {
        if(Regex.IsMatch(id,@"chrome|brave|msedge|firefox|opera|vivaldi|yandexbrowser",Language.I))return null;
        if(Regex.IsMatch(name.Trim(),@"^Telegram(?: Desktop)?$",Language.I)||Regex.IsMatch(id,@"^(?:TelegramDesktop(?:\.|_|!|$)|TelegramMessengerLLP\.TelegramDesktop_)",Language.I))return "Telegram";
        if(Regex.IsMatch(name.Trim(),@"^Discord(?: (?:Canary|PTB))?$",Language.I)||Regex.IsMatch(id,@"^(?:com\.squirrel\.Discord(?:PTB|Canary)?\.Discord(?:PTB|Canary)?|Discord(?:PTB|Canary)?)$",Language.I))return "Discord";
        return null;
    }
    static string Clean(string s)=>Regex.Replace(s,@"[\p{Cc}\u200B\u200E\u200F\u202A-\u202E\u2066-\u2069]+"," ").Trim();
    static bool Generic(string text)=>Regex.IsMatch(text,@"^(?:(?:\d+|новое|новых|new)\s+)?(?:сообщени[еяй]|messages?|уведомлени[еяй]|notifications?|пропущенный звонок|missed call)(?:\s+.*)?$|^(?:входящий звонок|секретный чат|ответить|reply|новые сообщения|вам пришло сообщение|you have a new message)\b",Language.I);
    internal static ChatNotice? Parse(string key,string channel,IEnumerable<string> content)
    {
        if(channel is not ("Telegram" or "Discord"))return null;
        var lines=content.SelectMany(s=>s.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries)).Select(Clean).Where(s=>s!="").Take(6).ToList();
        if(lines.Count>0&&Channel(lines[0],"")==channel)lines.RemoveAt(0);
        if(lines.Count==0)return null;
        string title=lines[0],body=string.Join(" ",lines.Skip(1));
        if(body.Length==0){
            int colon=title.IndexOf(": ",StringComparison.Ordinal);
            if(colon is >0 and <110){body=title[(colon+2)..];title=title[..colon];}
            else {body=title;title=channel;}
        }
        bool reply=title.Length is >=2 and <=110&&!Generic(title)&&title!=channel&&!Generic(body)&&body!=""&&
            !Regex.IsMatch(title,@"(?:^#|[»›→]|: |…|\.\.\.| \(\d+\)|\s(?:в|in) [#@]|[\(\[]#|,\s*#| \| )",Language.I);
        if(channel=="Discord"&&Regex.IsMatch(title,@"(?:\(#?.+, .+\)| #|^@everyone|^@here|^Discord )",Language.I))reply=false;
        return new(key,channel,title[..Math.Min(title.Length,115)],body[..Math.Min(body.Length,800)],reply);
    }
}

internal sealed class WindowsAlerts
{
    DateTimeOffset enabledAt=DateTimeOffset.UtcNow;
    readonly HashSet<string> seen=new();
    readonly Queue<string> order=new();
    internal static UserNotificationListenerAccessStatus Access(){
        try{return UserNotificationListener.Current.GetAccessStatus();}
        catch{return UserNotificationListenerAccessStatus.Unspecified;}
    }
    internal static async Task<bool> Request()
    {
        try{
            return Access()==UserNotificationListenerAccessStatus.Allowed||
                await UserNotificationListener.Current.RequestAccessAsync()==UserNotificationListenerAccessStatus.Allowed;
        }catch{return false;}
    }
    internal static void RemoveIfSame(ChatNotice item)
    {
        if(item.Demo||!uint.TryParse(item.Key.Split('.')[0],out uint id))return;
        try{
            var feed=UserNotificationListener.Current;
            var n=feed.GetNotification(id);
            if(n!=null&&item.Key==n.Id+"."+n.CreationTime.UtcTicks&&
                ChatNotice.Channel(n.AppInfo.DisplayInfo.DisplayName,n.AppInfo.AppUserModelId)==item.App)
                feed.RemoveNotification(id);
        }catch{}
    }
    internal static async Task<int> Probe()
    {
        var results=await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
        return results.Count;
    }
    internal async Task<List<ChatNotice>> Read(CancellationToken ct)
    {
        List<ChatNotice> added=[];
        var list=await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast).AsTask(ct);
        var now=DateTimeOffset.UtcNow;
        foreach(var n in list.OrderBy(item=>item.CreationTime)){
            ct.ThrowIfCancellationRequested();
            try{
                if(n.CreationTime<enabledAt||now-n.CreationTime>TimeSpan.FromSeconds(90)||n.CreationTime-now>TimeSpan.FromMinutes(1))continue;
                string key=n.Id+"."+n.CreationTime.UtcTicks;
                if(!seen.Add(key))continue;
                order.Enqueue(key);while(order.Count>256)seen.Remove(order.Dequeue());
                string name="",id="";
                try{id=n.AppInfo.AppUserModelId;}catch{}
                try{name=n.AppInfo.DisplayInfo.DisplayName;}catch{}
                if(ChatNotice.Channel(name??"",id??"") is not {} channel)continue;
                var visual=n.Notification.Visual;
                var binding=visual.GetBinding(KnownNotificationBindings.ToastGeneric)??visual.Bindings.FirstOrDefault();
                if(binding!=null&&ChatNotice.Parse(key,channel,binding.GetTextElements().Select(t=>t.Text)) is {} message)added.Add(message);
            }catch(Exception){/* Windows may remove a toast during enumeration. */}
        }
        return added;
    }
}

internal sealed class NoticeQueue
{
    readonly Queue<(ChatNotice notice,long at)> pending=new();
    internal void Add(ChatNotice item,long now)
    {
        if(pending.Any(e=>e.notice.Key==item.Key))return;
        while(pending.Count>=10)pending.Dequeue();
        pending.Enqueue((item,now));
    }
    internal void Clear()=>pending.Clear();
    internal ChatNotice? Next(long now)
    {
        while(pending.TryDequeue(out var pair))if(now-pair.at<90000)return pair.notice;
        return null;
    }
}
