using Microsoft.Win32;
using System.Windows;
using System.Windows.Automation;
namespace Skydive;

internal static class SteamShelf
{
    internal sealed record Game(string Id,string Title);
    internal static List<Game> Games()
    {
        var games=new Dictionary<string,Game>();
        try{
            var steam=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
            if(steam==null)return [];
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){steam};
            string conf=Path.Combine(steam,"steamapps","libraryfolders.vdf");
            if(File.Exists(conf))foreach(var line in File.ReadLines(conf)){
                var match=Regex.Match(line,"\"path\"\\s*\"([^\"]+)\"");
                if(!match.Success)continue;
                var dir=match.Groups[1].Value.Replace(@"\\",@"\");
                if(Regex.IsMatch(dir,@"^[A-Za-z]:[\\/]"))roots.Add(dir);
            }
            foreach(string path in roots){
                try{
                    string dir=Path.Combine(path,"steamapps");
                    if(!Directory.Exists(dir))continue;
                    foreach(string file in Directory.EnumerateFiles(dir,"appmanifest_*.acf").Take(12000)){
                        var id=Regex.Match(Path.GetFileName(file),@"^appmanifest_(\d{1,12})\.acf$").Groups[1].Value;
                        if(id.Length<1)continue;
                        var name=File.ReadLines(file).Take(28).Select(l=>Regex.Match(l,"\"name\"\\s*\"([^\"]+)\"")).FirstOrDefault(m=>m.Success)?.Groups[1].Value;
                        if(!string.IsNullOrWhiteSpace(name)&&!Regex.IsMatch(name,"Steamworks Common|Redistributable|Proton |dedicated server",Language.I))games.TryAdd(id,new(id,name));
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(Exception e){Paths.Log("steam-shelf",e);}
        return games.Values.OrderBy(g=>g.Title).ToList();
    }
    internal static string Phonetic(string s)
    {
        string k=Catalog.Key(s);
        foreach(var (src,dst) in new (string,string)[]{("кс","x"),("дж","j"),("тч","ch"),("ей","ei"),("эй","ei"),("шь","sh"),("ий","i"),("ия","ia"),("ай","i"),("ау","au"),("оу","o")})k=k.Replace(src,dst);
        k=Catalog.Latin(k);
        foreach(var (src,dst) in new (string,string)[]{("ph","f"),("ght","t"),("ck","k"),("qu","kv"),("ea","i"),("oo","u"),("ee","i"),("ou","au"),("ow","au"),("sh","s"),("ch","h"),("th","t"),("x","ks"),("w","v"),("c","k"),("y","i"),("z","s")})k=k.Replace(src,dst);
        return Regex.Replace(Regex.Replace(k,@"([a-z])\1+","$1"),"[aeiou]","a").TrimEnd('a');
    }
    internal static int Rank(string q,string title)
    {
        string name=Catalog.Key(title),key=Catalog.Alias(q),raw=Catalog.Key(q);
        if(name==key||name==raw)return 0;
        if(raw.Length<2)return 100;
        if(name.Contains(key)&&key.Length>1||name.Contains(raw))return 1;
        string a=Phonetic(raw),b=Phonetic(name);
        if(a.Length<3)return 100;
        if(b==a)return 2;
        if(b.Contains(a))return 3;
        return a.Length>=5&&Language.Distance(a,b,2)<=Math.Max(1,Math.Min(2,a.Length/5))?4:100;
    }
}

internal sealed partial class Agent
{
    async Task<Target?> GetClient(string app,CancellationToken ct)
    {
        var w=Win.Windows().FirstOrDefault(t=>AppOf(t)==app&&!Catalog.Browser(t))??Win.Windows().FirstOrDefault(t=>AppOf(t)==app);
        if(w==null)w=(await Open(Apps.Resolve(app),true,ct)).Item2;
        if(w==null||AppOf(w)!=app)return null;
        await Foreground(w,ct);return w;
    }
    static Hit? SearchBox(List<Hit> ui,bool focused=false)
        =>ui.Where(h=>h.IsEdit&&h.Type!=ControlType.Document&&!h.Risk&&h.Area.Height<115&&h.Area.Width>45&&
              (IsSearch(h)||focused&&h.Element.Current.HasKeyboardFocus)&&(!focused||h.Element.Current.HasKeyboardFocus))
             .OrderByDescending(h=>h.Element.Current.HasKeyboardFocus).ThenBy(h=>h.Spot.Y).ThenBy(h=>h.Area.Width).FirstOrDefault();
    async Task<Hit?> OpenSearch(Target w,string app,bool messages,CancellationToken ct)
    {
        var ui=await Visible(w,ct);
        if(!messages&&app!="Discord"&&SearchBox(ui) is {} shown)return shown;
        bool quick=app=="Discord"&&!messages;
        if(quick||messages||app=="Steam"){
            Hotkey(w,17,(ushort)(quick?75:70));
            for(int i=0;i<5;i++){
                ui=await Visible(w,ct,i==0?260:155);
                if(SearchBox(ui,true) is {} edit)return edit;
            }
        }
        var buttons=ui.Where(h=>!h.Risk&&!h.IsEdit&&IsSearch(h)&&h.Type==ControlType.Button).ToArray();
        if(buttons.Length==1){
            await Click(buttons[0],false,ct);
            return SearchBox(await Visible(w,ct,280),true);
        }
        return null;
    }
    async Task SearchText(Hit field,string query,CancellationToken ct)
    {
        if(query.Length is <1 or >180||query.Any(char.IsControl))throw new InvalidOperationException("Сократи запрос для поиска.");
        string? value=await Ui(()=>ReadField(field),ct);
        if(value==null)throw new InvalidOperationException("Не могу проверить строку поиска.");
        if(value==query)return;
        if(value.Length>180||!IsSearch(field)&&value.Length!=0)throw new InvalidOperationException("В поле уже есть другой текст.");
        await PutDraft(field,query,ct,value);
    }
    async Task<string?> InApp(string line,CancellationToken ct)
    {
        string s=Language.Strip(line).TrimEnd(' ','.','!','?');
        var messenger=MessageParser.Channel(s);
        bool messageText=Regex.IsMatch(s,@"\b(?:сообщени[еяю]|сообщениях|текст|фразу|упоминани\w*|по переписке|в переписке|в текущем чате|по чату|слово|где писали)\b",RI);
        if(messenger==""&&messageText)messenger=AppOf(working);
        if(messenger is "Telegram" or "Discord"&&Regex.IsMatch(s,@"^(?:найди|поищи|отыщи|покажи|открой|перейди|зайди|посмотри|вбей)\b",RI)&&!Regex.IsMatch(s,@"\b(?:напиш\w*|отправ\w*|передай|сообщи|установи|папк\w*|скачай)\b",RI)){
            string q=MessageParser.WithoutChannel(s);
            q=Regex.Replace(q,@"^(?:(?:открой|найди|отыщи|вбей|поищи|посмотри|зайди|покажи|перейди|поиск|на|в|переписку|переписке|с|чат|чате|контакт|пользователя|по|чату|сообщения|сообщение|сообщениях|из|фразу|слово|канал|группу|ник|текущем|текст|где писали|упоминания|про|личку|диалог|на тему|по имени|мне|со словами|поиске|поиска|строке)[, :]+)+","",RI).Trim(' ',':','«','»','"');
            if(q.Length>0&&!Regex.IsMatch(q,@"^(?:найди|отыщи|вбей|поищи|посмотри|открой|чат|канал|чаты|контакты|зайди|перейди|покажи|личку|мне)$",RI)){
                bool enter=Regex.IsMatch(s,@"\b(?:открой|зайди|перейди)\b",RI);
                if(guide||preview)return (messageText?"Поиск сообщений":enter?"Открыть чат":"Поиск контакта")+" · "+messenger+" · "+q;
                var w=await GetClient(messenger,ct);
                if(w==null)return "Не вижу окно "+messenger+".";
                if(enter&&!messageText){
                    var found=Book.Resolve(q,messenger);if(found.Length==1)q=found[0].Title;
                    await SelectContact(w,new(messenger,q,"",""),ct);
                    return "Открыл чат · "+messenger+" · "+q;
                }
                var field=await OpenSearch(w,messenger,messageText,ct);
                if(field==null)return "Не вижу поиск в "+messenger+".";
                var options=Book.Resolve(q,messenger);
                if(!messageText&&options.Length==1)q=options[0].Title;
                await SearchText(field,q,ct);
                if(messageText){
                    if(messenger=="Discord"&&await Ui(()=>field.Element.Current.HasKeyboardFocus&&ReadField(field)==q,ct))Hotkey(w,13);
                    return "Ищу сообщения в "+messenger+" · "+q;
                }
                var match=await FindResult(w,field,MessageParser.Variants(q),messenger,ct);
                if(match!=null){await Travel(w,match.Spot,true,ct);return "Нашёл в поиске "+messenger+" · "+q;}
                return "Показал результаты "+messenger+". Однозначного совпадения нет.";
            }
        }
        const string steam=@"\b(?:(?:в|из|через|по|у меня в|на) )?(?:(?:своей|моей|моеи) )?(?:(?:библиотек[аеуи]|списк[ае] игр) )?(?:стим(?:а|е|у)?|steam)(?: библиотек[аеуи])?\b";
        if(Regex.IsMatch(s,steam,RI)&&Regex.IsMatch(s,@"\b(?:библиотек\w*|игры|найди|посмотри|есть ли|поищи|проверь|запусти|сыграем|отыщи|покажи)\b",RI)&&!Regex.IsMatch(s,@"магазин|покупк|купить|цен[ау]|скидк|распродаж|новости",RI)){
            string q=Regex.Replace(s,steam," ",RI);
            q=Regex.Replace(Regex.Replace(q,@"\b(?:найди|поищи|покажи|посмотри|проверь|запусти|открой|отыщи|какие|есть ли|есть у меня|у меня|есть|список|игру|игры|мои|мою|библиотек[аеуи]|в моей|в библиотеке|в стиме|мне|давай сыграем|по названию)\b"," ",RI),@"\s+"," ").Trim(' ',',','«','»','"');
            if(q is "в" or "из" or "на")q="";
            bool run=Regex.IsMatch(s,@"\b(?:запусти|давай сыграем)\b",RI);
            if(q.Length==0&&run)return null;
            if(preview||guide)return (run?"Запустить из Steam · ":"Библиотека Steam · ")+q;
            var games=await Task.Run(SteamShelf.Games,ct);
            var results=games.Select(g=>(g,score:q==""?0:SteamShelf.Rank(q,g.Title))).Where(p=>p.score<10).OrderBy(p=>p.score).Take(24).ToArray();
            if(q=="")return "Установлено из Steam · "+games.Count+"\n"+string.Join("\n",results.Select(g=>g.g.Title));
            BeforeDesktop();
            if(results.Length>0){
                var best=results.Where(p=>p.score==results[0].score).ToList();
                async Task<string> View(SteamShelf.Game g,CancellationToken t){
                    t.ThrowIfCancellationRequested();
                    if(run)return (await Open(new(g.Title,"steam://rungameid/"+g.Id,"",SourceKind.Steam),false,t)).Item1;
                    using var proc=Process.Start(new ProcessStartInfo("steam://nav/games/details/"+g.Id){UseShellExecute=true});
                    return "Нашёл в установленной библиотеке Steam · "+g.Title;
                }
                if(best.Count==1&&(!run||best[0].score<3))return await View(best[0].g,ct);
                return AskNext("Что выбрать в Steam?\n"+string.Join("\n",results.Select((g,i)=>$"{i+1}. {g.g.Title}")),async(n,c)=>{
                    int i=OptionIndex(n);return i>=0&&i<results.Length?await View(results[i].g,c):"Не определил номер игры.";
                });
            }
            using var open=Process.Start(new ProcessStartInfo("steam://open/games"){UseShellExecute=true});
            await Task.Delay(980,ct);
            var steamWindow=Win.Windows().FirstOrDefault(t=>Regex.IsMatch(t.Exe,@"^(steamwebhelper|steam)$",RI)&&t.Bounds.Width>580&&t.Bounds.Height>300);
            if(steamWindow!=null){
                await Foreground(steamWindow,ct);
                if(await OpenSearch(steamWindow,"Steam",false,ct) is {} search){
                    await SearchText(search,q,ct);return "В установленных не нашёл. Ввёл запрос в библиотеку Steam · "+q;
                }
            }
            return "В открытых локальных библиотеках Steam нет точного совпадения. Открыл библиотеку клиента.";
        }
        var local=Regex.Match(s,@"^(?:найди|поищи|вбей|введи|проверь|покажи|отыщи)\s+(?:в поиске|в поиск|в строке поиска|через поиск|в этом приложении|в этой программе|здесь|тут|на этой странице)\s+(.+)$",RI);
        if(local.Success&&working!=null&&AppOf(working)==""&&!working.Console&&!working.Sensitive){
            if(preview||guide)return "Поиск в текущем приложении · "+local.Groups[1].Value;
            var w=working;await Foreground(w,ct);
            var field=await OpenSearch(w,w.Exe,false,ct);
            if(field==null)return "Не вижу строки поиска в активном приложении.";
            await SearchText(field,local.Groups[1].Value,ct);
            return "Ввёл запрос в поиск · "+w.Exe;
        }
        return null;
    }
}
