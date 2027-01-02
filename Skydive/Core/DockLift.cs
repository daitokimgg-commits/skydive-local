using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Skydive;

// Move the tile content, leaving the button hit box and hover transform stationary.
internal sealed partial class SkyDock
{
    internal static void Bounce(FrameworkElement tile,bool landing)
    {
        var scale=new ScaleTransform();
        var y=new TranslateTransform();
        tile.RenderTransformOrigin=new Point(.5,.91);
        tile.RenderTransform=new TransformGroup{Children={scale,y}};
        void Play(Animatable target,DependencyProperty property,double a,double b,double c,double end){
            var curve=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            void Key(int ms,double value)=>curve.KeyFrames.Add(new SplineDoubleKeyFrame(value,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),new KeySpline(.23,.72,.36,1)));
            Key(0,a);Key(landing?74:125,b);Key(landing?132:222,c);Key(landing?205:305,end);
            target.BeginAnimation(property,curve);
        }
        Play(y,TranslateTransform.YProperty,landing?-7:0,landing?2:-10,landing?-2:1,0);
        Play(scale,ScaleTransform.ScaleXProperty,1,landing?1.12:.96,landing?.97:1.07,1);
        Play(scale,ScaleTransform.ScaleYProperty,1,landing?.78:1.09,landing?1.04:.91,1);
    }
    void PulseApp(string key,bool landing){
        if(disposed||preview||Motion.CalmNow||!IsVisible)return;
        var anchor=anchors.GetValueOrDefault("app/"+key)??anchors.GetValueOrDefault(landing?"view":"apps");
        if(anchor?.Content is Grid grid)Bounce(grid,landing);
    }
}
