namespace Skydive;

internal static class DockSearch
{
    // One vocabulary for the launcher and the Studio list. Do not silently
    // change the voice command resolver based on an approximate match.
    static readonly Dictionary<string,string> Local=new(){
        ["гугл"]="googlechrome",["хром"]="googlechrome",["гуглхром"]="googlechrome",
        ["файрфокс"]="firefox",["мазила"]="firefox",["мозилла"]="firefox",["эдж"]="microsoftedge",["едж"]="microsoftedge",
        ["опера"]="opera",["браузеряндекс"]="yandex",["яндексмузыка"]="яндексмузыка",
        ["дискорд"]="discord",["дискортик"]="discord",["дис"]="discord",["телеграм"]="telegram",["телега"]="telegram",
        ["роблокс"]="robloxplayer",["робла"]="robloxplayer",["роблоксстудио"]="robloxstudio",["роблакс"]="robloxplayer",
        ["стим"]="steam",["кс"]="counterstrike2",["ксго"]="counterstrike2",["кс2"]="counterstrike2",["контрстрайк"]="counterstrike2",
        ["дота"]="dota2",["эпикгеймс"]="epicgames",["майнкрафт"]="minecraft",["фортнайт"]="fortnite",
        ["чатгпт"]="chatgpt",["чатджипити"]="chatgpt",["джипити"]="chatgpt",["кодекс"]="codex",
        ["капкат"]="capcut",["кэпкат"]="capcut",["капкут"]="capcut",["кепкат"]="capcut",["кэпкэт"]="capcut",
        ["вскод"]="visualstudiocode",["виэскод"]="visualstudiocode",["студиякода"]="visualstudiocode",
        ["ворд"]="word",["эксель"]="excel",["пауэрпоинт"]="powerpoint",["поверпоинт"]="powerpoint",
        ["спотифай"]="spotify",["вотсап"]="whatsapp",["ватсап"]="whatsapp",["зум"]="zoom",["обс"]="obsstudio",
        ["фотошоп"]="photoshop",["премьерпро"]="premierepro",["блендер"]="blender",["фигма"]="figma",
        ["проводник"]="проводник",["файлы"]="проводник",["блокнот"]="блокнот",["калькулятор"]="калькулятор",
        ["диспетчерзадач"]="taskmgr",["настройки"]="параметры",["ножницы"]="snippingtool",["пейнт"]="paint"
    };
    static string Swap(string key)
    {
        const string ru="йцукенгшщзхъфывапролджэячсмитьбю";
        const string en="qwertyuiop[]asdfghjkl;'zxcvbnm,.";
        bool russian=key.Any(c=>c>='а'&&c<='я');
        var from=russian?ru:en;var to=russian?en:ru;
        return Catalog.Key(new string(key.Select(c=>from.IndexOf(c) is int i&&i>=0?to[i]:c).ToArray()));
    }
    internal static string Canon(string k)=>Catalog.Canonical(k) switch{
        "cs2" or "csgo"=>"counterstrike2","winword"=>"word","powerpnt"=>"powerpoint",
        "obs64"=>"obsstudio","epicgameslauncher"=>"epicgames",var other=>other
    };
    internal static string Id(AppEntry item)
    {
        var exe=item.ProcessKey;
        if(item.Launch.StartsWith("https:",StringComparison.OrdinalIgnoreCase))return "web/"+item.Key;
        if(exe is "" or "applicationframehost" or "update" or "cmd" or "powershell" or "rundll32" or "msedgeproxy" or
           "java" or "javaw" or "dotnet" or "python" or "pythonw" or "wscript"||exe=="steam"&&item.Source==SourceKind.Steam)
            return Canon(item.Key);
        if(exe=="explorer"&&Canon(item.Key)!="проводник"&&item.Key!="fileexplorer")return Canon(item.Key);
        return Canon(exe);
    }
    internal static AppEntry[] Find(IEnumerable<AppEntry> source,string text,int limit=int.MaxValue)
    {
        var k=Catalog.Key(text);
        if(k.Length==0)return source.Take(limit).ToArray();
        var forms=new HashSet<string>(StringComparer.Ordinal){k,Canon(k),Catalog.Alias(text),Catalog.Latin(k),Swap(k)};
        if(Local.TryGetValue(k,out var exact))forms.Add(exact);
        if(k.Length>=2)foreach(var pair in Local)if(pair.Key.StartsWith(k,StringComparison.Ordinal))forms.Add(pair.Value);
        forms.Remove("");
        int Rank(AppEntry app){
            if(app.Key==k)return 0;
            if(app.ProcessKey==k)return 1;
            var exe=Canon(app.ProcessKey);var name=Canon(app.Key);
            if(forms.Contains(exe)||forms.Contains(name)||forms.Contains(app.Key))return 2;
            if(app.Key.StartsWith(k,StringComparison.Ordinal))return 3;
            if(app.Key.Contains(k,StringComparison.Ordinal))return 4;
            int rank=100;
            foreach(string form in forms){
                if(form.Length<2)continue;
                if(name.StartsWith(form,StringComparison.Ordinal)||exe.StartsWith(form,StringComparison.Ordinal))return 5;
                if(name.Contains(form,StringComparison.Ordinal)||exe.Contains(form,StringComparison.Ordinal))rank=6;
            }
            return rank;
        }
        return source.Select(a=>(a,score:Rank(a)+(a.CanRun?0:15))).Where(x=>x.score<100)
            .OrderBy(x=>x.score).ThenBy(x=>x.a.Name.Length).Take(limit).Select(x=>x.a).ToArray();
    }
}
