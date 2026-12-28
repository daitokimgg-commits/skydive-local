using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Skydive.Paint;
namespace Skydive;

internal sealed partial class Agent
{
    internal sealed record BoardLink(string Label,string Link,string Hint,int Rank=0,string Key="");
    internal sealed record Collection(string Query,string Detail,DateTime When,BoardLink[] Links);
    internal List<Collection> Collections=new();
    internal void SaveResearch(string query,IEnumerable<Net.Result> links)=>Post(new(query,"Веб-поиск",DateTime.Now,
        links.Take(6).Where(p=>Uri.TryCreate(p.Link,UriKind.Absolute,out var uri)&&uri.Scheme=="https")
        .Select(p=>new BoardLink(p.Title,p.Link,new Uri(p.Link).IdnHost)).ToArray()));
    internal void SaveComparison(ShopQuery q,string details)=>Post(new(q.Text+" "+q.Range,details,DateTime.Now,
        compared.Take(8).Select((p,i)=>new BoardLink(p.Product.title,p.Product.url,p.Site.Name+"   ·   "+p.Product.price.ToString("0.##")+" ₽"+(p.Product.conditional?" по карте":"")+(p.Product.itemRating>0?"   ★ "+p.Product.itemRating:""),i+1,BoardKey(p))).ToArray()));
    static string BoardKey(Offer o)=>o.Product.url+"|"+o.Product.title+"|"+o.Product.price+"|"+o.Product.seller;
    internal bool Fresh(BoardLink c)=>c.Rank>0&&c.Rank<=compared.Length&&BoardKey(compared[c.Rank-1])==c.Key&&Environment.TickCount64-listed<300000;
    void Post(Collection c){
        if(!prefs.DeskEnabled||c.Links.Length==0)return;
        Collections.Insert(0,c);if(Collections.Count>6)Collections.RemoveAt(6);
        if(Desk is {Dead:false})Desk.UpdateBoard();
    }
}
internal sealed partial class SkyDesk
{
    readonly Grid board=new();
    readonly StackPanel sets=new(),entries=new();
    void BuildBoard(){
        board.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(278)});
        board.ColumnDefinitions.Add(new ColumnDefinition());
        var left=new DockPanel();
        var hero=new StackPanel{Margin=new Thickness(0,0,0,8)};
        hero.Children.Add(new Companion{Width=82,Height=82,HorizontalAlignment=HorizontalAlignment.Left});
        hero.Children.Add(Label("Подборки",26));hero.Children.Add(new TextBlock{Text="Поиск и сравнение цен",Foreground=Ink("D3C7EAFF"),Margin=new Thickness(3,0,0,12)});
        DockPanel.SetDock(hero,Dock.Top);left.Children.Add(hero);
        var clear=KeyButton("Очистить",()=>{agent.Collections.Clear();UpdateBoard();});
        DockPanel.SetDock(clear,Dock.Bottom);left.Children.Add(clear);
        left.Children.Add(new ScrollViewer{Content=sets,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden});
        var list=Tile(left);list.Background=Crystal.Pane(true);board.Children.Add(list);
        var pane=Tile(new ScrollViewer{Content=entries,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden});Grid.SetColumn(pane,1);board.Children.Add(pane);
        stage.Children.Add(board);
    }
    internal void ShowBoard(){Choose(null);stage.Children[0].Visibility=Visibility.Collapsed;board.Visibility=Visibility.Visible;UpdateBoard();}
    internal void UpdateBoard(){
        sets.Children.Clear();entries.Children.Clear();
        foreach(var c in agent.Collections){
            string q=c.Query.Trim();
            var b=KeyButton(q[..Math.Min(q.Length,21)]+(q.Length>21?"…":""),()=>ShowLinks(c));b.ToolTip=q;
            sets.Children.Add(b);
        }
        if(agent.Collections.Count>0){ShowLinks(agent.Collections[0]);return;}
        entries.Children.Add(Label("Что поискать?",26));
        entries.Children.Add(new TextBlock{Text="Сравню цены и соберу ссылки. Результаты останутся здесь до выхода из Ская.",TextWrapping=TextWrapping.Wrap,Foreground=Ink("D3D7EEFF"),Margin=new Thickness(3,4,0,21),FontSize=15});
        var input=new TextBox{FontSize=16,Foreground=Brushes.White,Background=Ink("42152141"),BorderBrush=Ink("48FFFFFF"),Padding=new Thickness(15),CaretBrush=Brushes.White,TextWrapping=TextWrapping.Wrap,MinHeight=80};
        entries.Children.Add(Crystal.InputBox(input));
        void Send(){if(input.Text.Trim().Length>0)RunRequest?.Invoke(input.Text.Trim());}
        input.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Send();}};
        var start=KeyButton("Начать поиск",Send,true);start.Margin=new Thickness(1,12,1,16);entries.Children.Add(start);
        entries.Children.Add(Label("Попробуй",16));
        foreach(string sample in new[]{"Сравни цены на беспроводную мышь до 3000 рублей","Найди на разных сайтах обзоры RTX 5060","Найди официальный сайт Blender"})
            entries.Children.Add(KeyButton(sample,()=>{input.Text=sample;input.Focus();}));
    }
    void ShowLinks(Agent.Collection c){
        entries.Children.Clear();entries.Children.Add(Label(c.Query,22));
        entries.Children.Add(new TextBlock{Text=c.When.ToString("HH:mm")+"    "+c.Detail,Foreground=Ink("CBCAE8FF"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,1,0,14)});
        foreach(var item in c.Links){
            var row=new DockPanel{Margin=new Thickness(2,7,2,7)};
            var buttons=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            buttons.Children.Add(KeyButton("Открыть",()=>_=Browse(item.Link,true)));
            if(agent.Fresh(item))buttons.Children.Add(KeyButton("В корзину",()=>{
                if(agent.Fresh(item))RunRequest?.Invoke("добавь вариант "+item.Rank);
                else status.Text="Список обновился. Сравни цены ещё раз.";
            },true));
            DockPanel.SetDock(buttons,Dock.Right);row.Children.Add(buttons);
            var col=new StackPanel{Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            col.Children.Add(new TextBlock{Text=item.Hint,Foreground=Ink("FF90E4FF"),FontWeight=FontWeights.SemiBold});
            var title=Label(item.Label,15);title.MaxHeight=62;title.TextTrimming=TextTrimming.CharacterEllipsis;col.Children.Add(title);
            row.Children.Add(col);
            entries.Children.Add(new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ink("22DAEEFF"),Padding=new Thickness(0,3,0,3)});
        }
    }
}
