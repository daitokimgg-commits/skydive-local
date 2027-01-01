using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using static Skydive.DockVisuals;
using static Skydive.Paint;
namespace Skydive;

internal sealed partial class SkyDock
{
    readonly List<string> shelf=[];
    DispatcherTimer? orbitTick;
    long deadline;
    int seconds=1500,span=1500;
    Ellipse? ring;
    int Remaining=>deadline==0?seconds:Math.Max(0,(int)((deadline-Environment.TickCount64+999)/1000));
    UIElement OrbitIcon(){
        var mark=new Grid{Width=34,Height=34};
        mark.Children.Add(new Ellipse{Width=19,Height=19,Fill=Mix(66,(0,"79F7ED"),(.45,"509FFF"),(1,"A986FF"))});
        mark.Children.Add(new Ellipse{Width=34,Height=13,Stroke=Ink("DEF0FFFF"),StrokeThickness=1.35,
            RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-27)});
        mark.Children.Add(new Ellipse{Width=5,Height=5,Fill=Brushes.White,Margin=new(22,0,0,14)});
        mark.Children.Add(ring=new Ellipse{StrokeThickness=2,Stroke=Ink("79F7DC"),RenderTransformOrigin=new(.5,.5),RenderTransform=new RotateTransform(-90)});
        OrbitStatus();return mark;
    }
    void OrbitStatus(){
        if(ring==null)return;
        ring.Visibility=deadline==0?Visibility.Hidden:Visibility.Visible;
        if(deadline!=0)ring.StrokeDashArray=new DoubleCollection{Math.Max(.01,Math.PI*16*Remaining/span),65};
    }
    void SetTimer(int total,bool run){
        orbitTick?.Stop();deadline=0;seconds=total;
        if(run&&total>0){
            deadline=Environment.TickCount64+total*1000L;
            if(orbitTick==null){
                orbitTick=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
                orbitTick.Tick+=(_,_)=>{
                    if(Remaining==0){
                        orbitTick.Stop();deadline=0;seconds=0;
                        if(!disposed&&!prefs.SessionPaused)sky.Island.Toast("Время вышло  ·  пора передохнуть");
                    }
                    OrbitStatus();
                };
            }
            orbitTick.Start();
        }
        OrbitStatus();refreshPanel?.Invoke();
    }
    internal DockPanel Orbit(){
        var root=new DockPanel{Margin=new(19,17,19,15)};
        root.Children.Add(Header("Орбита",Tool("Устройства","\uE702",()=>Toggle("devices")),Tool("Закрыть","\uE711",()=>CloseMenu())));
        var stack=new StackPanel();
        var focus=new DockPanel();
        var counter=Text("",32,true);
        var action=Tool("Начать или приостановить","\uE768",()=>{},44);
        var reset=Tool("Сбросить","\uE72C",()=>SetTimer(span,false),37);
        action.Margin=new(8,0,0,0);
        action.Click+=(_,_)=>SetTimer(Remaining==0?span:Remaining,deadline==0);
        foreach(var b in new[]{action,reset}){DockPanel.SetDock(b,Dock.Right);focus.Children.Add(b);}
        var numbers=new StackPanel();numbers.Children.Add(Text("ФОКУС",11,true,true));numbers.Children.Add(counter);
        focus.Children.Add(numbers);
        var presets=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new(0,8,0,0)};
        foreach(int n in new[]{5,15,25,45}){
            var p=Key(n+" минут",Text(n+" мин",13,true),()=>{span=60*n;SetTimer(span,true);},double.NaN,30);
            p.Margin=new(2,0,2,0);presets.Children.Add(p);
        }
        stack.Children.Add(Tile(new StackPanel{Children={focus,presets}},21,12));
        string previous=Paths.Read("orbit-note.json","");
        var note=new TextBox{Text=preview?"Собрать идеи для нового проекта":previous,Height=61,MaxLength=2000,
            Padding=new(8),FontSize=14,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new(0),
            Background=Brushes.Transparent,CaretBrush=Brushes.White,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        note.SetResourceReference(Control.ForegroundProperty,"GlassInk");
        System.Windows.Automation.AutomationProperties.SetName(note,"Быстрая заметка");
        void Copy(string value){
            if(preview||string.IsNullOrEmpty(value))return;
            try{Clipboard.SetText(value);sky.Island.Toast("Скопировано");}catch{sky.Island.Toast("Буфер обмена занят");}
        }
        var label=Text("Заметка на этом ПК",13,true);
        label.VerticalAlignment=VerticalAlignment.Center;
        var tools=new DockPanel{Margin=new(3,10,3,4)};
        var copy=Tool("Скопировать заметку","\uE8C8",()=>Copy(note.Text),29);
        DockPanel.SetDock(copy,Dock.Right);tools.Children.Add(copy);tools.Children.Add(label);
        stack.Children.Add(tools);stack.Children.Add(Tile(note,16));
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
        void Save(){
            delay.Stop();
            if(preview||note.Text==previous)return;
            try{Paths.Save("orbit-note.json",note.Text);previous=note.Text;label.Text="Заметка сохранена";}
            catch{label.Text="Не удалось сохранить";}
        }
        delay.Tick+=(_,_)=>Save();
        note.TextChanged+=(_,_)=>{delay.Stop();delay.Start();label.Text="Заметка на этом ПК";};
        root.Unloaded+=(_,_)=>Save();
        var files=new StackPanel();
        var target=Tile(files,17,10);target.Margin=new(0,11,0,11);target.AllowDrop=true;
        void Populate(){
            files.Children.Clear();
            files.Children.Add(Text("Полка  ·  перетащи сюда файлы",13,true));
            if(shelf.Count==0){
                var tip=Text("До 4 ссылок до выхода из Sky",12,false,true);tip.Margin=new(0,4,0,0);
                files.Children.Add(tip);
            }
            foreach(string file in shelf){
                var entry=new DockPanel{Margin=new(0,5,0,0)};
                var remove=Tool("Убрать с полки","\uE711",()=>{shelf.Remove(file);Populate();},28);
                var path=Tool("Копировать путь","\uE8C8",()=>Copy(file),28);
                foreach(var b in new[]{remove,path}){DockPanel.SetDock(b,Dock.Right);entry.Children.Add(b);}
                var name=Text(System.IO.Path.GetFileName(file),13);name.TextTrimming=TextTrimming.CharacterEllipsis;
                entry.Children.Add(Key("Показать в папке",name,()=>{
                    if(preview)return;
                    if(!File.Exists(file)&&!Directory.Exists(file)){sky.Island.Toast("Файл перемещён");return;}
                    try{
                        Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                            "/select,\""+file+"\""){UseShellExecute=false})?.Dispose();
                        CloseMenu();
                    }catch{sky.Island.Toast("Папка недоступна");}
                },double.NaN,30));
                files.Children.Add(entry);
            }
        }
        target.PreviewDragOver+=(_,e)=>{e.Handled=true;e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Link:DragDropEffects.None;};
        target.Drop+=(_,e)=>{
            e.Handled=true;e.Effects=DragDropEffects.Link;
            if(e.Data.GetData(DataFormats.FileDrop) is not string[] paths)return;
            foreach(var file in paths.Take(4).Reverse()){
                if(!System.IO.Path.IsPathFullyQualified(file)||file.StartsWith(@"\\")||file.Contains('"'))continue;
                shelf.RemoveAll(p=>StringComparer.OrdinalIgnoreCase.Equals(file,p));shelf.Insert(0,file);
            }
            if(shelf.Count>4)shelf.RemoveRange(4,shelf.Count-4);
            Populate();
        };
        Populate();stack.Children.Add(target);
        var winter=Text("",14,true);
        stack.Children.Add(Key("Новый год",Row(Glyph("\uE9C8",19),winter),()=>{
            if(!preview)sky.SetWinter(!prefs.Winter);
            refreshPanel?.Invoke();
        },double.NaN,41));
        refreshPanel=()=>{
            int left=Remaining;
            counter.Text=$"{left/60:00}:{left%60:00}";
            string glyph=deadline==0?"\uE768":"\uE769";
            if(action.Content is TextBlock t)t.Text=glyph;
            winter.Text="   Новый год     "+(prefs.Winter?"Включён":"Выключен");
        };
        refreshPanel();
        root.Children.Add(Scroll(stack));return root;
    }
}
