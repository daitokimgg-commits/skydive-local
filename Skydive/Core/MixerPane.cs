using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static Skydive.DockVisuals;

namespace Skydive;

// Both the dock and the studio use the same session-specific, read-back verified mixer.
// Nothing polls the audio subsystem when the panel is closed.
internal sealed class MixerPane:StackPanel
{
    readonly Settings prefs;
    readonly StackPanel rows=new();
    readonly TextBlock status=Text("",12,false,true);
    int revision;
    bool Allowed=>prefs.AllowAudioCommands&&!prefs.SessionPaused;
    internal MixerPane(Settings settings)
    {
        prefs=settings;
        var line=new DockPanel{Margin=new(0,0,0,8)};
        var refresh=Tool("Обновить список","\uE72C",Reload,34);
        DockPanel.SetDock(refresh,Dock.Right);line.Children.Add(refresh);
        status.TextWrapping=TextWrapping.Wrap;status.Margin=new(0,0,8,0);
        line.Children.Add(status);Children.Add(line);Children.Add(rows);
        IsVisibleChanged+=(_,_)=>{if(IsVisible)Reload();else {revision++;rows.Children.Clear();}};
    }
    async void Reload()
    {
        int rev=++revision;rows.Children.Clear();
        if(!Allowed){status.Text="Разреши управление звуком в настройках Sky.";return;}
        status.Text="Ищу звуковые сеансы…";
        try{
            var items=await Task.Run(AppMixer.Read);
            if(!IsVisible||rev!=revision||!Allowed)return;
            status.Text=items.Length==0?"Запусти звук в приложении и обнови список.":"Громкость каждого приложения отдельно";
            foreach(var group in items.GroupBy(x=>x.Name)){
                int i=0;
                foreach(var row in group)Build(row,group.Count()==1?row.Name:row.Name+" · "+(++i));
            }
        }catch{if(rev==revision)status.Text="Нет доступа к устройству вывода. Обнови список.";}
    }

    void Build(AppMixer.Row row,string name)
    {
        var top=new DockPanel();
        var label=Text(row.Level+"%",13,true);
        DockPanel.SetDock(label,Dock.Right);top.Children.Add(label);top.Children.Add(Text(name,14,true));
        var track=new Grid{Height=28};
        var fill=new Border{Background=Paint.Ink("FF67B5FF"),CornerRadius=new(4),HorizontalAlignment=HorizontalAlignment.Left};
        var rail=new Grid{Height=7,VerticalAlignment=VerticalAlignment.Center};
        rail.Children.Add(new Border{Background=Paint.Ink("50A6B1C0"),CornerRadius=new(4)});rail.Children.Add(fill);
        var knob=new Border{CornerRadius=new(8),Width=15,Height=15,Background=Brushes.White,
            BorderBrush=Paint.Ink("905484BB"),BorderThickness=new(1),HorizontalAlignment=HorizontalAlignment.Left};
        var range=new Slider{Minimum=0,Maximum=100,Value=row.Level,SmallChange=1,LargeChange=5,IsMoveToPointEnabled=true,
            IsSnapToTickEnabled=true,TickFrequency=1,Opacity=.001,Cursor=System.Windows.Input.Cursors.Hand};
        AutomationProperties.SetName(range,"Громкость "+name);
        track.Children.Add(rail);track.Children.Add(knob);track.Children.Add(range);
        var glyph=Glyph(row.Muted?"\uE74F":"\uE767",18);
        bool mute=row.Muted;
        var tile=new DockPanel{Margin=new(12,9,12,5)};
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(95)};
        void Draw(){
            double left=Math.Max(0,track.ActualWidth-15)*range.Value/100;
            fill.Width=left+7.5;knob.Margin=new(left,0,0,0);
            label.Text=(int)range.Value+"%";track.Opacity=mute?.6:1;
            glyph.Text=mute?"\uE74F":"\uE767";
        }
        int rev=revision;
        bool writing=false,dirty=false,changeMute=false;
        async void Commit(){
            timer.Stop();
            if(writing||!IsVisible||revision!=rev||!Allowed)return;
            writing=true;
            try{
                while((dirty||changeMute)&&IsVisible&&Allowed&&revision==rev){
                    int? level=dirty?(int)range.Value:null;
                    bool? state=changeMute?mute:null;
                    dirty=changeMute=false;
                    bool ok=await Task.Run(()=>Allowed&&AppMixer.Set(row,level,state));
                    if(!ok)throw new InvalidOperationException();
                }
            }catch{
                if(revision==rev){tile.IsEnabled=false;status.Text="Сеанс изменился. Обнови список.";}
            }finally{writing=false;}
        }
        timer.Tick+=(_,_)=>Commit();
        tile.Unloaded+=(_,_)=>timer.Stop();
        range.ValueChanged+=(_,_)=>{dirty=true;Draw();if(!timer.IsEnabled)timer.Start();};
        range.LostMouseCapture+=(_,_)=>Commit();
        track.SizeChanged+=(_,_)=>Draw();
        var sound=Key("Звук · "+name,glyph,()=>{mute=!mute;changeMute=true;Draw();Commit();},40,40,true);
        sound.Margin=new(0,0,11,3);DockPanel.SetDock(sound,Dock.Left);tile.Children.Add(sound);
        tile.Children.Add(new StackPanel{Children={top,track}});
        var box=new Border{Child=tile,CornerRadius=new(16),Margin=new(0,0,0,7)};
        box.SetResourceReference(Border.BackgroundProperty,"GlassTile");rows.Children.Add(box);
    }
}
