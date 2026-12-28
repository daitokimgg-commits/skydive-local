using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Skydive.Paint;
namespace Skydive;

public partial class Island
{
    internal Func<string,Film[]?>? PickList;
    internal Action<string>? PickMovie;
    internal Func<Film,bool>? SavedMovie,SaveMovie;

    void Pick(string phrase)
    {
        if(Busy||Movies.Visibility!=Visibility.Visible)return;
        Compact(mini);transientUntil=0;
        PickMovie?.Invoke(phrase);
    }
    void HideMovies()
    {
        if(Movies.Visibility!=Visibility.Visible)return;
        Body.Visibility=Visibility.Visible;Movies.Visibility=Visibility.Collapsed;
        MovieRows.Children.Clear();
    }
    void ShowMovies(string text,Film[] titles)
    {
        Body.Visibility=Visibility.Collapsed;Movies.Visibility=Visibility.Visible;
        MovieHeading.Text=text.Split('\n')[0];
        MovieRows.Rows=titles.Length;
        Expanded(502,78+59*titles.Length,oldLeft,oldTop);
        if(!LiquidGlass.Calm){
            var turn=new RotateTransform();
            Renew.RenderTransform=turn;
            turn.BeginAnimation(RotateTransform.AngleProperty,new System.Windows.Media.Animation.DoubleAnimation(-180,0,TimeSpan.FromMilliseconds(440)){EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}});
        }
        Pet.Margin=new Thickness(22,16,0,0);Pet.Width=Pet.Height=48;
        transientUntil=Environment.TickCount64+25000;
        MovieRows.Children.Clear();
        int i=0;
        foreach(var film in titles){
            var color=new[]{"83DFEF","BAAEFF","FFAFC5"}[i];
            var layout=new DockPanel{Width=Math.Max(230,Width-148-(Satellite.Visibility==Visibility.Visible?Aside:0))};
            var number=new Border{Child=new TextBlock{Text=(++i).ToString(),Foreground=Ink("101B35"),FontSize=14,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center},
                Background=Ink(color),VerticalAlignment=VerticalAlignment.Center,Width=28,Height=28,CornerRadius=new CornerRadius(14),Margin=new Thickness(0,0,12,0)};
            DockPanel.SetDock(number,Dock.Left);layout.Children.Add(number);
            var play=new System.Windows.Shapes.Path{Data=Geometry.Parse("M2,2 Q2,0 4,1 L15,7 Q17,8 15,9 L4,15 Q2,16 2,14 Z"),Fill=Ink(color),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(play,Dock.Right);layout.Children.Add(play);
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            stack.Children.Add(new TextBlock{Text=film.Name,FontSize=14.5,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis});
            stack.Children.Add(new TextBlock{Text=film.Pitch,FontSize=12.5,Foreground=Ink("D8E9FC"),TextTrimming=TextTrimming.CharacterEllipsis});
            layout.Children.Add(stack);
            var button=new Button{Content=layout,Background=Mix(15,(0,"230C213C"),(1,"240D1934")),Margin=new Thickness(0,2,0,2),ToolTip="Включить «"+film.Name+"»"};
            System.Windows.Automation.AutomationProperties.SetName(button,"Включить "+film.Name);
            button.Click+=(_,_)=>Pick("включи "+(film.Anime?"аниме":"фильм")+" «"+film.Name+"»");
            var row=new DockPanel();
            var bookmark=new System.Windows.Shapes.Path{Width=17,Height=20,Data=Geometry.Parse("M2,3 Q2,1 4,1 L13,1 Q15,1 15,3 V18 L8.5,13.3 L2,18 Z"),Stroke=Ink(color),StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round};
            var save=new Button{Width=36,Height=36,Margin=new Thickness(7,0,0,0),Content=bookmark,Background=Ink("22102346")};
            void Flag(bool on){
                bookmark.Fill=on?Ink(color):Brushes.Transparent;
                save.ToolTip=on?"Убрать из закладок":"Сохранить на потом";
                System.Windows.Automation.AutomationProperties.SetName(save,save.ToolTip+" · "+film.Name);
            }
            Flag(SavedMovie?.Invoke(film)==true);
            save.Click+=(_,_)=>{
                try{Flag(SaveMovie?.Invoke(film)==true);Motion.Appear(bookmark);}
                catch{MovieHeading.Text="Не удалось сохранить";}
            };
            DockPanel.SetDock(save,Dock.Right);row.Children.Add(save);row.Children.Add(button);
            MovieRows.Children.Add(row);
        }
        Motion.Appear(Movies);
    }
}
