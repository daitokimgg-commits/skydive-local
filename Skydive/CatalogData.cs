namespace Skydive;

internal sealed record TitleCard(string Name,int Year,string Url,bool Anime,bool Series,string[] Aliases);
internal sealed record CatalogData(Dictionary<string,Dictionary<string,int>> Weights,TitleCard[] Cards)
{
    internal static readonly Lazy<CatalogData> Current=new(()=>{
        using var stream=typeof(CatalogData).Assembly.GetManifestResourceStream("Skydive.CatalogData.json")!;
        return JsonSerializer.Deserialize<CatalogData>(stream)!;
    });
    internal static string Category(string text)
    {
        var words=Regex.Matches(text.ToLowerInvariant().Replace('ё','е'),@"[a-zа-я0-9]+").Select(x=>x.Value).ToArray();
        var features=words.Where(x=>x.Length>2).Distinct().Concat(words.Take(4).Distinct().Where(x=>x.Length>4).Select(x=>"^"+x[..5])).ToArray();
        var scores=Current.Value.Weights.Select(x=>(x.Key,Score:features.Sum(w=>x.Value.GetValueOrDefault(w)))).OrderByDescending(x=>x.Score).ToArray();
        return scores[0].Score>=65&&scores[0].Score-scores[1].Score>=60?scores[0].Key:"";
    }
    internal static TitleCard[] Titles(string text)
    {
        string key=Cinema.Key(text);
        return Current.Value.Cards.Where(x=>x.Aliases.Any(a=>Cinema.Key(a)==key)).ToArray();
    }
    internal static string[] Names(string text)=>Titles(text).SelectMany(x=>x.Aliases).Append(text).Distinct().ToArray();
}

internal sealed partial class Agent
{
    internal static string ProductText(string s)
    {
        string v=s.ToLowerInvariant().Replace('ё','е');
        foreach(var (alias,word) in new (string,string)[]{
            ("айфон","iphone"),("самсунг","samsung"),("айпад","ipad"),("редми","redmi"),
            ("сяоми","xiaomi"),("ксиаоми","xiaomi"),("галакси","galaxy"),("логитек","logitech"),
            ("логитеч","logitech"),("эппл","apple"),("эйрподс","airpods"),("редрагон","redragon"),
            ("беспроводн","wireless"),("блютуз","bluetooth"),("вай фай","wifi"),("тайп си","typec"),
            ("гб","gb"),("тб","tb"),("гц","hz")})v=v.Replace(alias,word);
        v=Regex.Replace(v,@"\b(про|макс|ультра|плюс|мини|лайт)\b",m=>m.Value switch{
            "про"=>"pro","макс"=>"max","ультра"=>"ultra","плюс"=>"plus","мини"=>"mini",_=>"lite"});
        v=Regex.Replace(v,@"\bwireless[а-я]*","wireless");
        v=Regex.Replace(v,@"\b(?:мыш[ьиаую]|мышк[аиуеой]+)\b","мышь");
        v=Regex.Replace(v,@"\b([agmsrx]|rtx|gtx|rx|gt|mx|buds)[ -]+(?=\d)","$1");
        v=Regex.Replace(v,@"(?<=\d)\s+(?=gb|tb|hz|mah)","");
        return v;
    }
    internal static bool WrongVariant(string request,string title)
    {
        string q=ProductText(request),p=ProductText(title);
        if(Regex.IsMatch(q,@"\bwireless\b")&&Regex.IsMatch(p,@"\bпроводн\w*")&&!Regex.IsMatch(p,@"wireless|bluetooth|2[.,]4\s*g"))return true;
        if(Regex.IsMatch(q,@"\bпроводн\w*")&&Regex.IsMatch(p,@"\bwireless\b")&&!Regex.IsMatch(p,@"\bпроводн\w*"))return true;
        if(Regex.IsMatch(q,@"\bнов(?:ый|ую|ые|ое)\b")&&Regex.IsMatch(p,@"\b(?:б/у|уценк\w*|восстановлен\w*)\b"))return true;
        // Exact token boundaries distinguish G102, G1020, G103, and 128 GB vs. 128 Hz.
        foreach(Match token in Regex.Matches(q,@"\b(?:[a-z]{1,9}\d+[a-z0-9]*|\d+(?:gb|tb|hz|mah)|\d{2,})\b")){
            string k=token.Value;
            if(!Regex.IsMatch(p,@"(?<![a-zа-я0-9])"+Regex.Escape(k)+(char.IsDigit(k[0])&&char.IsDigit(k[^1])?@"(?!\d)":@"(?![a-zа-я0-9])")))return true;
        }
        foreach(string variant in new[]{"pro","max","ultra","lite","mini","plus"})
            if(Regex.IsMatch(q,@"\b"+variant+@"\b")&&!Regex.IsMatch(p,@"\b"+variant+@"\b"))return true;
        if(Regex.IsMatch(q,@"\b(?:iphone|galaxy|samsung|redmi|xiaomi|buds\d*)\b.*\d|\bbuds\d+"))
            foreach(string extra in new[]{"pro","max","ultra","lite","mini","plus"})
                if(Regex.IsMatch(p,@"\b"+extra+@"\b")&&!Regex.IsMatch(q,@"\b"+extra+@"\b"))return true;
        return false;
    }
}
