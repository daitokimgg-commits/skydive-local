using NAudio.CoreAudioApi;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Forms=System.Windows.Forms;
namespace Skydive;

internal sealed class SkyCountdown
{
    internal long Deadline {get;private set;}
    internal string Label {get;private set;}="";
    internal string Remaining(long now)
    {
        if(Deadline<=0)return "";
        var left=TimeSpan.FromSeconds(Math.Max(0,(Deadline-now+999)/1000));
        return left.TotalHours>=1?((int)left.TotalHours)+left.ToString(@"\:mm\:ss"):left.ToString(@"mm\:ss");
    }
    internal bool Due(long now)=>Deadline>0&&now>=Deadline;
    internal void Stop()=>Deadline=0;
    internal string? Interpret(string raw,long now)
    {
        var s=raw.ToLowerInvariant().Replace('ё','е').Trim(' ','.','!','?');
        if(Regex.IsMatch(s,@"^(?:выключи|убери|останови|отмени|сбрось|сними|стоп) (?:мой )?(?:таймер|отсчет)$|^таймер стоп$")){
            Stop();return "Таймер выключен.";
        }
        if(Regex.IsMatch(s,@"^(?:сколько (?:еще )?осталось(?: на таймере)?|таймер|время таймера)$"))return Deadline==0?"Таймер не запущен.":"Осталось "+Remaining(now)+".";
        if(!Regex.IsMatch(s,@"^(?:(?:включи|запусти|поставь|поставить|сделай|заведи|начни) )?(?:(?:обратный )?отсчет|таймер|засеки|отсчитай|напомни (?:мне )?через)\b"))return null;
        string[] words=["ноль","одна","две","три","четыре","пять","шесть","семь","восемь","девять","десять","одиннадцать","двенадцать","тринадцать","четырнадцать","пятнадцать","шестнадцать","семнадцать","восемнадцать","девятнадцать","двадцать"];
        s=Regex.Replace(s,@"\bполчаса\b","30 минут");
        s=Regex.Replace(s,@"\bполторы минуты\b","90 секунд");
        s=Regex.Replace(s,@"\bполтора часа\b","90 минут");
        s=Regex.Replace(s,@"\b[а-я]+\b",m=>m.Value switch{"один" or "одну"=>"1","два"=>"2","тридцать"=>"30","сорок"=>"40","пятьдесят"=>"50","шестьдесят"=>"60",var x when Array.IndexOf(words,x)>=0=>Array.IndexOf(words,x).ToString(),_=>m.Value});
        s=Regex.Replace(s,@"\b([2-6])0 ([1-9])\b","$1$2");
        var parts=Regex.Matches(s,@"(?<![\d.,\-])\b(\d{1,6})?\s*(час(?:а|ов|ик)?|ч|минут(?:у|ы|ку)?|мин|м|секунд(?:у|ы|очку)?|сек|с)\b");
        long seconds=0;
        foreach(Match p in parts){
            long n=long.TryParse(p.Groups[1].Value,out long k)?k:1;
            seconds+=n*(p.Groups[2].Value[0] switch{'ч'=>3600,'м'=>60,_=>1});
        }
        if(seconds<1||seconds>86400||Regex.IsMatch(s,@"\d[,.]\d|-\s*\d"))return "Скажи время от секунды до суток. Например, «засеки пять минут».";
        Label=s[(parts[^1].Index+parts[^1].Length)..].Trim(' ',':',',','-');
        if(Label.Length>90)Label=Label[..90];
        Deadline=now+seconds*1000;return "Засёк "+Remaining(now)+(Label==""?".":" · "+Label);
    }
}
internal sealed class NoticeHistory
{
    readonly List<(ChatNotice Item,long Time)> items=[];
    void Prune(long n)=>items.RemoveAll(x=>n-x.Time>=3600000);
    internal void Clear()=>items.Clear();
    internal void Add(ChatNotice item,long now)
    {
        Prune(now);
        if(item.Demo)return;
        items.RemoveAll(x=>x.Item.Key==item.Key);
        items.Insert(0,(item,now));
        if(items.Count>20)items.RemoveAt(20);
    }
    internal ChatNotice[] Recent(long now){Prune(now);return items.Select(x=>x.Item).ToArray();}
}
internal sealed class SpeechMix : IDisposable
{
    MMDeviceEnumerator? endpoints;MMDevice? output;
    readonly List<(AudioSessionControl Session,float Old,float Low)> restore=[];
    internal static bool Eligible(string name)=>Regex.IsMatch(name,@"^(?:spotify|dotify|music\.application|yandexmusic|яндекс музыка|yandex\.music|vlc|aimp|wmplayer|musicbee|foobar2000|zuneMusic|microsoft\.media\.player|mpc-hc64|chrome|msedge|firefox|browser|opera|brave|vivaldi)$",Language.I);
    internal static bool Unchanged(float level,float saved)=>Math.Abs(level-saved)<.0008f;
    internal void Begin()
    {
        if(output!=null)return;
        try{
            endpoints=new();output=endpoints.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            var sessions=output.AudioSessionManager.Sessions;
            for(int i=0;i<sessions.Count;i++){
                var s=sessions[i];
                try{
                    int pid=(int)s.GetProcessID;
                    if(pid<=0||pid==Environment.ProcessId||s.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)continue;
                    using var p=Process.GetProcessById(pid);
                    if(!Eligible(p.ProcessName))continue;
                    var volume=s.SimpleAudioVolume;
                    if(volume.Mute||volume.Volume<.02f)continue;
                    float old=volume.Volume,low=old*.18f;
                    restore.Add((s,old,low));volume.Volume=low;
                }catch{}
            }
        }catch(Exception e){Paths.Log("focus",e);Dispose();}
    }
    public void Dispose()
    {
        foreach(var entry in restore)try{
            var v=entry.Session.SimpleAudioVolume;
            if(Unchanged(v.Volume,entry.Low))v.Volume=entry.Old;
        }catch{}
        restore.Clear();output?.Dispose();endpoints?.Dispose();output=null;endpoints=null;
    }
}
public partial class Island
{
    string timeLeft="";
    internal void Countdown(string s)
    {
        if(s==timeLeft)return;
        timeLeft=s;dialAt=0;ClockTick(Environment.TickCount64);
    }
    internal bool MaskedNotice=>masked;
    internal void NoticeList(ChatNotice[] list,int start,bool hidden,Action<ChatNotice> open,Action<int> change)
    {
        if(list.Length==0)return;
        ShowReply("Что я пропустил?"+new string(' ',220));
        Reply.Inlines.Clear();
        Reply.Inlines.Add(new Run($"Недавние   ·   {start+1}–{Math.Min(list.Length,start+4)} из {list.Length}"){FontWeight=FontWeights.SemiBold});
        void Link(string text,Action go){
            var h=new Hyperlink(new Run(text)){Foreground=Paint.Ink("AAE9FF"),TextDecorations=null};
            h.Click+=(_,e)=>{e.Handled=true;go();};
            Reply.Inlines.Add(h);
        }
        foreach(var (n,i) in list.Skip(start).Take(4).Select((v,i)=>(v,i))){
            Reply.Inlines.Add(new LineBreak());
            string label=hidden?"Новое сообщение":n.Title;
            Link($"{i+1}    {label[..Math.Min(26,label.Length)]}   ·   {n.App}",()=>open(n));
        }
        if(list.Length>4){
            Reply.Inlines.Add(new LineBreak());
            if(start>0)Link("‹  Новее     ",()=>change(start-4));
            if(start+4<list.Length)Link("Раньше  ›",()=>change(start+4));
        }
        Reply.ToolTip="Выбери уведомление или назови номер.";
        Expanded(490,list.Length>4?195:176,oldLeft,oldTop);
        transientUntil=Environment.TickCount64+24000;
    }
}
internal sealed partial class Controller
{
    readonly SkyCountdown watch=new();
    readonly NoticeHistory historyFeed=new();
    readonly SpeechMix mixDown=new();
    bool quietSession;
    long nextQuiet,restoreBy;
    string alarm="";
    (ChatNotice[] Items,int Page)? historyView;
    long historyUntil;
    ChatNotice? openAfterRequest;
    int pageAfterRequest=-1;
    void BindTools()
    {
        Studio.ClearFeed=ClearNotifications;
        Agent.CapsuleTool=Extras;
    }
    void ClearNotifications()
    {
        inbox.Clear();historyFeed.Clear();historyView=null;openAfterRequest=null;
        if(!Island.IsEditing)Island.HideNotice();
        if(Island.Reply.Inlines.OfType<Hyperlink>().Any()){Island.Compact(Settings.Compact);Island.Reply.Inlines.Clear();}
    }
    void StartMix()
    {
        if(!Settings.Duck||testing)return;
        restoreBy=Environment.TickCount64+67000;mixDown.Begin();
    }
    bool Focused()
    {
        if(!Settings.AutoQuiet)return false;
        if(Agent.Media.Now is {Playing:true,Video:true})return true;
        var h=Win.GetForegroundWindow();
        if(h==0||Win.Pid(h)==Environment.ProcessId)return false;
        var w=Win.Inspect(h);
        if(w==null||w.Exe.ToLowerInvariant() is "explorer" or "shellexperiencehost" or "searchhost")return false;
        if(Regex.IsMatch(w.Exe,@"^(obs64|obs32|obs|streamlabs|cs2|valorant-win64-shipping|fortniteclient-win64-shipping|robloxplayerbeta|dota2)$",Language.I))return true;
        return TaskbarLease.Fullscreen();
    }
    void TickExtras(long n)
    {
        if(restoreBy!=0&&(n>=restoreBy||!Settings.Duck)){mixDown.Dispose();restoreBy=0;}
        if(n>=nextQuiet){
            nextQuiet=n+1500;quietSession=Settings.ChatAlerts&&Focused();RefreshNoticeState();
            if(Settings.Quiet||quietSession)inbox.Clear();
            if(historyView!=null&&historyUntil<n){historyView=null;if(Island.Reply.Inlines.OfType<Hyperlink>().Any()){Island.Reply.Inlines.Clear();Island.Compact(Settings.Compact);}}
        }
        if(watch.Due(n)){
            alarm=watch.Label==""?"Время вышло!":"Время вышло · "+watch.Label;
            watch.Stop();Island.Pet.React(Mood.Joy,3000);Studio.Pet.React(Mood.Joy,3000);
        }
        Island.Countdown(watch.Remaining(n));
        if(alarm!=""&&!Busy&&!Island.IsEditing&&Island.VisibleNotice==null&&!Island.InDictation){
            if(Island.IsVisible)Island.ShowReply(alarm);else Studio.Live.Text=alarm;
            alarm="";
        }
    }
    string? Extras(string line)
    {
        string key=Catalog.Key(line);
        if(key is "немешай" or "включинемешай" or "тихийрежим" or "отключиуведомления" or "выключинемешай" or "включиуведомления" or "сновапоказывайуведомления" or "выключитихийрежим"){
            Settings.Quiet=key is "немешай" or "включинемешай" or "тихийрежим" or "отключиуведомления";
            if(Settings.Quiet){inbox.Clear();if(!Island.IsEditing)Island.HideNotice();}
            Settings.Save();Studio.SyncFocus();RefreshNoticeState();
            return Settings.Quiet?"Спрятал уведомления Ская. Скажи «Что я пропустил?», чтобы открыть ленту.":"Тихий режим выключен.";
        }
        if(key is "оставьтолькоголос" or "приглушаймузыку" or "неприглушаймузыку" or "вернизвукмузыки"){
            Settings.Duck=key is "оставьтолькоголос" or "приглушаймузыку";
            Settings.Save();Studio.SyncFocus();
            if(!Settings.Duck)mixDown.Dispose();
            return Settings.Duck?"При диктовке буду приглушать плееры и браузеры.":"Отключил приглушение.";
        }
        if(key is "чтояпропустил" or "чтояпропустила" or "покажиуведомления" or "последниеуведомления" or "откройленту" or "покажипропущенное"){
            var entries=historyFeed.Recent(Environment.TickCount64);
            if(entries.Length==0)return "За последний час в ленте Ская ничего нет.";
            historyView=(entries,0);pageAfterRequest=0;
            return "Открыл ленту. Нажми на имя или назови номер.";
        }
        if(historyView is {} view&&historyUntil>=Environment.TickCount64){
            var choice=Agent.OptionIndex(Regex.Replace(line,@"^(?:(?:открой|покажи|прочитай|выбери|сообщение|уведомление|номер|ответь на)\s+)+","",Language.I));
            if(choice>=0&&view.Page+choice<view.Items.Length){
                openAfterRequest=view.Items[view.Page+choice];return "Открыл уведомление.";
            }
            if(key is "раньше" or "дальше" or "новее" or "назад"){
                pageAfterRequest=Math.Clamp(view.Page+(key is "назад" or "новее"?-4:4),0,(view.Items.Length-1)/4*4);
                return "Показываю ленту.";
            }
        }
        return watch.Interpret(line,Environment.TickCount64);
    }
    internal ChatNotice[] DockNotices()=>Settings.ChatAlerts?historyFeed.Recent(Environment.TickCount64):[];
    internal void FromDock(ChatNotice item)
    {
        if(Studio.IsVisible)Collapse();
        OpenFromHistory(item);
    }
    void OpenFromHistory(ChatNotice item)
    {
        if(Island.IsEditing||Busy||!historyFeed.Recent(Environment.TickCount64).Contains(item))return;
        historyView=null;Island.HideNotice();Island.Reply.Inlines.Clear();Island.Display(item);
    }
    void RenderHistory(int page)
    {
        if(historyView is not {} view||Busy)return;
        historyView=(view.Items,page);historyUntil=Environment.TickCount64+25000;
        Island.NoticeList(view.Items,page,Settings.PrivateAlerts,OpenFromHistory,RenderHistory);
    }
    bool DrawDeferred()
    {
        if(openAfterRequest is {} n){
            openAfterRequest=null;if(Studio.IsVisible)Collapse();OpenFromHistory(n);return true;
        }
        if(pageAfterRequest<0)return false;
        if(Studio.IsVisible)Collapse();
        int page=pageAfterRequest;pageAfterRequest=-1;RenderHistory(page);return true;
    }
    async Task TranslateNotice(ChatNotice item,string query)
    {
        if(Island.IsEditing||Island.MaskedNotice||Busy)return;
        using var c=new CancellationTokenSource(55000);
        job=c;Island.Busy=true;
        Island.Snippet.Text="Перевожу…";
        try{
            string s=await Agent.TranslateText(item.Body,query,c.Token);
            if(Island.VisibleNotice==item&&!Island.MaskedNotice){Island.Snippet.Text=s;Island.Snippet.ToolTip=s;Island.ReadingNotice();}
        }catch{if(Island.VisibleNotice==item&&!Island.MaskedNotice)Island.Snippet.Text=item.Body;}
        finally{job=null;Island.Busy=false;MoodOf(Mood.Idle);}
    }
}
