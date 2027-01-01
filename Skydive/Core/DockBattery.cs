using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Skydive.DockVisuals;
using static Skydive.Paint;

namespace Skydive;

internal sealed partial class SkyDock
{
    internal DockPanel Devices(CancellationToken cancel)
    {
        var root=new DockPanel{Margin=new(20,21,20,19)};
        var list=new StackPanel();
        var summary=Text("Получаю данные…",13,false,true);
        summary.Margin=new(0,0,0,13);
        var retry=Tool("Обновить заряд","\uE72C",()=>{},34);
        root.Children.Add(Header("Устройства",retry));
        DockPanel.SetDock(summary,Dock.Top);root.Children.Add(summary);
        var settings=Key("Настройки Bluetooth",Row(Glyph("\uE702",17),Text("  Настройки Bluetooth",13,true)),
            ()=>OpenSystem("ms-settings:bluetooth"),double.NaN,39,true);
        settings.Margin=new(0,11,0,0);
        DockPanel.SetDock(settings,Dock.Bottom);root.Children.Add(settings);
        root.Children.Add(Scroll(list));
        void Render(WirelessItem[] items)
        {
            list.Children.Clear();
            int online=items.Count(i=>i.Connected);
            summary.Text=online==0?"Нет активных подключений":"Подключено  ·  "+online;
            if(items.Length==0){
                var empty=new StackPanel{Margin=new(6,23,6,23)};
                empty.Children.Add(Glyph("\uE702",36));
                var line=Text("Подключи наушники, мышь или клавиатуру в Windows",14,false,true);
                line.Margin=new(0,16,0,0);line.TextWrapping=TextWrapping.Wrap;line.TextAlignment=TextAlignment.Center;
                empty.Children.Add(line);list.Children.Add(Tile(empty,22,10));
            }
            foreach(var item in items){
                var inner=new Grid{Width=44,Height=44};
                inner.Children.Add(new Ellipse{Width=42,Height=42,Stroke=Ink("47FFFFFF"),StrokeThickness=3,Fill=Ink("14000000")});
                if(item.Connected&&item.Charge is int value&&value>0){
                    Brush colour=value<=15?Ink("FF755F"):value<=30?Ink("FFBE48"):Ink("5DE590");
                    if(value==100)inner.Children.Add(new Ellipse{Width=42,Height=42,Stroke=colour,StrokeThickness=3});
                    else{
                        double angle=2*Math.PI*value/100;
                        var path=new StreamGeometry();
                        using(var ctx=path.Open()){
                            ctx.BeginFigure(new Point(22,2.5),false,false);
                            ctx.ArcTo(new Point(22+19.5*Math.Sin(angle),22-19.5*Math.Cos(angle)),new Size(19.5,19.5),0,value>50,SweepDirection.Clockwise,true,false);
                        }
                        path.Freeze();
                        inner.Children.Add(new System.Windows.Shapes.Path{Data=path,Stroke=colour,StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
                    }
                }
                inner.Children.Add(Glyph(item.Icon,17));
                var row=new DockPanel();
                inner.Margin=new(0,0,12,0);row.Children.Add(inner);
                var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var title=Text(item.Name,14,true);title.ToolTip=item.Name;
                labels.Children.Add(title);
                var detail=Text(item.Detail,item.Connected&&item.Charge!=null?15:12.5,item.Connected&&item.Charge!=null,!item.Connected);
                detail.Margin=new(0,2,0,0);labels.Children.Add(detail);
                row.Children.Add(labels);
                var plate=Tile(row,20,11);
                plate.Margin=new(0,0,0,9);if(!item.Connected)plate.Opacity=.75;
                list.Children.Add(plate);
            }
        }
        bool reading=false;long nextRead=0;
        bool dirty=false;
        System.Windows.Interop.HwndSource? host=null;
        nint OnChange(nint hwnd,int message,nint w,nint lp,ref bool handled){
            if(message==0x219){dirty=true;nextRead=Environment.TickCount64+400;}
            return 0;
        }
        if(!preview){
            root.Loaded+=(_,_)=>{
                host=PresentationSource.FromVisual(root) as System.Windows.Interop.HwndSource;
                host?.AddHook(OnChange);
            };
            root.Unloaded+=(_,_)=>{if(host!=null&&!host.IsDisposed)host.RemoveHook(OnChange);host=null;};
        }
        WirelessItem[]? shown=null;
        async Task Refresh(){
            if(reading||cancel.IsCancellationRequested)return;
            retry.IsEnabled=false;reading=true;dirty=false;
            try{
                var items=ExampleDevices??await Task.Run(()=>DockDevices.Read(cancel),cancel);
                if(!cancel.IsCancellationRequested&&(shown==null||!shown.SequenceEqual(items))){Render(items);shown=items;}
            }catch(OperationCanceledException){}
            catch(Exception e){
                if(!cancel.IsCancellationRequested){summary.Text="Не удалось обновить Bluetooth";Paths.Log("dock-devices",e);}
            }finally{
                retry.IsEnabled=true;reading=false;
                nextRead=Environment.TickCount64+(dirty?450:6000);
            }
        }
        retry.Click+=async (_,_)=>await Refresh();
        if(!preview){
            var monitors=new List<Windows.Devices.Enumeration.DeviceWatcher>();
            void Changed(){
                if(cancel.IsCancellationRequested)return;
                root.Dispatcher.InvokeAsync(()=>{
                    if(cancel.IsCancellationRequested)return;
                    dirty=true;
                    nextRead=Math.Min(nextRead,Environment.TickCount64+350);
                });
            }
            void Watch(string filter){
                try{
                    var watch=Windows.Devices.Enumeration.DeviceInformation.CreateWatcher(filter,
                        new[]{"System.Devices.Aep.IsConnected"},Windows.Devices.Enumeration.DeviceInformationKind.AssociationEndpoint);
                    watch.Added+=(_,_)=>{if(watch.Status==Windows.Devices.Enumeration.DeviceWatcherStatus.EnumerationCompleted)Changed();};
                    watch.Removed+=(_,_)=>Changed();
                    watch.Updated+=(_,e)=>{if(e.Properties.ContainsKey("System.Devices.Aep.IsConnected"))Changed();};
                    watch.Start();monitors.Add(watch);
                }catch(Exception e){Paths.Log("radio-watch",e);}
            }
            root.Loaded+=(_,_)=>{
                Watch(Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true));
                Watch(Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
            };
            root.Unloaded+=(_,_)=>{
                foreach(var watch in monitors)try{watch.Stop();}catch(InvalidOperationException){}
                monitors.Clear();
            };
        }
        refreshPanel=()=>{if(Environment.TickCount64>=nextRead&&!reading)_=Refresh();};
        _=Refresh();return root;
    }
}
