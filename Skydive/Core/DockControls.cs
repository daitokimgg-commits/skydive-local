using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using static Skydive.DockVisuals;
using static Skydive.Paint;
using static System.Math;

namespace Skydive;

internal sealed partial class SkyDock
{
    [DllImport("user32.dll")]static extern bool LockWorkStation();
    internal FrameworkElement Controls()
    {
        var stack=new StackPanel();
        var power=new UniformGrid{Rows=1,Columns=4,Height=73,Margin=new(-4,8,-4,0)};
        var safe=new Grid{Height=81};safe.Children.Add(power);
        stack.Children.Add(Header("Управление",Tool("Орбита","\uE81E",()=>Toggle("orbit"),34),Tool("Выйти из Sky","\uE8AC",()=>Request("quit","Выйти из Sky и вернуть панель Windows?"),34),Tool("Микшер приложений","\uE9E9",()=>Toggle("mixer"),34),Tool("Параметры Sky","\uE713",()=>{CloseMenu(false);sky.Open("settings");},34)));
        var upper=new UniformGrid{Rows=1,Columns=2,Height=132};
        var netMark=Glyph("\uE701",27);netMark.Foreground=Brushes.White;
        var netTitle=Text("Сеть",14,true);var netStatus=Text("Проверяю…",11.5,false,true);
        netTitle.TextAlignment=netStatus.TextAlignment=TextAlignment.Center;
        var disc=new Border{Child=netMark,Background=Ink("3887FA"),Width=50,Height=50,CornerRadius=new(25),Margin=new(0,0,0,9)};
        var net=Key("Параметры сети",new StackPanel{Children={disc,netTitle,netStatus}},
            ()=>OpenSystem("ms-settings:network-status"),tile:true);
        net.Margin=new(0,0,5,0);upper.Children.Add(net);
        void Network(){
            try{
                var n=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
                    .OrderByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211).FirstOrDefault();
                netTitle.Text=n==null?"Сеть":n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Wi-Fi":"Ethernet";
                netStatus.Text=n==null?"Нет подключения":"Подключено";
                netMark.Text=n?.NetworkInterfaceType==NetworkInterfaceType.Ethernet?"\uE839":"\uE701";
                disc.Background=Ink(n==null?"38FFFFFF":"3887FA");
            }catch{netStatus.Text="Параметры";}
        }
        Network();
        var song=Text("",13,true);var artist=Text("",11.5,false,true);
        var play=Glyph("\uE768",17);var note=Glyph("\uE8D6",18);note.Foreground=Brushes.White;
        var cover=new Border{Child=note,Width=34,Height=34,CornerRadius=new(9),Margin=new(0,0,0,4),HorizontalAlignment=HorizontalAlignment.Left};
        var audio=new StackPanel{Children={cover,song,artist}};
        var transport=new UniformGrid{Columns=3,Rows=1,Height=31,Margin=new(0,3,0,0)};
        async void Command(string action){
            if(preview)return;
            if(!await sky.Agent.Media.Send(action))sky.Island.Toast("Нет активного проигрывателя");
        }
        transport.Children.Add(Key("Назад",Glyph("\uE892",15),()=>Command("previous")));
        transport.Children.Add(Key("Пауза или воспроизведение",play,()=>Command("toggle")));
        transport.Children.Add(Key("Дальше",Glyph("\uE893",15),()=>Command("next")));
        audio.Children.Add(transport);
        var music=Tile(audio,19,10);music.Margin=new(5,0,0,0);upper.Children.Add(music);
        stack.Children.Add(upper);
        Track? last=null;
        void TrackState(){
            var now=sky.Agent.Media.Now;
            if(song.Text!=""&&now?.Title==last?.Title&&now?.Playing==last?.Playing&&now?.Cover==last?.Cover)return;
            last=now;song.Text=now?.Title??"Музыка";song.ToolTip=song.Text;artist.Text=now?.Artist??"Нет воспроизведения";
            play.Text=now?.Playing==true?"\uE769":"\uE768";
            cover.Background=now?.Cover is {} art?new ImageBrush(art){Stretch=Stretch.UniformToFill}:Mix(119,(0,"F26891"),(.5,"A656E4"),(1,"4A6AF7"));
            note.Visibility=now?.Cover==null?Visibility.Visible:Visibility.Hidden;
        }
        TrackState();
        var mid=new Grid{Height=158,Margin=new(0,10,0,12)};
        mid.ColumnDefinitions.Add(new ColumnDefinition());mid.ColumnDefinitions.Add(new ColumnDefinition());
        var faders=new UniformGrid{Columns=2,Rows=1,Margin=new(0,0,5,0)};
        var light=Level(true,out var updateLight);light.Margin=new(0,0,5,0);
        var volume=Level(false,out var updateVolume);volume.Margin=new(5,0,0,0);
        faders.Children.Add(light);faders.Children.Add(volume);mid.Children.Add(faders);
        Button Quick(string title,string icon,Action click){
            var label=Text(title,11.4,true);label.TextAlignment=TextAlignment.Center;label.Margin=new(0,7,0,0);
            var b=Key(title,new StackPanel{Children={Glyph(icon,20),label}},click,tile:true);
            b.Margin=new(4);return b;
        }
        var quick=new UniformGrid{Rows=2,Columns=2,Margin=new(1,-4,-4,-4)};
        quick.Children.Add(Quick("Bluetooth","\uE702",()=>Toggle("devices")));
        quick.Children.Add(Quick("Окна","\uE7C4",()=>Toggle("windows")));
        bool muted=false;
        var mute=Quick("Звук","\uE74F",()=>{});
        mute.Click+=(_,_)=>{
            if(preview)return;
            try{Device.Sound(new(muted?"unmute":"mute"));ReadSound();}catch{OpenSystem("ms-settings:sound");}
        };
        quick.Children.Add(mute);
        quick.Children.Add(Quick("Параметры","\uE713",()=>OpenSystem("ms-settings:")));
        Grid.SetColumn(quick,1);mid.Children.Add(quick);stack.Children.Add(mid);
        void ReadSound(){
            if(preview){updateVolume(60);return;}
            try{
                using var enumerator=new MMDeviceEnumerator();using var dev=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                var state=dev.AudioEndpointVolume;muted=state.Mute;updateVolume((int)Round(state.MasterVolumeLevelScalar*100));
                ((TextBlock)((StackPanel)mute.Content).Children[0]).Text=muted?"\uE74F":"\uE767";
            }catch{updateVolume(null);}
        }
        async Task ReadLight(){
            if(preview){updateLight(70);return;}
            try{
                var result=await Device.Brightness(new("brightness",Query:true),Win.Mouse,default);
                var match=Regex.Match(result,@"(\d{1,3})%");
                if(match.Success)updateLight(int.Parse(match.Groups[1].Value));
            }catch{updateLight(null);}
        }
        ReadSound();_=ReadLight();
        long next=Environment.TickCount64+1800;
        refreshPanel=()=>{
            if(Environment.TickCount64<next)return;
            next=Environment.TickCount64+1800;
            ReadSound();Network();TrackState();
        };
        var mixer=Key("Громкость по приложениям",Text("Микшер приложений    ›",14,true),()=>Toggle("mixer"),h:37,tile:true);
        mixer.Margin=new(0,0,0,9);stack.Children.Add(mixer);
        stack.Children.Add(new Border{Height=1,Background=Ink("42FFFFFF")});
        void Request(string kind,string question){
            if(safe.Children.Count>1)safe.Children.RemoveAt(1);
            var confirm=new StackPanel{Margin=new(0,9,0,0)};
            var buttons=new UniformGrid{Rows=1,Columns=2,Margin=new(0,8,0,0)};
            buttons.Children.Add(Key("Отмена",Text("Отмена",13,true),()=>{
                safe.Children.Remove(confirm);power.Visibility=Visibility.Visible;
            },double.NaN,36,true));
            buttons.Children.Add(Key("Подтвердить",Text("Подтвердить",13,true),async ()=>{
                if(preview)return;
                CloseMenu(false);
                if(kind=="quit"){sky.Quit();return;}
                try{var result=await Device.Power(kind,default);sky.Island.Toast(result);}
                catch(Exception e){Paths.Log("dock-power",e);sky.Island.Toast("Windows отклонила команду");}
            },double.NaN,36,true));
            confirm.Children.Add(Text(question,15,true));confirm.Children.Add(buttons);
            power.Visibility=Visibility.Collapsed;
            safe.Children.Add(confirm);confirm.BringIntoView();Motion.Appear(confirm);
        }
        power.Children.Add(Quick("Блокировка","\uE72E",()=>{if(!preview){CloseMenu(false);LockWorkStation();}}));
        power.Children.Add(Quick("Сон","\uE708",()=>Request("sleep","Перейти в спящий режим?")));
        power.Children.Add(Quick("Перезапуск","\uE777",()=>Request("restart","Перезагрузить компьютер?")));
        power.Children.Add(Quick("Выключить","\uE7E8",()=>Request("shutdown","Выключить компьютер?")));
        stack.Children.Add(safe);
        var scroll=Scroll(stack);scroll.Margin=new(20,19,20,16);return scroll;
    }

    int soundDelta;bool nudging,flipMute;
    async void NudgeSound(int delta)
    {
        if(disposed||preview)return;
        if(delta==0)flipMute=!flipMute;else soundDelta=Clamp(soundDelta+delta,-100,100);
        if(nudging)return;
        nudging=true;
        try{
            string result="";
            while((soundDelta!=0||flipMute)&&!disposed){
                var change=soundDelta;var flip=flipMute;
                soundDelta=0;flipMute=false;
                result=await Task.Run(()=>{
                    using var enumerator=new MMDeviceEnumerator();
                    using var dev=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    var level=dev.AudioEndpointVolume;
                    if(change!=0){
                        level.MasterVolumeLevelScalar=Clamp(level.MasterVolumeLevelScalar+change/100f,0,1);
                        if(change>0)level.Mute=false;
                    }
                    if(flip)level.Mute=!level.Mute;
                    return level.Mute?"Без звука":"Громкость  "+Round(level.MasterVolumeLevelScalar*100)+"%";
                });
                await Task.Delay(45);
            }
            if(!disposed&&result.Length>0)sky.Island.Toast(result);
        }catch{if(!disposed)sky.Island.Toast("Нет устройства вывода");}
        finally{nudging=false;}
    }
    internal static double LevelAt(double y,double height)=>height>0?Clamp(100-y/height*100,0,100):0;
    Border Level(bool brightness,out Action<int?> update)
    {
        var root=new Grid{Margin=new(1),Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.SizeNS};
        var scale=new ScaleTransform(1,0);
        var fill=new Border{Background=Brushes.White,RenderTransformOrigin=new Point(.5,1),RenderTransform=scale};
        var label=Text("—",13,true);label.HorizontalAlignment=HorizontalAlignment.Center;label.VerticalAlignment=VerticalAlignment.Top;label.Margin=new(0,13,0,0);
        var icon=Glyph(brightness?"\uE706":"\uE767",22);
        icon.VerticalAlignment=VerticalAlignment.Bottom;icon.Margin=new(0,0,0,15);
        var slider=new Slider{Orientation=Orientation.Vertical,Minimum=0,Maximum=100,IsMoveToPointEnabled=true,
            SmallChange=1,LargeChange=5,Opacity=0,IsHitTestVisible=false,IsSnapToTickEnabled=false};
        AutomationProperties.SetName(slider,brightness?"Яркость":"Громкость");
        root.Children.Add(fill);root.Children.Add(label);root.Children.Add(icon);root.Children.Add(slider);
        bool read=false,interacting=false;double? current=null;
        void PaintValue(double? n){
            current=n;
            string text=n.HasValue?Round(n.Value)+"%":"—";
            if(label.Text!=text)label.Text=text;
            double dest=(n??0)/100,from=scale.ScaleY;
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            scale.ScaleY=dest;
            if(!preview&&root.IsVisible&&!Motion.CalmNow&&Abs(dest-from)>.001){
                var ease=new System.Windows.Media.Animation.DoubleAnimation(from,dest,TimeSpan.FromMilliseconds(interacting?46:135)){
                    EasingFunction=new System.Windows.Media.Animation.QuadraticEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut},
                    FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop};
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,ease);
            }
            if(n>=85)label.Foreground=Ink("202024");else label.SetResourceReference(TextBlock.ForegroundProperty,"GlassInk");
            if(n>=16)icon.Foreground=Ink("202024");else icon.SetResourceReference(TextBlock.ForegroundProperty,"GlassInk");
        }
        root.SizeChanged+=(_,_)=>{
            root.Clip=new RectangleGeometry(new Rect(0,0,root.ActualWidth,root.ActualHeight),18,18);
            PaintValue(current);
        };
        // Keep rendering tied to the pointer, not to the audio endpoint or DDC response.
        bool pending=false,writing=false;
        var monitorPoint=Win.Mouse;
        long localUntil=0;
        var wait=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(brightness?110:32)};
        async void Flush(){
            wait.Stop();
            if(preview||!pending||writing)return;
            int n=(int)Round(slider.Value);
            pending=false;writing=true;
            try{
                if(brightness)await Device.Brightness(new("brightness",n),monitorPoint,default);
                else await Task.Run(()=>Device.Sound(new("volume",n)));
            }catch{
                if(!disposed&&root.IsVisible&&!pending)sky.Island.Toast("Не удалось изменить уровень");
            }finally{
                writing=false;localUntil=Environment.TickCount64+400;
                if(pending&&!disposed)wait.Start();
            }
        }
        wait.Tick+=(_,_)=>Flush();
        slider.ValueChanged+=(_,_)=>{
            PaintValue(slider.Value);
            if(read||preview)return;
            pending=true;
            if(!writing&&!wait.IsEnabled)wait.Start();
        };
        // A Slider's default vertical template only hit-tests its narrow track and thumb.
        // Capture at the entire tile, keeping keyboard and automation on the Slider.
        void PointAt(double y)=>slider.Value=LevelAt(y,root.ActualHeight);
        void EndGesture(){
            interacting=false;
            if(root.IsMouseCaptured)root.ReleaseMouseCapture();
            Flush();
        }
        root.PreviewMouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            slider.Focus();monitorPoint=Win.Mouse;
            interacting=root.CaptureMouse();
            PointAt(e.GetPosition(root).Y);
        };
        root.PreviewMouseMove+=(_,e)=>{
            if(!interacting||!root.IsMouseCaptured)return;
            e.Handled=true;
            if(e.LeftButton==System.Windows.Input.MouseButtonState.Released){EndGesture();return;}
            PointAt(e.GetPosition(root).Y);
        };
        root.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!interacting)return;
            e.Handled=true;PointAt(e.GetPosition(root).Y);EndGesture();
        };
        root.LostMouseCapture+=(_,_)=>{interacting=false;Flush();};
        root.PreviewMouseWheel+=(_,e)=>{
            e.Handled=true;monitorPoint=Win.Mouse;
            slider.Value=Clamp(slider.Value+Sign(e.Delta)*2,0,100);
        };
        root.Unloaded+=(_,_)=>{wait.Stop();if(!disposed)EndGesture();};
        update=n=>{
            if(pending||writing||interacting||root.IsMouseCaptureWithin||Environment.TickCount64<localUntil)return;
            read=true;slider.Value=n??0;read=false;PaintValue(n);
        };
        return Tile(root,20);
    }
}
