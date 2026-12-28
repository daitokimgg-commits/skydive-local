using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
namespace Skydive;

internal sealed record Contact(string App,string Title,long Seen,string Alias="",bool Preferred=false);
internal sealed record ChatRow(string Title,Hit Item);

internal sealed class ChatBook
{
    const string FileName="dialogs.sky";
    readonly object gate=new();
    readonly List<Contact> entries=new();
    internal ChatBook()
    {
        try
        {
            if(!File.Exists(Paths.Data(FileName))||new FileInfo(Paths.Data(FileName)).Length>3_000_000)return;
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(FileName)),null,DataProtectionScope.CurrentUser);
            entries.AddRange(JsonSerializer.Deserialize<List<Contact>>(bytes)??[]);
        }
        catch(Exception e){Paths.Log("contact-load",e);}
    }
    static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static string Key(string t)=>Catalog.Key(t.TrimStart('@','#'));
    internal Contact[] All(){lock(gate)return entries.Where(e=>Now-e.Seen<30*86400||e.Preferred).OrderByDescending(e=>e.Seen).ToArray();}
    internal void Remember(string app,IEnumerable<string> names,string alias="")
    {
        if(app is not ("Telegram" or "Discord"))return;
        lock(gate)
        {
            bool changed=false;long now=Now;
            foreach(string name in names.Distinct())
            {
                if(!Valid(name))continue;
                int i=entries.FindIndex(e=>e.App==app&&Key(e.Title)==Key(name));
                var old=i<0?null:entries[i];
                if(old!=null&&now-old.Seen<300&&alias=="")continue;
                if(alias.Length>0)for(int j=0;j<entries.Count;j++)if(Key(entries[j].Alias)==Key(alias))entries[j]=entries[j] with{Preferred=false,Alias=""};
                var item=new Contact(app,name,now,alias!=""?alias:old?.Alias??"",alias!=""||old?.Preferred==true);
                if(i<0)entries.Add(item);else entries[i]=item;
                changed=true;
            }
            if(!changed)return;
            entries.RemoveAll(e=>!e.Preferred&&now-e.Seen>30*86400);
            if(entries.Count>8000)entries.RemoveRange(0,entries.Count-8000);
            Paths.SaveBytes(FileName,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(entries),null,DataProtectionScope.CurrentUser));
        }
    }
    internal void Forget(){lock(gate){entries.Clear();File.Delete(Paths.Data(FileName));}}
    internal Contact[] Resolve(string person,string app="")
    {
        var variants=MessageParser.Variants(person).Select(Key).Where(k=>k.Length>=2).ToHashSet();
        var pool=All().Where(c=>app==""||app==c.App).ToArray();
        var known=pool.Where(e=>e.Preferred&&variants.Contains(Key(e.Alias))).ToArray();
        if(known.Length==1)return known;
        return pool.Where(e=>variants.Contains(Key(e.Title))||variants.Contains(Key(e.Alias))).ToArray();
    }
    internal Contact[] Near(string person,string app="")
    {
        var variants=MessageParser.Variants(person).Select(Key).Where(n=>n.Length>=3).ToArray();
        int Score(string title){
            int best=99;
            foreach(string k in Regex.Split(title,@"[\s,./#\-]+").Select(Key).Append(Key(title)).Where(t=>t.Length>=3))
            foreach(string n in variants){
                if(k==n)best=0;
                else if(k.Length>=4&&n.Length>=4&&Math.Abs(k.Length-n.Length)<2){
                    int i=0;while(i<Math.Min(k.Length,n.Length)&&k[i]==n[i])i++;
                    if(k[(i+(k.Length>=n.Length?1:0))..]==n[(i+(n.Length>=k.Length?1:0))..])best=Math.Min(1,best);
                }
            }
            return best;
        }
        return All().Where(t=>app==""||app==t.App).Select(t=>(t,s:Score(t.Title))).Where(p=>p.s<2).OrderBy(p=>p.s).Take(5).Select(p=>p.t).ToArray();
    }
    static bool Valid(string s)=>s.Length is >0 and <=75&&Key(s).Length>=2&&!s.Contains('\n')&&
        !Regex.IsMatch(s,@"^(?:друзья|архив|новый чат|каналы|общие|поиск|запросы|запросы на переписку|настройки|магазин|сообщения|личные сообщения|серверы|поиск по сообщениям|глобальный поиск|найти|создать|добавить|nitro|магазин|играть|активность|друзья в сети|приглашения|friends|shop|search|new chat|все чаты|чат[ы]?|главная|новости discord|direct messages|discover|\d+\s*(?:новых|непрочитанных).*)$",Language.I);
    internal static string Title(string label)
    {
        var first=Regex.Split(label,@"[\r\n]|,\s*(?:непрочит|последнее|сообщен|онлайн|не в сети|в сети|чат с|группа|[0-9]+ непрочит)|\s*•\s*|\s*·\s*",Language.I)[0].Trim();
        first=Regex.Replace(first,@"^(?:(?:личные сообщения с|беседа с|личный чат с|чат с|диалог с|чат|канал|группа|пользователь|личные сообщения|direct messages with|direct message|group|channel|group dm|unread|не прочитано)[,:\s]+)+","",Language.I);
        if(first.Contains(": ")||first.Length>74)return "";
        first=Regex.Replace(first,@"(?:[, ]+\d+\s*(?:непрочит\w*|нов\w*|unread).*)$","",Language.I);
        return Valid(first)?first:"";
    }
    internal static List<ChatRow> Rows(Target w,string app,List<Hit> elements,List<(string Text,Point At)>? visual=null)
    {
        List<ChatRow> result=[];var b=w.Bounds;
        double maxX=b.Left+Math.Min(620,b.Width*.56);
        double dmTop=elements.Where(x=>x.Spot.X<maxX&&Regex.IsMatch(x.Name,@"^(?:личные сообщения|direct messages)$",Language.I)).Select(x=>x.Area.Bottom).DefaultIfEmpty(b.Top+72).Max();
        var candidates=elements.Where(h=>h.Area.Width>=110&&h.Area.Height>=24&&h.Area.Height<=158&&h.Spot.X<maxX&&h.Area.Left<b.Left+180&&h.Spot.Y>b.Top+55&&
            (h.Type==ControlType.ListItem||h.Type==ControlType.TreeItem||app=="Discord"&&h.Type==ControlType.Hyperlink)).OrderBy(t=>t.Spot.Y).ToList();
        foreach(var h in candidates)
        {
            if(app=="Discord"&&h.Spot.Y<dmTop-12)continue;
            if(result.Any(r=>Math.Abs(r.Item.Spot.Y-h.Spot.Y)<6))continue;
            string title=Title(h.Name);
            if(app=="Telegram")
            {
                // In Qt the accessibility label may also include the latest message.
                // Keep only the title line. If there is no separator, use its visual row.
                var at=visual?.Where(v=>v.At.X>h.Area.Left+h.Area.Height*.68&&v.At.X<h.Area.Right-45&&v.At.Y>h.Area.Top+3&&v.At.Y<h.Area.Top+h.Area.Height*.51)
                               .OrderBy(v=>v.At.Y).ThenBy(v=>v.At.X).FirstOrDefault();
                if(at is {} value&&value.Text!=null&&Valid(value.Text))title=Title(value.Text);
                else if(!h.Name.Contains('\n')&&!h.Name.Contains('\r')&&(h.Name.Contains(", ")||h.Name.Length>36))title="";
            }
            if(title!="")result.Add(new ChatRow(title,h));
        }
        return result;
    }
}
internal sealed partial class Agent
{
    internal readonly ChatBook Book=new();
    long nextIndexAt;
    bool indexing;
    int indexRevision;
    CancellationTokenSource? activeIndex;
    internal void InvalidateSources()
    {
        indexRevision++;activeIndex?.Cancel();nextIndexAt=0;InvalidateSurface();
    }
    internal async void IndexActive()
    {
        if(!prefs.AllowDesktopCommands||!prefs.IndexVisibleChats||indexing||Environment.TickCount64<nextIndexAt)return;
        int revision=indexRevision;
        nextIndexAt=Environment.TickCount64+1800;
        var w=Win.Inspect(Win.GetForegroundWindow());var app=AppOf(w);
        if(w==null||w.Console||w.Sensitive||app is not ("Telegram" or "Discord")||Catalog.Browser(w))return;
        nextIndexAt=Environment.TickCount64+24500;
        indexing=true;
        using var session=new CancellationTokenSource(9000);activeIndex=session;
        bool Current()=>!session.IsCancellationRequested&&prefs.AllowDesktopCommands&&prefs.IndexVisibleChats&&
            revision==indexRevision&&w.Alive&&Win.GetForegroundWindow()==w.Hwnd;
        try{
            var ui=await Task.Run(()=>Controls.List(w,true),session.Token).WaitAsync(TimeSpan.FromSeconds(5),session.Token);
            var rows=ChatBook.Rows(w,app,ui);
            if(!Current())return;
            Book.Remember(app,rows.Select(x=>x.Title));
            if(rows.Count==0&&prefs.ChatOcr&&Current()){
                using var feed=new ScreenFeed(Win.Center(w.Bounds));
                using var stop=CancellationTokenSource.CreateLinkedTokenSource(session.Token);stop.CancelAfter(4700);
                await feed.Ready(stop.Token);
                if(!Current())return;
                var side=DialogVision.Sidebar(w,ui,app);
                var labels=await DialogVision.Scan(feed,side,app,stop.Token);
                if(Current()&&prefs.ChatOcr)Book.Remember(app,labels.Select(t=>t.name));
            }
        }catch(OperationCanceledException){}catch(Exception e){Paths.Log("contact-index",e);}finally{activeIndex=null;indexing=false;}
    }
    async Task<List<ChatRow>> ChatRows(Target w,string app,CancellationToken ct)
    {
        var ui=await Visible(w,ct);
        List<(string Text,Point At)>? labels=null;
        if(app=="Telegram"&&Eyes!=null)
        {
            var b=w.Bounds;
            var part=new Rect(b.Left,b.Top,Math.Min(600,b.Width*.58),b.Height);
            try{labels=await Eyes.Words(part,false).WaitAsync(TimeSpan.FromSeconds(3),ct);}catch(Exception e)when(e is not OperationCanceledException){Paths.Log("list-ocr",e);}
        }
        var rows=ChatBook.Rows(w,app,ui,labels);
        if(Eyes!=null&&rows.Count==0&&Win.GetForegroundWindow()==w.Hwnd){
            var side=DialogVision.Sidebar(w,ui,app);
            var titles=await DialogVision.Scan(Eyes,side,app,ct);
            CheckFront(w);
            var byImage=await Ui(()=>{
                var list=new List<ChatRow>();
                foreach(var (name,point) in titles){
                    if(!Win.Exposed(w,point))continue;
                    try{var item=Controls.PointAt(w,point);if(!item.IsEdit)list.Add(new(name,item));}
                    catch(InvalidOperationException){ }
                }
                return list;
            },ct);
            rows.AddRange(byImage);
        }
        if(prefs.IndexVisibleChats)Book.Remember(app,rows.Select(r=>r.Title));
        return rows;
    }
    async Task<int> SyncDialogs(CancellationToken ct,bool deep=false,string app="")
    {
        int apps=0;
        var before=Win.Inspect(Win.GetForegroundWindow());
        foreach(string name in (app!=""?new[]{app}:new[]{"Telegram","Discord"}))
        {
            ct.ThrowIfCancellationRequested();
            try{
                var w=Win.Windows().FirstOrDefault(t=>AppOf(t)==name&&!Catalog.Browser(t));
                if(w==null&&deep)w=(await Open(Apps.Resolve(name),true,ct)).Item2;
                if(w==null||AppOf(w)!=name)continue;
                await Foreground(w,ct);
                Progress("Проверяю чаты · "+name);
                var rows=await ChatRows(w,name,ct);
                if(rows.Count==0){await Task.Delay(420,ct);rows=await ChatRows(w,name,ct);}
                if(rows.Count==0)continue;
                apps++;
                if(!deep)continue;
                var point=rows[rows.Count/2].Item.Spot;
                if(!Win.Exposed(w,point))continue;
                string Key(List<ChatRow> part)=>string.Join("\u001F",part.Select(t=>t.Title));
                var original=Key(rows);
                int offset=0;
                for(int phase=0;phase<2;phase++)
                {
                    int delta=phase==0?1:-1;
                    for(int i=0;i<60;i++)
                    {
                        ct.ThrowIfCancellationRequested();CheckFront(w);
                        if(!Win.Exposed(w,point))break;
                        string prev=Key(rows);
                        await Ui(()=>{Controls.Scroll(w,point,delta*4,false);return true;},ct);
                        await Task.Delay(210,ct);
                        var next=await ChatRows(w,name,ct);
                        if(next.Count==0||Key(next)==prev)break;
                        rows=next;offset+=delta;
                        if(i%5==1)Progress("Чатов в списке · "+Book.All().Length);
                    }
                }
                for(int i=0;i<Math.Abs(offset)&&Key(rows)!=original&&Win.GetForegroundWindow()==w.Hwnd;i++)
                {
                    if(!Win.Exposed(w,point))break;
                    await Ui(()=>{Controls.Scroll(w,point,offset<0?4:-4,false);return true;},ct);
                    await Task.Delay(80,ct);
                }
            }catch(Exception e)when(e is not OperationCanceledException){Paths.Log("contacts",e);}
        }
        if(before is {Alive:true}&&!before.Sensitive)Win.Activate(before);
        return apps;
    }
    async Task<string?> ContactRequest(string line,CancellationToken ct)
    {
        if(Regex.IsMatch(line,@"^(?:забудь|очисти|удали)\s+(?:список|базу|каталог|индекс)\s+(?:чатов|контактов|каналов)",RI))
        {if(!preview&&!guide)Book.Forget();return preview||guide?"Очистить локальный список.":"Удалил список Ская. Сами чаты на месте.";}
        if(Regex.IsMatch(line,@"^(?:покажи|какие|список|обнови|запомни|собери|просканируй|синхронизируй|проверь|сколько)\b.*\b(?:чаты|чатов|каналов|каналы|контакты|контактов|переписки)\b",RI))
        {
            if(preview||guide)return "Посмотреть доступные чаты и каналы.";
            string app=MessageParser.Channel(line);var matches=Book.All();
            if(matches.Length==0||Regex.IsMatch(line,@"обнови|собери|сканируй|синхронизируй|запомни|проверь",RI))
            {
                BeforeDesktop();await SyncDialogs(ct,true,app);matches=Book.All();
            }
            matches=matches.Where(t=>app==""||t.App==app).ToArray();
            if(matches.Length==0)return "Пока нет доступных имён. Открой список диалогов в Telegram или Discord и попроси обновить его.";
            return $"Доступно чатов и каналов — {matches.Length}. Список зависит от открытых разделов приложений.\n"+string.Join("\n",matches.Take(90).Select(c=>c.App+" · "+c.Title+(c.Alias!=""&&c.Alias!=c.Title?" ("+c.Alias+")":"")));
        }
        var tag=Regex.Match(line,@"^(?:запомни|считай)[, ]+(?:что )?(?:этот чат|это|вот это|этот канал)\s*(?:—|-|как)?\s*(.+)$",RI);
        if(tag.Success&&working!=null&&AppOf(working) is "Telegram" or "Discord")
        {
            if(preview||guide)return "Запомнить имя этого чата.";
            await Foreground(working,ct);
            var app=AppOf(working);var names=await HeaderNames(working,ct);
            if(names.Count==0)return "Не вижу название в шапке переписки.";
            Book.Remember(app,[names[0]],tag.Groups[1].Value);return "Запомнил «"+tag.Groups[1].Value+"» · "+app+" · "+names[0]+".";
        }
        return null;
    }
    async Task<List<string>> HeaderNames(Target w,CancellationToken ct)
    {
        var ui=await Visible(w,ct);var b=w.Bounds;
        var split=ui.Where(h=>h.Area.Left<b.Left+145&&h.Spot.X<b.Left+b.Width*.5&&(h.Type==ControlType.ListItem||IsSearch(h))&&h.Area.Width>155&&h.Area.Width<580).Select(h=>h.Area.Right).DefaultIfEmpty(b.Left+Math.Min(350,b.Width*.29)).Max();
        var rect=new Rect(split+2,b.Top+25,Math.Max(2,Math.Min(b.Right-split-5,510)),Math.Min(b.Height*.21,84));
        List<string> names=ui.Where(h=>rect.Contains(h.Spot)&&(h.Type==ControlType.Text||h.Type==ControlType.Hyperlink)&&h.Name.Length>1).OrderBy(h=>h.Spot.Y).Select(h=>h.Name).ToList();
        if(Eyes!=null&&Win.GetForegroundWindow()==w.Hwnd)
        {
            var labels=await Eyes.Words(rect,false).WaitAsync(TimeSpan.FromSeconds(3),ct);
            names.AddRange(labels.OrderBy(p=>p.At.Y).Select(p=>p.Text));
        }
        return names.Select(ChatBook.Title).Where(n=>n!="").Distinct().ToList();
    }
    async Task<string> ResolveRecipient(Draft d,CancellationToken ct)
    {
        var matches=Book.Resolve(d.Person);
        if(matches.Length==0&&!preview&&!guide)
        {
            BeforeDesktop();await SyncDialogs(ct,false);matches=Book.Resolve(d.Person);
            if(matches.Length==0){await SyncDialogs(ct,true);matches=Book.Resolve(d.Person);}
        }
        if(matches.Length==1)return await ContinueDraft(d with{App=matches[0].App,Person=matches[0].Title},ct);
        if(matches.Length>1)return AskNext("Нашёл разные переписки. Какая нужна?\n"+string.Join("\n",matches.Take(4).Select((v,i)=>$"{i+1}. {v.Title} · {v.App}")),async(n,c)=>{
            int index=OptionIndex(n);var byChannel=matches.Where(t=>t.App==MessageParser.Channel(n)).ToArray();
            var pick=index>=0&&index<matches.Length?matches[index]:byChannel.Length==1?byChannel[0]:null;
            if(pick==null)return "Назови приложение и точное имя.";
            Book.Remember(pick.App,[pick.Title],d.Person);
            return await ContinueDraft(d with{App=pick.App,Person=pick.Title},c);
        });
        var alternatives=Book.Near(d.Person,d.App);
        if(alternatives.Length>0)return AskNext("Есть похожие имена. Кому написать?\n"+string.Join("\n",alternatives.Select((t,i)=>$"{i+1}. {t.Title} · {t.App}")),async(n,c)=>{
            int index=OptionIndex(n);var one=alternatives.Where(t=>Catalog.Key(t.Title)==Catalog.Key(n)).ToArray();
            var pick=index>=0&&index<alternatives.Length?alternatives[index]:one.Length==1?one[0]:null;
            if(pick==null)return "Назови имя так, как оно указано в чате.";
            if(!guide&&!preview)Book.Remember(pick.App,[pick.Title],d.Person);
            return await ContinueDraft(d with{App=pick.App,Person=pick.Title},c);
        });
        return "Не нашёл «"+d.Person+"» в доступных чатах. В каком приложении искать? Или открой диалог и скажи «сюда».";
    }
}
