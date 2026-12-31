using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Shapes;
using static Skydive.Paint;
namespace Skydive;

internal sealed partial class GlassMenu:Window
{
    readonly StackPanel items=new();
    readonly Point origin;
    readonly Border panel;
    internal readonly LiquidGlass Optic;
    readonly Grid root=new(){Margin=new Thickness(10)};
    bool shown;
    internal GlassMenu(Point mouse,bool glass,string title,string hint="",bool large=false)
    {
        Title="Skydive · "+title;
        origin=mouse;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;ShowInTaskbar=false;Topmost=true;ShowActivated=true;
        FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;
        Background=Brushes.Transparent;Foreground=Brushes.White;
        SizeToContent=SizeToContent.Height;Width=large?393:306;
        MaxHeight=Math.Min(620,SystemParameters.WorkArea.Height-20);
        Optic=new LiquidGlass{Corner=30,ActiveGlass=glass,InkTarget=this};
        Resources["GlassInk"]=Brushes.White;Resources["GlassSub"]=Ink("DBFFFFFF");Resources["GlassLinkInk"]=Ink("AAE0FF");
        SetResourceReference(ForegroundProperty,"GlassInk");root.Children.Add(Optic);
        panel=new Border{Background=Ink("1F000000"),Margin=new Thickness(2),CornerRadius=new CornerRadius(28),Padding=new Thickness(10,9,10,10)};
        var rows=new DockPanel();
        var header=new DockPanel{Margin=new Thickness(7,3,7,8)};
        if(!large)header.Children.Add(new Companion{Width=48,Height=48,Margin=new Thickness(-5,-1,7,0)});
        var label=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        label.Children.Add(new TextBlock{Text=title,FontSize=large?15.5:18,FontWeight=FontWeights.SemiBold});
        if(hint!="")label.Children.Add(new TextBlock{Text=hint,Opacity=.8,FontSize=11.8,Margin=new Thickness(0,1,0,0)});
        header.Children.Add(label);
        DockPanel.SetDock(header,Dock.Top);rows.Children.Add(header);
        rows.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,Content=items});
        panel.Child=rows;root.Children.Add(panel);Content=root;
        Motion.Attach(this);LocationChanged+=(_,_)=>Optic.Schedule();
        Deactivated+=(_,_)=>{if(shown&&IsVisible)DismissGlass();};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){DismissGlass();e.Handled=true;}
            else if(e.Key is Key.Up or Key.Down){
                var direction=e.Key==Key.Up?FocusNavigationDirection.Previous:FocusNavigationDirection.Next;
                (Keyboard.FocusedElement as UIElement??this).MoveFocus(new TraversalRequest(direction));e.Handled=true;
            }
        };
        KeyboardNavigation.SetTabNavigation(this,KeyboardNavigationMode.Cycle);
    }
    internal void Divider()=>items.Children.Add(new Border{Height=1,Background=Ink("38EBF6FF"),Margin=new Thickness(11,6,11,6)});
    internal void Row(string glyph,string title,Action click,bool? toggle=null,bool main=false,bool warning=false)
    {
        var b=GlassSheet.Button("",false);if(!main)b.Tag="Quiet";
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(0);b.Height=36;b.Margin=new Thickness(0,1,0,1);
        b.Background=main?Ink("3556C3F9"):Brushes.Transparent;
        b.BorderBrush=main?Ink("56E8FDFF"):Brushes.Transparent;b.FontWeight=FontWeights.Normal;
        b.MouseEnter+=Highlight;b.GotKeyboardFocus+=Highlight;
        b.MouseLeave+=Normal;b.LostKeyboardFocus+=Normal;
        void Highlight(object? _,RoutedEventArgs e){b.Background=Ink(warning?"52E87580":"3CDAF5FF");b.BorderBrush=Ink("60FFFFFF");}
        void Normal(object? _,RoutedEventArgs e){if(!b.IsKeyboardFocused&&!b.IsMouseOver){b.Background=main?Ink("3556C3F9"):Brushes.Transparent;b.BorderBrush=main?Ink("56E8FDFF"):Brushes.Transparent;}}
        var row=new DockPanel{Width=Width-70,Height=32,VerticalAlignment=VerticalAlignment.Center};
        var color=warning?"FFC7D3":main?"A3F4FF":"DCEFFF";
        var icon=new TextBlock{Text=glyph,Width=30,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),Foreground=Ink(color),FontSize=15.5,VerticalAlignment=VerticalAlignment.Center};
        if(!warning)icon.SetResourceReference(TextBlock.ForegroundProperty,main?"GlassLinkInk":"GlassInk");
        row.Children.Add(icon);
        if(toggle is bool active){
            var knob=new Border{Background=active?Ink("63D5DD"):Ink("3DFFFFFF"),BorderBrush=Ink("69FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Width=33,Height=20,VerticalAlignment=VerticalAlignment.Center};
            knob.Child=new Ellipse{Width=14,Height=14,Fill=active?Ink("0E3049"):Brushes.White,Margin=new Thickness(2,0,2,0),HorizontalAlignment=active?HorizontalAlignment.Right:HorizontalAlignment.Left};
            DockPanel.SetDock(knob,Dock.Right);row.Children.Add(knob);
        }else if(main){
            var arrow=new TextBlock{Text="\uE72A",FontFamily=icon.FontFamily,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink("C9F5FF")};
            arrow.SetResourceReference(TextBlock.ForegroundProperty,"GlassSub");DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
        }
        var caption=new TextBlock{Text=title,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,FontWeight=main?FontWeights.SemiBold:FontWeights.Normal};
        caption.SetResourceReference(TextBlock.ForegroundProperty,"GlassInk");row.Children.Add(caption);
        b.Content=row;System.Windows.Automation.AutomationProperties.SetName(b,title);
        b.Click+=(_,_)=>{if(IsVisible)Close();click();};
        items.Children.Add(b);
    }
    internal void Display(bool live=true)
    {
        var area=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)origin.X,(int)origin.Y)).WorkingArea;
        var source=HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle())!;
        var matrix=source.CompositionTarget.TransformFromDevice;
        Point p=matrix.Transform(origin);var low=matrix.Transform(new Point(area.Left,area.Top));var high=matrix.Transform(new Point(area.Right,area.Bottom));
        MaxHeight=Math.Min(MaxHeight,high.Y-low.Y-2);
        root.Measure(new Size(Width,MaxHeight));
        var height=Math.Min(MaxHeight,root.DesiredSize.Height);
        bool flip=p.Y+height>high.Y;
        Left=Math.Clamp(p.X+(p.X+Width>high.X?-Width+16:-16),low.X,Math.Max(low.X,high.X-Width));
        Top=Math.Clamp(p.Y+(flip?-height+15:-15),low.Y,Math.Max(low.Y,high.Y-height));
        if(!live){ShowActivated=false;Topmost=false;}
        root.Opacity=0;
        Show();UpdateLayout();
        if(live){Activate();shown=true;}
        Motion.Reveal(root,new Point(Math.Clamp((p.X-Left)/Width,0,1),flip?.95:.05));
        root.Opacity=1;Optic.Schedule();
    }
}
