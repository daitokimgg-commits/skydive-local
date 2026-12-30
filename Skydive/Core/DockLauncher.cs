using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using static Skydive.DockVisuals;
using static Skydive.Paint;

namespace Skydive;

internal sealed partial class SkyDock
{
    internal TextBox? queryBox;
    internal WirelessItem[]? ExampleDevices;
    internal static AppEntry[] Filter(AppEntry[] source,string query)
    {
        string key=Catalog.Key(query),alias=Catalog.Alias(query);
        if(key.Length==0)return source;
        return source.Where(a=>a.Key.Contains(key)||a.ProcessKey.Contains(key)||
                alias.Length!=0&&(a.Key==alias||a.ProcessKey==alias))
            .OrderBy(a=>a.Key==key?0:a.Key.StartsWith(key)?1:a.ProcessKey==key?2:3)
            .ThenBy(a=>a.Name.Length).ToArray();
    }
    void AskSky(string text)
    {
        if(preview)return;
        CloseMenu(false);sky.Open("home");
        if(text.Trim().Length==0)return;
        sky.Studio.Entry.Text=text;
        if(!sky.Studio.IsBusy)sky.Studio.Submit();
    }
    internal Grid Launcher(double w,double h,CancellationToken cancel)
    {
        bool split=w>=812;
        var body=new DockPanel{Margin=new(22,21,22,18)};
        var top=new DockPanel{Margin=new(0,0,0,11)};
        var more=Tool("Центр управления","\uE712",()=>Toggle("controls"),43);
        more.Margin=new(9,0,0,0);DockPanel.SetDock(more,Dock.Right);top.Children.Add(more);
        var mic=Tool("Говорить со Sky","\uE720",()=>{if(!preview){CloseMenu(false);sky.DockVoice();}},43);
        mic.Margin=new(9,0,0,0);DockPanel.SetDock(mic,Dock.Right);top.Children.Add(mic);
        var field=new DockPanel{Margin=new(13,0,12,0)};
        var search=Glyph("\uE721",17);search.Margin=new(0,0,10,0);field.Children.Add(search);
        var x=new Grid();
        var hint=Text("Найти приложение или спросить Sky",14,false,true);
        var input=queryBox=new TextBox{
            Background=Brushes.Transparent,BorderThickness=new(0),Padding=new(0),FontSize=15,
            VerticalAlignment=VerticalAlignment.Center,MaxLength=500,VerticalContentAlignment=VerticalAlignment.Center
        };
        input.SetResourceReference(Control.ForegroundProperty,"GlassInk");input.SetResourceReference(TextBox.CaretBrushProperty,"GlassInk");
        AutomationProperties.SetName(input,"Найти приложение или спросить Sky");
        x.Children.Add(hint);x.Children.Add(input);field.Children.Add(x);
        top.Children.Add(Tile(field,16));DockPanel.SetDock(top,Dock.Top);body.Children.Add(top);
        var bottom=new DockPanel{Margin=new(0,12,0,0)};
        var actions=Row();
        foreach(var b in new[]{
            Tool(prefs.DockAutoHide?"Закрепить панель":"Скрыть панель",prefs.DockAutoHide?"\uE718":"\uE70D",SetAutoHide),
            Tool("Уведомления Sky","\uE7F4",()=>Toggle("notices")),
            Tool("Открытые окна","\uE7C4",()=>Toggle("windows")),
            Tool("Устройства Bluetooth","\uE702",()=>Toggle("devices")),
            Tool("Параметры Sky","\uE713",()=>{CloseMenu(false);sky.Open("settings");}),
            Tool("Питание","\uE7E8",()=>Toggle("controls"))
        }){
            b.Margin=new(5,0,0,0);if(w<470)b.Width=31;actions.Children.Add(b);
        }
        DockPanel.SetDock(actions,Dock.Right);bottom.Children.Add(actions);
        var ask=Key("Спросить Sky  ·  Shift + Enter",Row(Glyph("\uE945",17),Text("  Спросить Sky",13,true)),()=>AskSky(input.Text),double.NaN,38,true);
        if(w<410)ask.Content=Glyph("\uE945",17);
        ask.Margin=new(0,0,4,0);bottom.Children.Add(ask);
        var footer=new StackPanel();
        footer.Children.Add(new Border{Height=1,Background=Ink("40FFFFFF"),Margin=new(0,7,0,0)});footer.Children.Add(bottom);
        DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
        var title=Text("Закреплено",15,true);
        var titleLine=new DockPanel{Margin=new(3,0,1,6)};
        bool allApps=Pins.Count==0;
        var switchText=Text("Все приложения  ›",12,true);
        var change=Key("Все приложения или закреплённые",switchText,()=>{},141,30,true);
        DockPanel.SetDock(change,Dock.Right);titleLine.Children.Add(change);titleLine.Children.Add(title);
        DockPanel.SetDock(titleLine,Dock.Top);body.Children.Add(titleLine);
        var list=new StackPanel();
        var scroll=Scroll(list);body.Children.Add(scroll);
        AppEntry? best=null;
        int cols=split?5:Math.Clamp((int)((w-52)/87),3,5);
        FrameworkElement AppGrid(IEnumerable<AppEntry> source){
            var grid=new UniformGrid{Columns=cols};
            foreach(var app in source){
                var mark=Icon(app,45);
                var tile=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var label=Text(app.Name,11.8);label.TextAlignment=TextAlignment.Center;
                label.Margin=new(2,5,2,0);
                tile.Children.Add(mark);tile.Children.Add(label);
                var btn=Key(app.Name,tile,()=>Launch(app),double.NaN,83);
                btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                btn.Margin=new(1,1,1,1);
                btn.PreviewMouseRightButtonUp+=(_,e)=>{
                    e.Handled=true;
                    AppActions(app,Running.Where(t=>DockInventory.Matches(app,t)).ToList(),"apps");
                };
                grid.Children.Add(btn);
            }
            return grid;
        }
        void Update(){
            string q=input.Text.Trim();
            bool typing=q.Length>0;
            hint.Visibility=typing?Visibility.Collapsed:Visibility.Visible;
            change.Visibility=typing||Pins.Count==0?Visibility.Collapsed:Visibility.Visible;
            switchText.Text=allApps?"‹  Закреплено":"Все приложения  ›";
            list.Children.Clear();scroll.ScrollToTop();
            var shown=typing?Filter(All,q):allApps?All:Pins.ToArray();
            title.Text=typing?"Найдено  ·  "+shown.Length:allApps?"Приложения":"Закреплено";
            best=shown.FirstOrDefault();
            if(shown.Length==0)list.Children.Add(Text(typing?"Попробуй другое название или спроси Sky.":"Обновляю список приложений…",13,false,true));
            int offset=0;
            void Append(){
                int count=cols*5;
                list.Children.Add(AppGrid(shown.Skip(offset).Take(count)));offset+=count;
                if(offset<shown.Length){
                    Button? moreRows=null;
                    moreRows=Key("Показать ещё",Text("Ещё приложения  ↓",13,true),()=>{
                        list.Children.Remove(moreRows!);Append();
                    },double.NaN,35,true);
                    list.Children.Add(moreRows);
                }
            }
            Append();
            if(!allApps&&!typing){
                int rows=Math.Clamp((int)((h-232)/85)-(int)Math.Ceiling(Pins.Count/(double)cols),0,2);
                var others=Running.Select(ForWindow).Where(a=>!Pins.Any(p=>p.Key==a.Key)&&a.Source!=SourceKind.Running)
                    .Concat(All.Where(a=>!Pins.Any(p=>p.Key==a.Key))).DistinctBy(a=>a.Key).Take(cols*rows).ToArray();
                if(others.Length>0){list.Children.Add(Rule());list.Children.Add(Text("Другие приложения",14,true));list.Children.Add(AppGrid(others));}
            }
        }
        change.Click+=(_,_)=>{allApps=!allApps;Update();};
        input.TextChanged+=(_,_)=>Update();
        input.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Enter){
                e.Handled=true;
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))AskSky(input.Text);
                else if(best!=null&&input.Text.Trim().Length>0)Launch(best);
                else if(input.Text.Trim().Length>0)AskSky(input.Text);
            }
            if(e.Key==System.Windows.Input.Key.Escape&&input.Text.Length>0){input.Clear();e.Handled=true;}
        };
        Update();
        if(!split)return Surface(prefs.Glass,31,body,out _);
        var pair=new Grid();
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.ColumnDefinitions.Add(new ColumnDefinition{Width=new(12)});
        pair.ColumnDefinitions.Add(new ColumnDefinition{Width=new(308)});
        pair.Children.Add(Surface(prefs.Glass,31,body,out _));
        var devices=Surface(prefs.Glass,31,Devices(cancel),out _);
        Grid.SetColumn(devices,2);pair.Children.Add(devices);
        return pair;
    }
}
