using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static System.Math;

namespace Skydive;

internal static partial class Motion
{
    internal static void MoveLens(Border lens,int index,double width,bool animate)
    {
        if(lens.RenderTransform is not TranslateTransform move||move.IsFrozen)
        {
            lens.RenderTransform=move=new TranslateTransform();
            animate=false;
        }
        double x=index*width,from=move.X;
        double old=lens.ActualWidth>0?lens.ActualWidth:width;
        lens.Width=width;
        move.BeginAnimation(TranslateTransform.XProperty,null);
        lens.BeginAnimation(FrameworkElement.WidthProperty,null);
        move.X=x;
        if(!animate||CalmNow||Abs(x-from)<.5&&Abs(width-old)<.5)return;
        // Front edge flows first. Catch up with the trailing edge without stretching the labels.
        double stretch=Min(width*.42,Abs(x-from)*.3+Abs(width-old)*.24);
        var left=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        var size=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        void Frame(double t,double offset,double w){
            var ease=new KeySpline(.22,.65,.32,1);
            left.KeyFrames.Add(new SplineDoubleKeyFrame(offset,TimeSpan.FromMilliseconds(t),ease));
            size.KeyFrames.Add(new SplineDoubleKeyFrame(w,TimeSpan.FromMilliseconds(t),ease));
        }
        Frame(0,from,old);Frame(114,(x+from)*.5-stretch*.5,width+stretch);
        Frame(211,x+Sign(x-from)*1.3,width*.988);Frame(297,x,width);
        move.BeginAnimation(TranslateTransform.XProperty,left);
        lens.BeginAnimation(FrameworkElement.WidthProperty,size);
    }

    internal static bool CalmNow=>LiquidGlass.Calm||!SystemParameters.ClientAreaAnimation;
    sealed class Flow
    {
        internal double Progress;
        internal Action? Stop;
    }
    static readonly DependencyProperty FlowKey=DependencyProperty.RegisterAttached("Flow",typeof(Flow),typeof(Motion));
    internal static bool Flowing(Grid root)=>root.GetValue(FlowKey) is Flow;
    internal static void StopBloom(Grid root)=>(root.GetValue(FlowKey) as Flow)?.Stop?.Invoke();
    internal static void Bloom(Grid root,Point anchor,Action? whenClosed)
    {
        var previous=root.GetValue(FlowKey) as Flow;
        bool close=whenClosed!=null;
        double start=previous?.Progress??(close?1:0);
        previous?.Stop?.Invoke();
        double w=root.ActualWidth,h=root.ActualHeight;
        if(CalmNow||w<32||h<32||!root.IsVisible||(close&&start<=.001)){
            whenClosed?.Invoke();return;
        }
        var glass=root.Children.OfType<LiquidGlass>().FirstOrDefault();
        IEnumerable<UIElement> Items(){
            foreach(UIElement x in root.Children){
                if(x is LiquidGlass optic){
                    if(optic.Child!=null)yield return optic.Child;
                    continue;
                }
                if(x is Grid g&&g.Children.OfType<LiquidGlass>().Any()){
                    foreach(UIElement child in g.Children)if(child is not LiquidGlass)yield return child;
                }else yield return x;
            }
        }
        var content=Items().Select(x=>(node:x,opacity:x.Opacity)).ToArray();
        // A single outline clock drives both directions. Reversing while the
        // panel opens starts at the last drawn contour, including the text fade.
        // Do not blur the entire live tree or re-measure a changing Path each frame.
        var border=new System.Windows.Shapes.Path{
            Width=w,Height=h,IsHitTestVisible=false,Stretch=Stretch.None,Stroke=Crystal.Rim(),StrokeThickness=2.2
        };
        var original=root.Clip;
        root.Children.Add(border);
        var flow=new Flow{Progress=start};
        TimeSpan? last=null;
        double elapsed=0;
        bool stopped=false;
        void Unload(object sender,RoutedEventArgs args)=>End();
        void End(){
            if(stopped)return;
            stopped=true;
            CompositionTarget.Rendering-=Step;
            root.Unloaded-=Unload;
            root.Clip=original;
            root.Children.Remove(border);
            foreach(var item in content)item.node.Opacity=item.opacity;
            root.ClearValue(FlowKey);
        }
        void Draw(double p){
            flow.Progress=p;
            double f=Clamp((p-.25)/.54,0,1);
            foreach(var item in content)item.node.Opacity=item.opacity*f*f*(3-2*f);
            root.Clip=border.Data=Drop(w,h,anchor,glass?.Corner??28,p);
            border.Opacity=Clamp((1-p)*3,0,1);
        }
        void Step(object? sender,EventArgs e)
        {
            if(stopped)return;
            var at=((RenderingEventArgs)e).RenderingTime;
            if(last==at)return;
            elapsed+=Clamp((at-(last??at)).TotalMilliseconds,0,45);
            last=at;
            double p=start+(close?-elapsed/205:elapsed/340);
            if((close?p<=0:p>=1)||!root.IsVisible||CalmNow){
                End();whenClosed?.Invoke();return;
            }
            if(p!=flow.Progress)Draw(p);
        }
        flow.Stop=End;
        root.SetValue(FlowKey,flow);
        root.Unloaded+=Unload;
        Draw(start);
        CompositionTarget.Rendering+=Step;
    }

    static readonly (double X,double Y)[] directions=Enumerable.Range(0,160)
        .Select(i=>(Cos(i*(2*PI/160)),Sin(i*(2*PI/160)))).ToArray();
    // Smooth union of the trigger circle and a growing rounded panel. Solve only the outline.
    internal static Geometry Drop(double w,double h,Point origin,double radius,double t)
    {
        double initial=Min(21,Min(w,h)*.38);
        double x=Clamp(origin.X*w,initial,w-initial),y=Clamp(origin.Y*h,initial,h-initial);
        double u=Clamp(t*1.29,0,1);
        double progress=u*u*(3-2*u);
        double spring=Sin(PI*Clamp((t-.53)/.47,0,1))*Min(5,h*.012);
        double hw=initial+(w*.5-initial)*progress, hh=initial+(h*.5-initial)*progress;
        double bulge=Sin(progress*PI);
        double cx=x+(w*.5-x)*progress+(w*.5-x)*.094*bulge;
        double cy=y+(h*.5-y)*progress+(h*.5-y)*.102*bulge;
        cy+=Sign(h*.5-y)*spring;
        double corner=Min(Min(hw,hh),radius+bulge*Min(hw,hh)*.63);
        double neck=initial*(1.3*bulge+.001);
        double Distance(double a,double b){
            double dx=Abs(a-cx)-hw+corner,dy=Abs(b-cy)-hh+corner;
            double panel=Sqrt(Max(0,dx)*Max(0,dx)+Max(0,dy)*Max(0,dy))+Min(Max(dx,dy),0)-corner;
            double dot=Sqrt((a-x)*(a-x)+(b-y)*(b-y))-initial*(1-progress);
            double fuse=Max(0,neck-Abs(panel-dot));
            return Min(dot,panel)-fuse*fuse/(4*neck);
        }
        var shape=new StreamGeometry();
        using(var path=shape.Open()){
            for(int i=0;i<directions.Length;i++){
                var (ux,uy)=directions[i];
                double near=0,far=w+h;
                for(int j=0;j<15;j++){
                    double mid=(near+far)*.5;
                    if(Distance(cx+ux*mid,cy+uy*mid)<0)near=mid;else far=mid;
                }
                var pt=new Point(cx+ux*near,cy+uy*near);
                if(i==0)path.BeginFigure(pt,true,true);else path.LineTo(pt,true,true);
            }
        }
        shape.Freeze();return shape;
    }
}
