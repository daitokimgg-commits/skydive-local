using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace Skydive;

internal enum SourceKind { Windows, Menu, Desktop, Registered, Portable, Running, Steam, Epic, Installed, Builtin }
internal sealed record AppEntry(string Name,string Launch,string Exe,SourceKind Source,string Icon="")
{
    public string Key { get; }=Catalog.Key(Name);
    public string ProcessKey { get; }=Catalog.Key(Path.GetFileNameWithoutExtension(Exe));
    public bool CanRun => Source!=SourceKind.Installed;
    public string Detail=>Source switch
    {
        SourceKind.Menu=>"Пуск",SourceKind.Desktop=>"Рабочий стол", SourceKind.Steam=>"Steam", SourceKind.Epic=>"Epic Games",
        SourceKind.Running=>"Открыто",SourceKind.Installed=>"В списке установленных",SourceKind.Portable=>"Локальная программа",
        SourceKind.Registered=>"Приложение Windows",_=>"Windows"
    };
    public bool NeedsCheck=>Regex.IsMatch(Name+" "+Exe,@"(?:unins|install|удален|установщик|update|обновлен|reset|сброс|shutdown|перезагр|питани|regedit|powershell|terminal|терминал|cmd\.exe|командная строка|редактор реестра|управление компьютером|\.bat|\.cmd)",RegexOptions.IgnoreCase);
}

internal sealed class Catalog
{
    internal static string Key(string value)=>Regex.Replace(value.ToLowerInvariant().Replace('ё','е'),@"[^a-zа-я0-9+]","");
    internal static string Words(string value)=>Regex.Replace(value.ToLowerInvariant().Replace('ё','е'),@"[^\p{L}\d+#]+"," ").Trim();

    static readonly Dictionary<string,string> Aliases=new(StringComparer.Ordinal)
    {
        ["калькулятор"]="калькулятор",["калькуляторе"]="калькулятор",["калькулятора"]="калькулятор",["calculator"]="калькулятор",["calc"]="калькулятор",
        ["блокноте"]="блокнот",["блокнот"]="блокнот",["notepad"]="блокнот",["ноутпад"]="блокнот",
        ["пейнт"]="paint",["паинт"]="paint",["пэйнт"]="paint",["пэинт"]="paint",["пейнте"]="paint",["майкрософтпейнт"]="paint",["mspaint"]="paint",
        ["проводник"]="проводник",["explorer"]="проводник",["проводнике"]="проводник",["мойкомпьютер"]="проводник",
        ["телега"]="telegram",["телегу"]="telegram",["телеграмм"]="telegram",["телеграм"]="telegram",["телеграме"]="telegram",["телеграмдесктоп"]="telegram",
        ["дискорд"]="discord",["дискорде"]="discord",["дискорта"]="discord",["стим"]="steam",["стиме"]="steam",["стимклиент"]="steam",
        ["яндексбраузер"]="yandex",["яндекс"]="yandex",["яндексмузыку"]="яндексмузыка",
        ["эдж"]="microsoftedge",["едж"]="microsoftedge",["edge"]="microsoftedge",["майкрософтэдж"]="microsoftedge",
        ["гуглхром"]="googlechrome",["хром"]="googlechrome",["хроме"]="googlechrome",["chrome"]="googlechrome",["фаерфокс"]="firefox",
        ["роблоксстудио"]="robloxstudio",["роблоксстудию"]="robloxstudio",["роблоксстудия"]="robloxstudio",["роблокстудио"]="robloxstudio",["роблокс"]="robloxplayer",
        ["блендер"]="blender",["блендэр"]="blender",["блендере"]="blender",["годот"]="godot",["годо"]="godot",["гадот"]="godot",
        ["кодекс"]="codex",["кодексагент"]="codex",["виэскод"]="visualstudiocode",["вскод"]="visualstudiocode",["vscode"]="visualstudiocode",
        ["визуалстудиокод"]="visualstudiocode",["обс"]="obsstudio",["обсстудио"]="obsstudio",["обээс"]="obsstudio",
        ["ворд"]="word",["эксель"]="excel",["фотошоп"]="photoshop",["спотифай"]="spotify",["ватсап"]="whatsapp",["зуум"]="zoom",
        ["снайпингтул"]="ножницы",["параметрывиндовс"]="параметры",["настройкивиндовс"]="параметры",["настройкиwindows"]="параметры",
        ["настройки"]="параметры",["параметрыwindows"]="параметры",["диспетчерзадач"]="диспетчерзадач",["ютишку"]="youtube",["ютаб"]="youtube",["ютуб"]="youtube",
        ["браузер"]="браузер",["браузере"]="браузер",["интернет"]="браузер",["оллама"]="ollama",["чатджипити"]="chatgpt",["чатгпт"]="chatgpt"
    };
    internal static string Alias(string name)
    {
        string k=Key(Language.BaseName(name));
        if(Regex.IsMatch(k,@"^(?:майкрософт|microsoft)?(?:ворд[аеу]?|винворд|word|winword)$"))return "word";
        if(Regex.IsMatch(k,@"^(?:майкрософт|microsoft)?(?:[иеэ]кс[еэ]л[ьяеу]?|excel)$"))return "excel";
        if(Regex.IsMatch(k,@"^(?:майкрософт|microsoft)?(?:п[ао](?:уэ|ве|уе|вэ)?рпо[ий]нт[ае]?|powerpnt|powerpoint|паверпоинт)$"))return "powerpoint";
        if(PlayerClient.IsPlayer(k))return "robloxplayer";
        if(Regex.IsMatch(k,@"^(?:кс|ксго|ксдва|кс2|каэс|каэсдва|каэс2|ксочку|ксочку2|ксгоу|ксго2|контрстрайк(?:два|2)?|контру|контерстрайк2|сисиго|cs2|csgo|counterstrike2)$"))return "counterstrike2";
        if(Regex.IsMatch(k,@"^(?:кода|коду|кодо|koda|кодо)(?:д[еэ]с?к?с?т[оа]п[ае]?|desktop)$"))return "kodadesktop";
        if(Regex.IsMatch(k,@"^а[сз]{1,2}[ао]с[ие]н[ао]?с?кр[ие][дт](?:а|у|одисс?е[яйю])?$"))return "assassinscreedodyssey";
        if(Regex.IsMatch(k,@"^(?:тележк[ауе]|телег[ауе]|тэгэ|тгшк[ауе]|теграм|тэлеграмм?)(?:д[еэ]сктоп)?$"))return "telegram";
        if(Regex.IsMatch(k,@"^(?:д[ие]скор[тд][ауе]?|д[ие]эс|дэ[сз]|дис|дискач[ауе]?|дискорт)$"))return "discord";
        if(Regex.IsMatch(k,@"^(?:д[оа]тт?[ие]ф[ао][ий][ауе]?|дотикфай|dotify)$"))return "dotify";
        if(Language.MoreNames.TryGetValue(k,out var exact))return exact;
        return Aliases.TryGetValue(k,out string? alias)?alias:k;
    }
    internal static string Latin(string s)
    {
        const string ru="абвгдежзийклмнопрстуфхцчшщъыьэюя";
        string[] en=["a","b","v","g","d","e","zh","z","i","i","k","l","m","n","o","p","r","s","t","u","f","h","ts","ch","sh","sh","","i","","e","yu","ya"];
        var b=new StringBuilder();
        foreach(var c in s){int i=ru.IndexOf(c);b.Append(i<0?c.ToString():en[i]);}
        return b.ToString();
    }
    internal static string Canonical(string k)=>k switch
    {
        "calculatorapp" or "calc" or "calculator"=>"калькулятор", "notepad"=>"блокнот","mspaint"=>"paint",
        "olk" or "outlooknew"=>"outlook","telegramdesktop"=>"telegram","explorer"=>"проводник","msedge"=>"microsoftedge","chrome"=>"googlechrome","code"=>"visualstudiocode",
        "systemsettings"=>"параметры","robloxstudiobeta"=>"robloxstudio","robloxplayerbeta"=>"robloxplayer",_=>k
    };
    private volatile AppEntry[] entries=[];
    internal AppEntry[] Entries=>entries;
    internal void Refresh()
    {
        var list=new Dictionary<string,AppEntry>();
        void Add(string name,string launch,string exe,SourceKind kind,string icon="")
        {
            name=Regex.Replace(name.Trim(),@"\s+"," ");
            if(name.Length is 0 or >130 || name.StartsWith("@") || name.StartsWith("{") ||
                Regex.IsMatch(name,@"(?i)^(skydive|unins|удалить |деинсталлятор|readme|license agreement|справка$|website$)"))return;
            var a=new AppEntry(name,launch,exe,kind,icon);
            if(a.Key.Length==0)return;
            if(!list.TryGetValue(a.Key,out var old) || !old.CanRun || kind==SourceKind.Steam&&old.Source==SourceKind.Windows)list[a.Key]=a;
        }
        var epic=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),@"Epic\EpicGamesLauncher\Data\Manifests");
        if(Directory.Exists(epic))foreach(var manifest in Directory.EnumerateFiles(epic,"*.item"))
        {
            try
            {
                using var doc=JsonDocument.Parse(File.ReadAllText(manifest));
                var game=doc.RootElement;
                string Get(string name)=>game.TryGetProperty(name,out var token)&&token.ValueKind==JsonValueKind.String?token.GetString()??"":"";
                string id=Get("AppName"),ns=Get("CatalogNamespace"),catalog=Get("CatalogItemId");
                if(game.TryGetProperty("bIsIncompleteInstall",out var incomplete)&&incomplete.ValueKind==JsonValueKind.True)continue;
                if(new[]{ns,catalog,id}.Any(q=>!Regex.IsMatch(q,@"^[A-Za-z0-9._-]{1,140}$")))continue;
                string exe=Path.Combine(Get("InstallLocation"),Get("LaunchExecutable").Replace('/','\\'));
                if(!File.Exists(exe)||!Path.IsPathFullyQualified(exe))continue;
                Add(Get("DisplayName"),"com.epicgames.launcher://apps/"+Uri.EscapeDataString(ns+":"+catalog+":"+id)+"?action=launch&silent=true",exe,SourceKind.Epic,exe);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
        }
        var sys=Environment.SystemDirectory;
        string Ex(string exe)=>Path.Combine(sys,exe+".exe");
        Add("Калькулятор",Ex("calc"),"CalculatorApp.exe",SourceKind.Builtin,Ex("calc"));
        Add("Блокнот",Ex("notepad"),"notepad.exe",SourceKind.Builtin,Ex("notepad"));
        Add("Paint",@"shell:AppsFolder\Microsoft.Paint_8wekyb3d8bbwe!App","mspaint.exe",SourceKind.Builtin,Ex("mspaint"));
        Add("Проводник",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"explorer.exe",SourceKind.Builtin);
        Add("Параметры","ms-settings:","SystemSettings.exe",SourceKind.Builtin);
        Add("Диспетчер задач",Ex("taskmgr"),"Taskmgr.exe",SourceKind.Builtin);
        Add("Браузер","https://www.google.com","",SourceKind.Builtin);
        Add("Google","https://www.google.com/","",SourceKind.Builtin);
        Add("Gmail","https://mail.google.com/","",SourceKind.Builtin);
        Add("Яндекс","https://ya.ru/","",SourceKind.Builtin);
        Add("YouTube","https://www.youtube.com/","",SourceKind.Builtin);
        void Safely(Action act)
        {
            try{act();}catch(Exception e){Paths.Log("catalog",e);}
        }
        void Files(string path,bool deep,SourceKind source)
        {
            if(!Directory.Exists(path))return;
            var opt=new EnumerationOptions { RecurseSubdirectories=deep,MaxRecursionDepth=5,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden };
            foreach(string shortcut in Directory.EnumerateFiles(path,"*.lnk",opt))
            {
                string name=Path.GetFileNameWithoutExtension(shortcut);
                if(name.Contains("Skydive",StringComparison.OrdinalIgnoreCase))continue;
                string file=LinkFile(shortcut);
                if(!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(file) || !File.Exists(file) || file.StartsWith(@"\\") ||
                    Regex.IsMatch(Path.GetFileName(file),@"(?i)^(?:unins|msiexec|rundll32|wscript|cscript|mshta)"))continue;
                Add(name,shortcut,file,source,shortcut);
            }
        }
        foreach(var (folder,deep) in new[]{(Environment.SpecialFolder.DesktopDirectory,false),(Environment.SpecialFolder.CommonDesktopDirectory,false),(Environment.SpecialFolder.Programs,true),(Environment.SpecialFolder.CommonPrograms,true)})
            Safely(()=>Files(Environment.GetFolderPath(folder),deep,deep?SourceKind.Menu:SourceKind.Desktop));
        Safely(()=>
        {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            dynamic apps=shell.NameSpace("shell:AppsFolder");
            foreach(dynamic item in apps.Items())
            {
                try
                {
                    string name=item.Name??"", path=item.Path??"", target=item.ExtendedProperty("System.Link.TargetParsingPath") as string??"";
                    if(string.IsNullOrEmpty(path) || path.Contains('"') || path.StartsWith(@"\\") || path.StartsWith("http"))continue;
                    string launch=Path.IsPathFullyQualified(path) && File.Exists(path) && path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ? path : @"shell:AppsFolder\"+path;
                    if(path.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase) && path.EndsWith("!App"))Add("Codex",launch,"Codex.exe",SourceKind.Windows);
                    Add(name,launch,target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?target:"",SourceKind.Windows,target);
                }
                catch{ }
                finally{ Marshal.FinalReleaseComObject(item); }
            }
            Marshal.FinalReleaseComObject(apps); Marshal.FinalReleaseComObject(shell);
        });
        foreach(var hive in new[]{ Registry.CurrentUser,Registry.LocalMachine })
        foreach(var sub in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\"})
        {
            Safely(()=>
            {
                using var apps=hive.OpenSubKey(sub+"App Paths");
                if(apps==null)return;
                foreach(var k in apps.GetSubKeyNames())
                {
                    using var data=apps.OpenSubKey(k);
                    var path=(data?.GetValue(null) as string)?.Trim('"');
                    if(path==null||path.StartsWith(@"\\")||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))continue;
                    if(list.Values.Any(a=>a.Exe.Equals(path,StringComparison.OrdinalIgnoreCase)))continue;
                    Add(Path.GetFileNameWithoutExtension(k),path,path,SourceKind.Registered,path);
                }
            });
            Safely(()=>
            {
                using var installed=hive.OpenSubKey(sub+"Uninstall");
                if(installed==null)return;
                foreach(var k in installed.GetSubKeyNames())
                {
                    using var data=installed.OpenSubKey(k);
                    if(data?.GetValue("DisplayName") is not string name || data.GetValue("SystemComponent") is 1)continue;
                    string file=(data.GetValue("DisplayIcon") as string ??"").Split(',')[0].Trim('"',' ');
                    if(Regex.Match(k,@"^Steam App (\d+)$") is { Success:true } game)
                        Add(name,"steam://rungameid/"+game.Groups[1].Value,"",SourceKind.Steam,file);
                    if(file.Length>0 && !file.StartsWith(@"\\") && file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) &&
                        !Regex.IsMatch(file,@"(?i)\\(?:unins|update|setup|install|msiexec)") && File.Exists(file))
                        Add(name,file,file,SourceKind.Registered,file);
                    else Add(name,"","",SourceKind.Installed);
                }
            });
        }
        // Portable apps have no Windows registration. Only inspect application folders and executable names.
        foreach(var path in new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WinGet","Packages"),@"C:\Tools",@"C:\Games",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Apps")})
        Safely(()=>
        {
            if(!Directory.Exists(path))return;
            var opt=new EnumerationOptions{ RecurseSubdirectories=true, MaxRecursionDepth=2, IgnoreInaccessible=true,
                AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden };
            foreach(string exe in Directory.EnumerateFiles(path,"*.exe",opt).Take(1000))
            {
                var name=Path.GetFileNameWithoutExtension(exe);
                if(Regex.IsMatch(name,@"(?i)(?:helper|crash|update|installer|unins|_console|setup|^python|redist|handler|squirrel|skydive|reporter|^vc_)"))continue;
                if(name.StartsWith("Godot_v",StringComparison.OrdinalIgnoreCase))name="Godot";
                if(list.Values.Any(x=>x.Exe.Equals(exe,StringComparison.OrdinalIgnoreCase)))continue;
                Add(name,exe,exe,SourceKind.Portable,exe);
            }
        });
        foreach(var w in Win.Windows())
        {
            if(list.Values.Any(a=>Matches(a,w)))continue;
            Add(w.Exe,"",w.Exe+".exe",SourceKind.Running);
        }
        if(PlayerClient.ActivePlayer() is {} reliable){
            foreach(var key in list.Keys.Where(PlayerClient.IsPlayer).ToArray())list.Remove(key);
            list["robloxplayer"]=reliable;
        }
        entries=list.Values.OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static string LinkFile(string lnk)
    {
        // WScript.Shell can replace Unicode characters with question marks
        // on PCs whose system code page differs from the shortcut path.
        object? shell=null;
        try{
            shell=Agent.NewShellLink();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Load(lnk,0);
            var path=new StringBuilder(2048);
            ((Agent.ILink)shell).GetPath(path,path.Capacity,0,0);
            return path.ToString();
        }catch{return "";}
        finally{if(shell!=null)Marshal.FinalReleaseComObject(shell);}
    }

    internal static bool Matches(AppEntry app,Target w)
    {
        string exe=Canonical(Key(w.Exe)),name=Canonical(app.Key);
        if(exe==name || (exe==Canonical(app.ProcessKey) && exe is not ("update" or "applicationframehost" or "python" or "pythonw")))return true;
        if(name=="fortnite"&&exe.StartsWith("fortniteclient"))return true;
        if(name is "google" or "gmail" or "яндекс" or "youtube")return false;
        if(name=="браузер")return exe is "microsoftedge" or "googlechrome" or "firefox" or "browser" or "brave" or "opera";
        if(name=="godot" && exe.StartsWith("godot"))return true;
        return name.Length>=3 && (w.Exe.Equals("ApplicationFrameHost",StringComparison.OrdinalIgnoreCase) ||
               app.Exe.Length==0 || app.ProcessKey is "update" or "blenderlauncher") && Key(w.Title).EndsWith(name,StringComparison.Ordinal);
    }

    internal List<AppEntry> Search(string query,int limit=100)
    {
        if(string.IsNullOrWhiteSpace(query))return entries.Take(limit).ToList();
        query=Language.BaseName(query);
        string k=Key(query),a=Alias(query),latin=Latin(k);
        if(k.Length==0)return [];
        int Score(AppEntry x)
        {
            int r=x.Key==k?0:x.Key==a?1:x.Key==latin?2:x.ProcessKey==a?3:x.Key.StartsWith(a)?4:x.Key.StartsWith(latin)?5:x.Key.Contains(a)?6:x.Key.Contains(latin)?7:100;
            return r+(x.CanRun?0:15);
        }
        return entries.Select(x=>(x,s:Score(x))).Where(x=>x.s<100).OrderBy(x=>x.s).ThenBy(x=>x.x.Name.Length).Take(limit).Select(x=>x.x).ToList();
    }

    internal Dictionary<string,string> Learned=new();
    internal AppEntry Resolve(string name)
    {
        if(Learned.TryGetValue(Key(name),out var saved)){
            var known=entries.FirstOrDefault(x=>x.Name==saved&&x.CanRun&&!x.NeedsCheck);
            return known??throw new InvalidOperationException("Сохранённое приложение больше не найдено. Обнови список программ.");
        }
        name=Language.BaseName(name);
        string canon=Alias(name);
        string prog=canon switch{"word"=>"winword","powerpoint"=>"powerpnt","excel"=>"excel",_=>""};
        if(prog!=""&&entries.FirstOrDefault(e=>e.CanRun&&!e.NeedsCheck&&(e.ProcessKey==prog||e.Key==prog||e.Key==canon||e.Key=="microsoft"+canon)) is {} office)return office;
        if(canon=="yandex" && (Key(name) is "яндекс" or "яндекса"))canon="яндекс";
        var exact=entries.FirstOrDefault(e=>e.Key==canon && e.CanRun);
        if(exact!=null)return exact;
        var possible=Search(name,6);
        if(possible.Count==0 && canon.Length>=4)
        {
            var alt=Closest(name);
            if(alt.Length==1 && !alt[0].NeedsCheck)return alt[0];
            if(alt.Length>0)throw new InvalidOperationException("Уточни, пожалуйста: "+string.Join(", ",alt.Select(e=>e.Name))+"?");
        }
        if(possible.Count==0)throw new InvalidOperationException($"Не нашёл «{name}». Открой раздел «Программы» и обнови список.");
        var first=possible[0];
        var k=Alias(name);
        if(first.Key==Key(name)||first.Key==k||first.Key==Latin(k)||first.ProcessKey==k)return first;
        if(k.Length>=3 && first.Key.StartsWith(k) && (first.Key[k.Length..] is "studio" or "engine" or "desktop" || Regex.IsMatch(first.Key[k.Length..],@"^[0-9]+$")))return first;
        throw new InvalidOperationException("Уточни название. Нашёл "+string.Join(", ",possible.Take(4).Select(x=>x.Name))+".");
    }
    internal AppEntry[] Closest(string input)
    {
        string k=Key(Language.BaseName(input));
        if(k.Length<4||k.Length>75)return [];
        var foreign=Latin(k);
        int limit=k.Length<8?1:k.Length<=13?2:3;
        var matches=new Dictionary<string,int>();
        void Offer(string key,int score)
        {
            if(score>limit)return;
            if(!matches.TryGetValue(key,out var old)||old>score)matches[key]=score;
        }
        foreach(var pair in Aliases.Concat(Language.MoreNames))
            Offer(pair.Value,Language.Distance(k,pair.Key,limit));
        foreach(var e in entries)
        {
            if(!e.CanRun||e.NeedsCheck)continue;
            var target=Regex.Replace(e.Key,@"(?:win64|x64|x86|\d{1,4})+$","");
            Offer(e.Key,Math.Min(Language.Distance(k,target,limit),Language.Distance(foreign,target,limit)));
        }
        var found=entries.Where(a=>a.CanRun&&matches.ContainsKey(a.Key)).OrderBy(a=>matches[a.Key]).Take(4).ToArray();
        return found.Where(a=>matches[a.Key]==matches[found[0].Key]).ToArray();
    }
    internal static async Task<Target?> Start(AppEntry a, CancellationToken token,bool needWindow,Action? commit=null,Target? expected=null)
    {
        token.ThrowIfCancellationRequested();
        if(PlayerClient.IsPlayer(a.Key))a=PlayerClient.ActivePlayer()??a;
        var before=Win.Windows();
        var current=before.FirstOrDefault(w=>Matches(a,w));
        if(commit!=null&&(current!=expected||before.Count(w=>Matches(a,w))>1))throw new InvalidOperationException("Список окон изменился.");
        if(current!=null && a.Key!="youtube"){token.ThrowIfCancellationRequested();commit?.Invoke();Win.Activate(current);return current;}
        if(!a.CanRun||a.Launch.Length==0)throw new InvalidOperationException($"У «{a.Name}» нет найденной точки запуска.");
        var start=a.Launch.StartsWith(@"shell:AppsFolder\",StringComparison.OrdinalIgnoreCase)?
            new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false,ArgumentList={a.Launch}}:
            new ProcessStartInfo(a.Launch){UseShellExecute=true};
        token.ThrowIfCancellationRequested();commit?.Invoke();
        using var p=Process.Start(start);
        bool web=a.Launch.StartsWith("https://",StringComparison.OrdinalIgnoreCase);
        long until=Environment.TickCount64+(needWindow?8500:1750);
        while(Environment.TickCount64<until)
        {
            await Task.Delay(85,token);
            var windows=Win.Windows();
            var target=windows.FirstOrDefault(w=>Matches(a,w) || p!=null && p.Id==w.Pid && w.Exe!="explorer" ||
                web && w.Hwnd==Win.GetForegroundWindow() && Browser(w));
            if(target!=null)return target;
        }
        return null;
    }
    internal static bool Browser(Target window)=>window.Exe.ToLowerInvariant() is "msedge" or "chrome" or "firefox" or "brave" or "browser" or "opera" or "vivaldi" or "arc";
    internal static BitmapSource? IconOf(AppEntry a)
    {
        try
        {
            string file=a.Icon.Length>0?a.Icon:a.Launch;
            if(file.StartsWith(@"\\") || !File.Exists(file))return null;
            using var icon=System.Drawing.Icon.ExtractAssociatedIcon(file);
            if(icon==null)return null;
            var bmp=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,System.Windows.Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(32,32));
            bmp.Freeze();return bmp;
        }
        catch{return null;}
    }
}
