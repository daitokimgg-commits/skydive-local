using Microsoft.Web.WebView2.Wpf;
using System.Windows.Threading;
namespace Skydive;

internal sealed record CinemaMark(Screening Item,string Provider,double Position,double Length)
{
    internal const string FileName="last-film.json";
    internal bool Same(Screening found,string provider,double duration)=>
        Item.Name==found.Name&&Item.Season==found.Season&&Item.Episode==found.Episode&&
        Item.Year==found.Year&&Item.Anime==found.Anime&&Provider==provider&&
        Math.Abs(Length-duration)<3&&Position>=5&&Position<duration-15;
    internal static CinemaMark? Read()=>Paths.Read<CinemaMark?>(FileName,null) is {Item:{Name:{Length:>0 and <165}},Position:>=5,Length:>=300} m?m:null;
}
internal sealed partial class SkyDesk
{
    readonly DispatcherTimer filmClock=new(){Interval=TimeSpan.FromSeconds(9)};
    WebView2? moviePage;
    Screening? movie;
    string service="",mediaLocation="";
    double movieDuration;
    bool sampling;
    internal void EndMovie()
    {
        filmClock.Stop();filmClock.Tick-=RecordPosition;moviePage=null;movie=null;movieDuration=0;
    }
    const string MeasurePlayer="""
    (seek=>{const candidates=[...document.querySelectorAll('video')].filter(e=>e.clientWidth>=250&&e.clientHeight>=120&&e.readyState>=2&&Number.isFinite(e.duration)&&e.duration>=300&&!e.error);
    if(candidates.length!==1)return null;const p=candidates[0];
    if(seek>0){if(!p.seekable.length||p.duration<seek+15)return null;p.currentTime=seek;}
    return [p.currentTime,p.duration];})
    """;
    async Task<double[]?> PlayerProgress(WebView2 page,double position=0)
    {
        if(page!=moviePage||Dead||page.CoreWebView2 is not {} core||core.Source!=mediaLocation)return null;
        var raw=await core.ExecuteScriptAsync(MeasurePlayer+"("+position.ToString(CultureInfo.InvariantCulture)+")").WaitAsync(TimeSpan.FromSeconds(2));
        if(page!=moviePage||Dead||core.Source!=mediaLocation)return null;
        var nums=JsonSerializer.Deserialize<double[]>(raw);
        return nums is [>=0,>=300]?nums:null;
    }
    async void RecordPosition(object? sender,EventArgs args)
    {
        if(sampling||moviePage==null||movie==null)return;
        sampling=true;
        try{
            var page=moviePage;
            if(await PlayerProgress(page) is not {} data||Math.Abs(data[1]-movieDuration)>2){if(moviePage==page)EndMovie();return;}
            if(movie==null||page!=moviePage)return;
            if(data[0]>data[1]-15){
                if(CinemaMark.Read()?.Item.Name==movie.Name)File.Delete(Paths.Data(CinemaMark.FileName));
                return;
            }
            if(data[0]>=5)Paths.Save(CinemaMark.FileName,new CinemaMark(movie with{Continue=false},service,Math.Floor(data[0]),data[1]));
        }catch(Exception e){Paths.Log("bookmark",e);}
        finally{sampling=false;}
    }
    async Task<string> StartMovieMemory(WebView2 page,Screening item,string provider)
    {
        EndMovie();
        const string skip=" · плеер не подтвердил перемотку";
        try{
            if(page.CoreWebView2==null)return "";
            mediaLocation=page.CoreWebView2.Source;moviePage=page;movie=item;service=provider;
            if(await PlayerProgress(page) is not {} observed)return item.Continue?skip:"";
            movieDuration=observed[1];
            filmClock.Tick+=RecordPosition;filmClock.Start();
            if(!item.Continue)return "";
            var m=CinemaMark.Read();
            if(m==null||!m.Same(item,provider,movieDuration)){EndMovie();return skip;}
            var actual=await PlayerProgress(page,m.Position);
            if(actual==null||Math.Abs(actual[0]-m.Position)>3){EndMovie();return skip;}
            return " · с "+TimeSpan.FromSeconds(m.Position).ToString(@"h\:mm\:ss");
        }catch{EndMovie();return item.Continue?skip:"";}
    }
}
