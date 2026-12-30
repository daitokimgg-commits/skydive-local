using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using static Skydive.DockVisuals;
using static Skydive.Paint;

namespace Skydive;

internal sealed partial class SkyDock
{
    internal DockPanel Calendar(DateTime today)
    {
        var root=new DockPanel{Margin=new(22,18,22,18)};
        var month=new DateTime(today.Year,today.Month,1);
        var digits=Text(today.ToString("HH:mm"),48);digits.FontWeight=FontWeights.Light;
        var date=Text(today.ToString("dddd, d MMMM",Russian),15,false,true);
        var header=new StackPanel{Children={digits,date,Rule()}};
        var table=new UniformGrid{Rows=7,Columns=7};
        var heading=Text("",17,true);
        var nav=new DockPanel{Margin=new(0,0,0,6)};
        void Render(int delta){
            month=month.AddMonths(delta);
            heading.Text=Russian.TextInfo.ToTitleCase(month.ToString("MMMM yyyy",Russian));
            table.Children.Clear();
            foreach(var weekday in new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"}){
                var label=Text(weekday,12,false,true);label.TextAlignment=TextAlignment.Center;table.Children.Add(label);
            }
            DateTime first=month.AddDays(-((int)month.DayOfWeek+6)%7);
            for(int i=0;i<42;i++){
                var d=first.AddDays(i);
                bool highlight=d.Date==today.Date;
                var text=Text(d.Day.ToString(),14,highlight,false);
                text.TextAlignment=TextAlignment.Center;
                if(highlight)text.Foreground=Brushes.White;
                var cell=new Border{Margin=new(2),CornerRadius=new(18),Child=text,
                    Background=highlight?Ink("327FFA"):Brushes.Transparent,Opacity=d.Month==month.Month?1:.36};
                table.Children.Add(cell);
            }
            if(delta!=0)Motion.Appear(table);
        }
        foreach(var b in new[]{Tool("Следующий месяц","\uE76C",()=>Render(1),32),Tool("Прошлый месяц","\uE76B",()=>Render(-1),32)}){
            b.Margin=new(6,0,0,0);DockPanel.SetDock(b,Dock.Right);nav.Children.Add(b);
        }
        nav.Children.Add(heading);header.Children.Add(nav);
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new UniformGrid{Columns=2,Margin=new(0,8,0,0),Height=36};
        var now=Key("Сегодня",Text("Сегодня",13,true),()=>{month=new DateTime(today.Year,today.Month,1);Render(0);},tile:true);
        now.Margin=new(0,0,4,0);footer.Children.Add(now);
        footer.Children.Add(Key("Центр уведомлений",Text("Уведомления",13,true),()=>Toggle("notices"),tile:true));
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(table);Render(0);
        refreshPanel=()=>digits.Text=DateTime.Now.ToString("HH:mm");
        return root;
    }
}
