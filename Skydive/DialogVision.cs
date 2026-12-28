using System.Windows;
using System.Windows.Automation;
namespace Skydive;

internal static class DialogVision
{
    internal static Rect Sidebar(Target w,List<Hit> ui,string app)
    {
        var b=w.Bounds;
        var search=ui.Where(h=>h.IsEdit&&h.Area.Width>100&&h.Area.Left<b.Left+b.Width*.42&&h.Spot.Y<b.Top+Math.Min(165,b.Height*.27)
            &&Regex.IsMatch(h.Name+" "+h.Id,"поиск|найти|search|искать|quick.?switch|find or start",Language.I))
            .OrderByDescending(h=>h.Area.Width).FirstOrDefault();
        if(search!=null&&app=="Telegram"){
            double left=Math.Max(b.Left+3,search.Area.Left-12);
            return new(left,search.Area.Bottom+1,Math.Min(search.Area.Right-left+24,b.Right-left),Math.Max(1,b.Bottom-search.Area.Bottom-5));
        }
        var side=ui.Where(h=>h.Type==ControlType.ListItem&&h.Area.Left<b.Left+45&&h.Area.Width<105).Select(h=>h.Area.Right-b.Left).DefaultIfEmpty(app=="Discord"?72:0).Max();
        double width=Math.Min(app=="Discord"?259:345,b.Width*.43);
        return new Rect(b.Left+side,b.Top+68,Math.Max(1,width),Math.Max(1,b.Height-74));
    }
    static string Clean(string name)=>ChatBook.Title(Regex.Replace(name.Trim(' ','·','•','|','✓','✔','…'),@"\s+(?:(?:\d?\d[:.]\d\d)|(?:пн|вт|ср|чт|пт|сб|вс|вчера|вск|сегодня|yesterday))\s*$","",Language.I));
    internal static List<(string name,Point at)> Names(Rect side,string app,IEnumerable<ScreenFeed.Label> labels,bool search=false)
    {
        var list=labels.Where(x=>side.Contains(x.At)&&x.Bounds.Left>=side.Left+21&&x.Bounds.Left<side.Left+Math.Min(side.Width*.69,165)&&x.Bounds.Height>=7)
            .OrderBy(x=>x.At.Y).ThenBy(x=>x.At.X).ToArray();
        List<(string,Point)> rows=[];
        bool dm=app=="Telegram"||search;
        double previous=-1e6;
        foreach(var label in list){
            var n=Clean(label.Text);
            if(Regex.IsMatch(label.Text,@"^(?:личные сообщения|direct messages)$",Language.I)){dm=true;continue;}
            if(search&&Regex.IsMatch(label.Text,@"глобальный поиск|global search|найденные сообщения|search messages|результаты по сообщениям",Language.I))break;
            if(!dm||n.Length<2||n.Length>53||!n.Any(char.IsLetter)||label.At.Y-previous<31)continue;
            double left=label.Bounds.Left-side.Left;
            if(!search&&app=="Telegram"){
                // Only admit the first line of a two-line row. The second line may be private content.
                if(left<40||!list.Any(t=>t.At.Y-label.At.Y is >11 and <32&&Math.Abs(t.Bounds.Left-label.Bounds.Left)<41))continue;
                if(list.Any(t=>label.At.Y-t.At.Y is >12 and <27&&Math.Abs(t.Bounds.Left-label.Bounds.Left)<32))continue;
            }
            if(app=="Discord"&&left<31&&!search)continue;
            if(Regex.IsMatch(n,@"^(?:поиск|добавить|найти|чат с|перейти|результаты|показать|непрочит|пригласить|новое|запустить|закрыть|в сети|новый|messages|find )",Language.I))continue;
            rows.Add((n,label.At));previous=label.At.Y;
        }
        return rows;
    }
    internal static async Task<List<(string name,Point at)>> Scan(ScreenFeed feed,Rect sidebar,string app,CancellationToken ct,bool search=false)
    {
        var labels=await feed.Labels(sidebar,false,true).WaitAsync(TimeSpan.FromSeconds(4),ct);
        return Names(sidebar,app,labels,search);
    }
}

internal sealed partial class Agent
{
    async Task<Hit?> FindResult(Target w,Hit field,string[] variants,string app,CancellationToken ct)
    {
        var b=w.Bounds;
        var area=app=="Discord"?new Rect(Math.Max(b.Left,field.Area.Left-92),field.Area.Bottom,Math.Min(field.Area.Width+184,b.Width),Math.Max(2,Math.Min(520,b.Bottom-field.Area.Bottom))):
            new Rect(Math.Max(b.Left,field.Area.Left-18),field.Area.Bottom,Math.Min(field.Area.Width+50,b.Width),Math.Max(2,b.Bottom-field.Area.Bottom));
        for(int i=0;i<5;i++){
            var ui=await Visible(w,ct,i==0?355:210);
            var results=ui.Where(h=>!h.IsEdit&&!h.Risk&&area.Contains(h.Spot)&&MatchesName(ChatBook.Title(h.Name),variants)).ToList();
            if(results.Count!=0)return Unique(results);
            if(i<1||Eyes==null||i%2==0)continue;
            var labels=await Eyes.Labels(area,false,true,variants.Any(t=>Regex.IsMatch(t,"^[a-zA-Z]"))&&!variants.Any(t=>Regex.IsMatch(t,"[а-яА-Я]"))).WaitAsync(TimeSpan.FromSeconds(3),ct);
            var global=labels.Where(l=>Regex.IsMatch(l.Text,"глобальный поиск|global search|сообщения в чатах|найденные сообщения",RI)).Select(l=>l.At.Y).DefaultIfEmpty(area.Bottom).Min();
            var options=labels.Where(l=>l.At.Y<global&&l.At.Y>area.Top+4&&MatchesName(ChatBook.Title(l.Text),variants)).ToList();
            if(options.Count>1)return null;
            if(options.Count==1)return await Ui(()=>Controls.PointAt(w,options[0].At),ct);
        }
        return null;
    }
    async Task<bool> IsRecipient(Target w,Draft d,CancellationToken ct)
    {
        var names=MessageParser.Variants(d.Person);
        if((await HeaderNames(w,ct)).Any(t=>MatchesName(t,names)))return true;
        if(Eyes==null)return false;
        var ui=await Visible(w,ct);
        var side=DialogVision.Sidebar(w,ui,d.App);
        var b=w.Bounds;double left=Math.Min(side.Right-10,b.Left+b.Width*.5);
        var r=new Rect(left,b.Top+21,Math.Min(490,b.Right-left),Math.Min(75,b.Height*.175));
        var entries=await Eyes.Labels(r,false,true,Regex.IsMatch(d.Person,"^[a-zA-Z]")).WaitAsync(TimeSpan.FromSeconds(3),ct);
        return entries.Any(l=>MatchesName(l.Text,names));
    }
}
