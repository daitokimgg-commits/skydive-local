namespace Skydive;
internal sealed partial class Agent
{
    internal sealed record SavedTitle(string Name,bool Anime);
    List<SavedTitle>? saved;
    List<SavedTitle> Saved=>saved??=Paths.Read<SavedTitle[]>("watch-later.json",[]).Where(x=>x!=null&&!string.IsNullOrWhiteSpace(x.Name)&&x.Name.Length<=130).Take(120).ToList();
    bool browsingSaved;
    internal bool SavedFilm(Film f)=>Saved.Any(v=>Cinema.Key(v.Name)==Cinema.Key(f.Name));
    internal bool Bookmark(Film film)
    {
        bool existed=SavedFilm(film);
        var next=Saved.Where(f=>Cinema.Key(f.Name)!=Cinema.Key(film.Name)).ToList();
        if(!existed)next.Insert(0,new(film.Name,film.Anime));
        if(next.Count>120)throw new InvalidOperationException("Сначала освободи место в закладках.");
        Paths.Save("watch-later.json",next);saved=next;ShelfChanged?.Invoke();return !existed;
    }
    string ShowSaved(bool more=false){
        if(Saved.Count==0){ForgetMovies();return "Пока нет фильмов на потом. Нажми закладку в подборке или скажи «отложи фильм Начало».";}
        movieOffset=more&&movieOffset+3<Saved.Count?movieOffset+3:0;
        moviePicks=Saved.Skip(movieOffset).Take(3).Select(f=>Cinema.Known(f.Name)??new Film(f.Name,f.Anime?"Аниме":"Фильм","",f.Anime)).ToArray();
        browsingSaved=true;movieRequest=new("",false);movieUntil=Environment.TickCount64+180000;
        if(!preview&&!guide)BeforeDesktop();
        return recentList="На потом · "+Saved.Count+"\n"+string.Join("\n",moviePicks.Select((m,i)=>(i+1)+". "+m.Name))+"\nМожно выбрать по номеру.";
    }
    string? WatchLater(string line)
    {
        if(Regex.IsMatch(line,@"^(?:(?:открой|покажи|какие|список|мои|что у меня|что я|мне|фильмы|кино|аниме|из фильмов|все|для просмотра) )*(?:отложил(?: на потом)?(?: посмотреть)?|отложенн\w*(?: фильмы| кино| аниме)?|на потом|в закладках кино|посмотреть позже|закладки (?:кино|фильмов))[.?!]*$",RI))return ShowSaved();
        var m=Regex.Match(line,@"^(отложи|сохрани|добавь в закладки|убери из отложенных|убери из закладок)(?: на потом)? (фильм|кино|аниме|мультфильм)?\s*(.+?)(?: на потом| в закладки)?[.!?]*$",RI);
        if(!m.Success)return null;
        string name=m.Groups[3].Value.Trim(' ','«','»','"');
        int n=OptionIndex(name);
        Film? title=WaitingMovie&&n>=0&&n<moviePicks.Length?moviePicks[n]:Cinema.Known(name);
        if(title==null&&(m.Groups[2].Value==""||name.Length>130||PrivateQuery(name)))return null;
        title??=new(name,"","",m.Groups[2].Value=="аниме");
        bool remove=m.Groups[1].Value.StartsWith("убери",StringComparison.OrdinalIgnoreCase);
        if(guide||preview)return (remove?"Убрать":"На потом")+" · "+title.Name;
        if(SavedFilm(title)==remove)Bookmark(title);
        return (remove?"Убрал из закладок":"Сохранил на потом")+" · "+title.Name;
    }
}
