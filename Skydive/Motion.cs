using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
namespace Skydive;
internal static partial class Motion
{
    static DoubleAnimation Ease(double to,int duration)=>new(to,TimeSpan.FromMilliseconds(duration)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
    static Button? Owner(object source)
    {
        if(source is not DependencyObject o)return null;
        while(o is Visual){if(o is Button button)return button;o=VisualTreeHelper.GetParent(o);}
        return null;
    }
    static void Scale(Button? b,double factor,int ms=165)
    {
        if(b==null||CalmNow||!b.IsEnabled||b.Parent is FrameworkElement{Name:"TabRow"})return;
        if(b.RenderTransform is not ScaleTransform zoom||zoom.IsFrozen){
            b.RenderTransformOrigin=new Point(.5,.5);
            b.RenderTransform=zoom=new ScaleTransform();
        }
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Ease(factor,ms));
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Ease(factor,ms));
    }
    internal static void Attach(Window window)
    {
        RowGlide.Attach(window);
        Button? hovered=null;
        window.PreviewMouseMove+=(_,e)=>{
            var next=Owner(e.OriginalSource);if(ReferenceEquals(next,hovered))return;
            Scale(hovered,1);hovered=next;Scale(next,1.027);
        };
        window.MouseLeave+=(_,_)=>{Scale(hovered,1);hovered=null;};
        window.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,e)=>Scale(Owner(e.OriginalSource),.935,83)),true);
        window.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler((_,e)=>Scale(Owner(e.OriginalSource),1.027,195)),true);
    }
    private static readonly DependencyProperty AnimationEnd=DependencyProperty.RegisterAttached("AnimationEnd",typeof(long),typeof(Motion),new PropertyMetadata(0L));
    internal static bool Opening(FrameworkElement el)=>Window.GetWindow(el) is {} win&&Environment.TickCount64<(long)win.GetValue(AnimationEnd);
    internal static void Reveal(FrameworkElement panel,Point? origin=null)
    {
        if(CalmNow)return;
        if(Window.GetWindow(panel) is {} win)win.SetValue(AnimationEnd,Environment.TickCount64+340);
        if(panel is Grid grid&&grid.Children.OfType<LiquidGlass>().Any()){
            Bloom(grid,origin??new Point(.5,.04),null);
        }else Appear(panel);
    }
    static void Soften(UIElement el,int delay=0)
    {
        if(CalmNow||el.Effect!=null||el.ReadLocalValue(UIElement.EffectProperty)!=DependencyProperty.UnsetValue)return;
        var blur=new BlurEffect{Radius=3.6,RenderingBias=RenderingBias.Performance};
        var fade=Ease(0,170);
        fade.BeginTime=TimeSpan.FromMilliseconds(delay);
        fade.Completed+=(_,_)=>{if(ReferenceEquals(el.Effect,blur))el.ClearValue(UIElement.EffectProperty);};
        el.Effect=blur;blur.BeginAnimation(BlurEffect.RadiusProperty,fade);
    }
    internal static void Appear(FrameworkElement el)
    {
        if(CalmNow)return;
        Soften(el);
        var slide=new TranslateTransform(0,7);el.RenderTransform=slide;
        slide.BeginAnimation(TranslateTransform.YProperty,Ease(0,210));
        var fade=Ease(1,185);fade.From=.25;el.BeginAnimation(UIElement.OpacityProperty,fade);
    }
}
