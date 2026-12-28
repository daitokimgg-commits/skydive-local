using Microsoft.Win32;
using System.Windows;
namespace Skydive;

internal static class PlayerClient
{
    internal static bool IsPlayer(string key)=>Regex.IsMatch(key,@"^(?:roblox(?:player(?:beta)?|beta|app|client)?|ро[бп]л[оа](?:к[сз]|х|гс)(?:е|а|у|ом|плеер|плеера)?|роблу|робла|рб|роблоксик)$",Language.I);
    internal static string? ProtocolPath(){
        try{
            using var k=Registry.ClassesRoot.OpenSubKey(@"roblox\shell\open\command");
            string command=k?.GetValue(null) as string??"";
            var m=Regex.Match(command,@"^\s*""?([A-Za-z]:\\[^""]+?\\RobloxPlayer(?:Beta)?\.exe)""?(?=\s|$)",Language.I);
            return m.Success&&File.Exists(m.Groups[1].Value)?m.Groups[1].Value:null;
        }catch{return null;}
    }
    internal static AppEntry? ActivePlayer(){
        string? registered=ProtocolPath();
        foreach(var folder in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonDesktopDirectory,Environment.SpecialFolder.CommonPrograms}){
            string root=Environment.GetFolderPath(folder);if(string.IsNullOrEmpty(root))continue;
            foreach(string path in new[]{"Roblox Player.lnk",@"Roblox\Roblox Player.lnk","Roblox.lnk"}){
                string link=Path.Combine(root,path);
                if(!File.Exists(link))continue;
                string exe=Catalog.LinkFile(link);
                if(!File.Exists(exe)||!Regex.IsMatch(Path.GetFileName(exe),@"^RobloxPlayer(?:Beta)?\.exe$",Language.I))continue;
                if(registered!=null&&!string.Equals(registered,exe,StringComparison.OrdinalIgnoreCase))continue;
                return new("Roblox Player",link,exe,folder is Environment.SpecialFolder.DesktopDirectory or Environment.SpecialFolder.CommonDesktopDirectory?SourceKind.Desktop:SourceKind.Menu,exe);
            }
        }
        return registered==null?null:new("Roblox Player",registered,registered,SourceKind.Registered,registered);
    }
    internal sealed record Place(string Name,string Id,string Author,int Online=0,bool Verified=false);
    internal sealed record Join(string Query,bool SearchOnly=false,bool Assemble=false);
    internal const string R=@"(?:roblox|робл[оа](?:кс|х|гс)|роб локс|роблу|робла|робле|рб)(?:е|а|у|ом|е)?";
    internal static Join? Parse(string raw){
        string s=Language.Strip(raw).Trim(' ',',','.','!','?');
        if(Regex.IsMatch(s,@"^(?:не |напиши|подскажи|передай|расскажи|найди (?:ролик|видео)|сообщи|почему |как |объясни|отправь)|\b(?:студи\w*|studio|3д|модель|картин\w*|нарисуй)\b",Language.I))return null;
        bool search=Regex.IsMatch(s,@"\b(?:найди|поищи|посмотри|покажи)\b",Language.I)&&!Regex.IsMatch(s,@"\b(?:зайди|запусти|открой|загрузи|присоединись)\b",Language.I);
        if(Regex.Match(s,@"(?:^|\s)(?:https://)?(?:www\.)?roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?games/(?:start\?placeId=)?([0-9]{3,18})(?=[/?#&\s]|$)",Language.I) is {Success:true} url)return new(url.Groups[1].Value,search);
        if(Regex.Match(s,@"https?://",Language.I).Success)return null;
        if(!Regex.IsMatch(s,@"\b(?:пл[еэ]йс\w*|"+R+@"|а дес?з?е?рт|a des[e]?rt|а дезерт|брукх[еэ]йвен|блокс фрутс|брукхейвен)\b",Language.I))return null;
        bool assemble=Regex.IsMatch(s,@"(?:постро|соб[еир]|сдела|почин|достро).*(?:машин|тачк|автомоб)",Language.I);
        if(!assemble&&!Regex.IsMatch(s,@"\b(?:открой|открыть|войти|зай(?:ди|ти)|запусти|найди|поищи|покажи|вруби|включи|поигра(?:ть|ем|ю)|загрузи|подключись|присоединись|перейди|заходи|залети|зайдем|го|летим|хочу в|закинь|зайдем|прыгни|играть|вход|пл[еэ]йс)\b",Language.I))return null;
        if(Regex.IsMatch(s,@"(?:открой|запусти|найди) (?:сайт|папку|вкладку|каталог|файл|окно|настройки)|на ютуб|в стим|библиотек|в роблоксе (?:нажми|жми|открой меню|выбери|прожми)|скачай|установи|в браузере|через браузер",Language.I))return null;
        if(assemble&&Regex.IsMatch(s,@"\b(?:a des[e]?rt|а д[еэ]?[сз][еэ]?рт)\b",Language.I))return new("A desrt",false,true);
        if(assemble)return null;
        s=Regex.Replace(s,@"\b(?:(?:в|на|через|из) )?"+R+@"(?: player| плеер)?\b"," ",Language.I);
        s=Regex.Replace(s,@"^(?:(?:\s|,|:|—|-)+|(?:мне|сюда|свой|сам|само|давай|сразу|за меня|пожалуйста|затем|мой|в|во|к|на|для|под названием|с названием|пл[еэ]йс(?:е|а|ом)?|пл[еэ]ис|игру|карту|режим|открой|открыть|войти|зайди|зайти|запусти|найди|поищи|покажи|вруби|включи|поиграть|поиграем|поиграю|загрузи|присоединись|подключись|перейди|летим|заходи|залети|прыгни|закинь|там|тебе|зайдем|го|хочу|играть|айди|номер|id|и|меня|с|по)\b)+","",Language.I);
        s=Regex.Replace(s,@"(?:[, ]+и (?:зайди|открой|играй|запусти|зайди в него|подключись|начни играть|загрузи его)|\s+в)$","",Language.I).Trim(' ','«','»','"','.',',');
        if(s.Length>88||Regex.IsMatch(s,@"\b(?:и нажми|и выбери|и напиши|и сделай|построй|добавь|прими|кнопку|пригласи|в друзья|переписку|чат)\b",Language.I))return null;
        if(s.Length==0)return search?null:new("");
        return new(Name(s),search);
    }
    internal static string Name(string raw)=>Catalog.Key(raw) switch{
        "адесерт" or "адезерт" or "адезрт" or "адесрт" or "эдезерт" or "эдесерт" or "adesert" or "adesrt" or "дезерт" or "десерт" or "adesrtsandbox"=>"A desrt",
        "брукхевен" or "брукхейвен" or "брукхэвен"=>"Brookhaven",
        "блоксфрутс" or "блоксфруитс" or "блоксфрут"=>"Blox Fruits",
        "дорс" or "дурс" or "доорс"=>"DOORS","адоптми" or "адоптме"=>"Adopt Me!",
        "мемсити" or "мепсити"=>"MeepCity","мадермистери2" or "мм2" or "мардермистери"=>"Murder Mystery 2",
        "ривалс" or "райвелс" or "райвалс"=>"Rivals","дресс ту импресс" or "дресстуимпресс"=>"Dress to Impress",
        "блейдбол"=>"Blade Ball","дедрейлс" or "мертвыерельсы"=>"Dead Rails","99ночей" or "99ночейвлесу"=>"99 Nights in the Forest",
        _=>raw
    };
    internal static string Key(string s)=>Catalog.Key(Regex.Replace(s,@"\[[^\]]{0,60}\]|\([^\)]{0,40}\)|[™®]",""));
    internal static async Task<Place[]> Search(string q,CancellationToken ct){
        if(Regex.IsMatch(q,@"^[1-9]\d{2,17}$"))return [new("Плейс "+q,q,"")];
        if(q.Length>88||q.Length<2)return [];
        var list=new List<Place>();
        try{
            string url="https://apis.roblox.com/search-api/omni-search?searchQuery="+Uri.EscapeDataString(q)+"&pageType=all&sessionId="+Guid.NewGuid();
            using var doc=JsonDocument.Parse(await Net.Read(url,ct,3000000));
            foreach(var grp in doc.RootElement.GetProperty("searchResults").EnumerateArray()){
                if(!grp.TryGetProperty("contentGroupType",out var kind)||kind.GetString()!="Game")continue;
                foreach(var obj in grp.GetProperty("contents").EnumerateArray()){
                    string S(string k)=>obj.TryGetProperty(k,out var v)?v.ToString():"";
                    if(obj.TryGetProperty("isSponsored",out var ad)&&ad.ValueKind==JsonValueKind.True)continue;
                    string id=S("rootPlaceId"),name=S("name");
                    if(!Regex.IsMatch(id,@"^[1-9]\d{2,17}$")||name.Length is 0 or >140||list.Any(g=>g.Id==id))continue;
                    list.Add(new(name,id,S("creatorName"),int.TryParse(S("playerCount"),out int n)?n:0,S("creatorHasVerifiedBadge")=="True"));
                    if(list.Count>=65)break;
                }
            }
        }catch(Exception e)when(!ct.IsCancellationRequested){Paths.Log("roblox-search",e);}
        if(q=="A desrt"&&!list.Any(p=>p.Id=="107467295209358"))list.Add(new("A desrt","107467295209358","DarkCodes studio"));
        string wanted=Key(q);
        return list.OrderByDescending(g=>q=="A desrt"&&g.Id=="107467295209358").ThenByDescending(g=>Key(g.Name)==wanted)
            .ThenByDescending(g=>Key(g.Name).StartsWith(wanted)).ThenByDescending(g=>g.Verified).ThenByDescending(g=>g.Online).Take(5).ToArray();
    }
}

internal sealed partial class Agent
{
    PlayerClient.Place[] recentPlaces=[];
    long placesUntil;
    async Task<string?> PlayPlace(string line,CancellationToken ct){
        if(Environment.TickCount64<placesUntil&&recentPlaces.Length>0&&Regex.Match(line,@"^(?:играй|включи|зайди|загрузи|открой|запусти|играть)(?: в| на)? (?:плейс )?(\d|перв\w+|втор\w+|трет\w+|четверт\w+|пят\w+)(?: плейс)?[.!]*$",RI) is {Success:true} opt){
            int n=OptionIndex(opt.Groups[1].Value);
            if(n>=0&&n<recentPlaces.Length)return await JoinPlace(recentPlaces[n],false,ct);
        }
        var job=PlayerClient.Parse(line);if(job==null)return null;
        if(preview||guide)return (job.SearchOnly?"Поиск Roblox · ":job.Assemble?"Собрать машину · ":"Открыть Roblox · ")+job.Query;
        BeforeDesktop();
        if(job.Query==""){
            var entry=await Task.Run(PlayerClient.ActivePlayer,ct)??Apps.Resolve("Roblox Player");
            return (await Open(entry,true,ct)).Item1;
        }
        if(job.Assemble&&working is {} current&&current.Exe.StartsWith("RobloxPlayer",StringComparison.OrdinalIgnoreCase)){
            await Foreground(current,ct);return await Desert(current,ct);
        }
        Progress("Ищу плейс · "+job.Query);
        var found=await PlayerClient.Search(job.Query,ct);
        if(found.Length==0){
            string dest="https://www.roblox.com/discover/?Keyword="+Uri.EscapeDataString(job.Query);
            using var proc=Process.Start(new ProcessStartInfo(dest){UseShellExecute=true});
            return "Плейс однозначно не нашёл. Открыл поиск Roblox.";
        }
        recentPlaces=found;placesUntil=Environment.TickCount64+180000;
        string choices=string.Join("\n",found.Select((t,i)=>$"{i+1}. {t.Name}"+(t.Author.Length>0?" · "+t.Author:"")));
        if(job.SearchOnly)return "Плейсы Roblox\n"+choices;
        var first=found[0];string k=PlayerClient.Key(job.Query);
        bool trusted=job.Query==first.Id||job.Query=="A desrt"&&first.Id=="107467295209358";
        bool exact=PlayerClient.Key(first.Name)==k;
        bool dominant=first.Online>25&&first.Online>found.Skip(1).Where(f=>PlayerClient.Key(f.Name).StartsWith(k)).Select(f=>f.Online).DefaultIfEmpty(0).Max()*5;
        if(!trusted&&!(exact&&found.Count(g=>PlayerClient.Key(g.Name)==k)==1||dominant&&PlayerClient.Key(first.Name).StartsWith(k)))
            return AskNext("Какой плейс открыть?\n"+choices,async(s,c)=>{
                int n=OptionIndex(s);if(n<0)n=Array.FindIndex(found,g=>PlayerClient.Key(g.Name)==PlayerClient.Key(s));
                return n>=0&&n<found.Length?await JoinPlace(found[n],job.Assemble,c):"Не совпало название плейса.";
            });
        return await JoinPlace(first,job.Assemble,ct);
    }
    async Task<string> JoinPlace(PlayerClient.Place place,bool build,CancellationToken ct){
        if(!Regex.IsMatch(place.Id,@"^[1-9]\d{2,17}$"))return "Не смог проверить номер плейса.";
        if(preview||guide)return "Открыть плейс · "+place.Name;
        BeforeDesktop();ct.ThrowIfCancellationRequested();
        var link=PlayerClient.ProtocolPath()==null?"https://www.roblox.com/games/start?placeId=":"roblox://placeId=";
        using var go=Process.Start(new ProcessStartInfo(link+place.Id){UseShellExecute=true});
        Progress("Подключаюсь · "+place.Name);Target? w=null;
        if(!await WaitUntil(()=>(w=Win.Windows().FirstOrDefault(t=>t.Exe.StartsWith("RobloxPlayer",StringComparison.OrdinalIgnoreCase)&&t.Hwnd==Win.GetForegroundWindow()))!=null,ct,11000))
            return "Передал запуск «"+place.Name+"» в Roblox. Окно игры пока не появилось.";
        LastWindow=working=w;
        if(!build)return "Открыл Roblox и передал вход в «"+place.Name+"».";
        await Task.Delay(7500,ct);CheckFront(w!);await Observe(w,ct);return await Desert(w!,ct);
    }
}
