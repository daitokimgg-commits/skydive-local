using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
namespace Skydive;
internal static class Motion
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
        if(b==null||LiquidGlass.Calm||!b.IsEnabled)return;
        if(b.RenderTransform is not ScaleTransform zoom||zoom.IsFrozen){
            b.RenderTransformOrigin=new Point(.5,.5);
            b.RenderTransform=zoom=new ScaleTransform();
        }
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Ease(factor,ms));
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Ease(factor,ms));
    }
    internal static void Attach(Window window)
    {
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
        if(LiquidGlass.Calm)return;
        if(Window.GetWindow(panel) is {} win)win.SetValue(AnimationEnd,Environment.TickCount64+340);
        var zoom=new ScaleTransform();
        panel.RenderTransformOrigin=origin??new Point(.5,.085);panel.RenderTransform=zoom;
        static DoubleAnimationUsingKeyFrames Spring(double start,double peak)
        {
            var sequence=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            sequence.KeyFrames.Add(new LinearDoubleKeyFrame(start,TimeSpan.Zero));
            sequence.KeyFrames.Add(new SplineDoubleKeyFrame(peak,TimeSpan.FromMilliseconds(182),new KeySpline(.19,.8,.24,1)));
            sequence.KeyFrames.Add(new SplineDoubleKeyFrame(.997,TimeSpan.FromMilliseconds(259),new KeySpline(.3,.02,.23,1)));
            sequence.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(336),new KeySpline(.28,0,.33,1)));
            return sequence;
        }
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Spring(.93,1.012));
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Spring(.865,1.015));
        var fade=Ease(1,145);fade.From=.18;fade.FillBehavior=FillBehavior.Stop;
        panel.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    internal static void Appear(FrameworkElement el)
    {
        if(LiquidGlass.Calm)return;
        var slide=new TranslateTransform(0,7);el.RenderTransform=slide;
        slide.BeginAnimation(TranslateTransform.YProperty,Ease(0,210));
        var fade=Ease(1,185);fade.From=.25;el.BeginAnimation(UIElement.OpacityProperty,fade);
    }
}
