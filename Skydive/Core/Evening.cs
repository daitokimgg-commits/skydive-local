using System.Windows;
using System.Windows.Controls;
using static Skydive.Paint;

namespace Skydive;
internal sealed partial class Agent
{
    internal event Action? ShelfChanged;
    internal SavedTitle[] Titles=>Saved.ToArray();
    internal Film[] Evening(bool anime,string mood)
    {
        string file=anime?"anime-picks.json":"film-picks.json";
        var seen=Paths.Read<string[]>(file,[]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().Take(80).ToList();
        var pool=Cinema.Shelf.Where(f=>f.Anime==anime).DistinctBy(x=>Cinema.Key(x.Name)).ToList();
        int Age(Film f)=>seen.IndexOf(Cinema.Key(f.Name));
        var picks=pool.OrderBy(f=>Age(f) is >=0 and <6)
            .ThenBy(f=>mood.Length>0&&!f.Tags.Contains(mood))
            .ThenBy(SavedFilm)
            .ThenByDescending(f=>Age(f)<0?int.MaxValue:Age(f))
            .ThenBy(_=>Random.Shared.Next()).Take(3).ToArray();
        Paths.Save(file,picks.Select(x=>Cinema.Key(x.Name)).Concat(seen).Distinct().Take(80).ToArray());
        return picks;
    }
    internal bool PrepareTitle(SavedTitle title)
    {
        if(!Saved.Contains(title))return false;
        moviePicks=[new Film(title.Name,"","",title.Anime)];movieRequest=new("",title.Anime);
        browsingSaved=true;movieUntil=Environment.TickCount64+180000;return true;
    }
}
public partial class Studio
{
    bool? animeOnly;
    void BindLibrary()
    {
        EveningFilm.Click+=(_,_)=>Command?.Invoke("Предложи фильм на вечер");
        EveningAnime.Click+=(_,_)=>Command?.Invoke("Предложи аниме на вечер");
        AllFilms.Click+=(_,_)=>{animeOnly=null;RenderLibrary();};
        JustFilms.Click+=(_,_)=>{animeOnly=false;RenderLibrary();};
        JustAnime.Click+=(_,_)=>{animeOnly=true;RenderLibrary();};
        LibraryQuery.TextChanged+=(_,_)=>RenderLibrary();
        agent.ShelfChanged+=()=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(RenderLibrary);};
    }
    internal void RenderLibrary()
    {
        var list=agent.Titles;
        var query=Cinema.Key(LibraryQuery.Text);
        LibraryHint.Visibility=LibraryQuery.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var chosen=list.Where(x=>(animeOnly==null||x.Anime==animeOnly)&&Cinema.Key(x.Name).Contains(query)).ToArray();
        LibraryCount.Text=chosen.Length+" из "+list.Length;
        LibraryRows.Children.Clear();
        AllFilms.Background=Ink(animeOnly==null?"614691C8":"14FFFFFF");
        JustFilms.Background=Ink(animeOnly==false?"614691C8":"14FFFFFF");
        JustAnime.Background=Ink(animeOnly==true?"614691C8":"14FFFFFF");
        LibraryEmpty.Visibility=chosen.Length==0?Visibility.Visible:Visibility.Collapsed;
        LibraryEmpty.Text=list.Length==0?"Скажи «Отложи фильм Начало» или нажми закладку в подборке.":"Ничего не найдено. Измени запрос или фильтр.";
        foreach(var title in chosen)
        {
            var panel=new DockPanel{Margin=new Thickness(0,4,0,4)};
            var remove=new Button{Content="Убрать",FontSize=12,Padding=new Thickness(9,5,9,5),ToolTip="Убрать из сохранённых"};
            DockPanel.SetDock(remove,Dock.Right);
            remove.Click+=(_,_)=>{
                try{var film=new Film(title.Name,"","",title.Anime);if(agent.SavedFilm(film))agent.Bookmark(film);RenderLibrary();}
                catch{Foot.Text="Не удалось обновить сохранённое.";}
            };
            var play=new Button{Content="Смотреть",FontSize=12,Padding=new Thickness(9,5,9,5),Margin=new Thickness(4,0,4,0)};
            DockPanel.SetDock(play,Dock.Right);
            play.Click+=(_,_)=>{if(!IsBusy&&agent.PrepareTitle(title))Command?.Invoke("включи первый");};
            var block=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            block.Children.Add(new TextBlock{Text=title.Name,ToolTip=title.Name,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold});
            block.Children.Add(new TextBlock{Text=title.Anime?"Аниме":"Фильм",FontSize=12,Foreground=Ink("A1E6FF")});
            var icon=new Border{Width=32,Height=35,Margin=new Thickness(0,0,9,0),CornerRadius=new CornerRadius(10),Background=Ink(title.Anime?"4F9767EB":"483085BB"),
                Child=new TextBlock{FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),Text=title.Anime?"\uE735":"\uE8B2",Foreground=Ink(title.Anime?"DBBDFF":"A1E6FF"),FontSize=16,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
            DockPanel.SetDock(icon,Dock.Left);panel.Children.Add(icon);
            panel.Children.Add(remove);panel.Children.Add(play);panel.Children.Add(block);
            LibraryRows.Children.Add(panel);
        }
    }
}
