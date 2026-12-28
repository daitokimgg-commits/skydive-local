namespace Skydive;

internal static class ProjectReference
{
    internal static Match Open(string command)=>Regex.Match(command,@"^(?:открой|продолжи) (?:мой )?проект(?: (.{1,128}))?$",Language.I);
    static string Key(string value)=>value.Trim().ToLowerInvariant().Replace('ё','е');
    internal static bool Same(string left,string right)=>Key(left)==Key(right);
    static int Index(string value)
    {
        var key=Key(value);
        if(key.StartsWith("номер "))key=key[6..];
        return key switch{
            "1" or "один"=>0,"2" or "два"=>1,"3" or "три"=>2,
            "4" or "четыре"=>3,"5" or "пять"=>4,"6" or "шесть"=>5,_=>-1
        };
    }
    internal static int Resolve(ProjectLibrary.Bookmark[] items,string query)
    {
        int found=Index(query);
        if(found>=0)return found;
        for(int i=0;i<items.Length;i++)
        {
            if(!Same(items[i].Name,query))continue;
            if(found>=0)return -2;
            found=i;
        }
        return found;
    }
    internal static bool Permitted(string command,string folder)
    {
        var match=Open(command);
        string name=match.Groups[1].Value;
        return match.Success&&Path.IsPathFullyQualified(folder)&&
            (name.Length==0||Index(name)>=0||Same(name,Path.GetFileName(folder)));
    }
}
