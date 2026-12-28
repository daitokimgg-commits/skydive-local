using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Skydive.Paint;

namespace Skydive;
internal sealed class DemoSurface:FrameworkElement
{
    internal int Offset;
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Mix(112,(0,"021B35"),(.36,"0D56A8"),(.63,"6546AA"),(1,"241750")),null,new Rect(0,0,ActualWidth,ActualHeight));
        dc.PushTransform(new TranslateTransform(Offset-60,0));
        dc.DrawGeometry(Mix(35,(0,"172268"),(.4,"30C8FF"),(.65,"5D82FF"),(1,"ADA8FF")),null,Shape("M-190,140 C145,346 290,-144 720,8 L790,408 L-190,408Z"));
        dc.DrawGeometry(Mix(72,(0,"DCFFFF"),(.19,"62E2FF"),(.39,"3A68FF"),(.67,"4420C5"),(1,"201965")),null,Shape("M-120,260 C185,252 350,-108 810,74 L812,360 L-120,360Z"));
        dc.DrawGeometry(Mix(60,(0,"150B5E"),(.42,"2C1F9C"),(.57,"965DF3"),(.73,"FDB6FA"),(1,"26128B")),null,Shape("M-65,362 C189,163 334,148 505,10 C572,-44 762,73 890,24 L888,368Z"));
        dc.DrawGeometry(Mix(111,(0,"0B2367"),(.49,"6250D5"),(.73,"A162FF"),(.88,"FF91D1"),(1,"FFF0CA")),null,Shape("M10,337 C194,243 367,144 467,72 C623,-21 719,32 849,-8 L850,373Z"));
        dc.DrawGeometry(Mix(26,(0,"193398"),(.22,"724BEE"),(.6,"EB78DD"),(.8,"FFB997"),(1,"FFE3CD")),null,Shape("M120,301 Q402,190 522,42 Q541,17 560,0 L620,-16 L793,317Z"));
        dc.DrawGeometry(Mix(118,(0,"132E70"),(.3,"6E22CE"),(.72,"FF86AA"),(1,"FFF0BF")),null,Shape("M205,352 C337,229 545,72 812,79 L789,368Z"));
        for(int i=0;i<11;i++)
            Curve(dc,Line(i%3==0?"87EEFEFF":"4DFBFEFF",i==0?1.8:.7),new(-24,239+i*5),new(246,175+i*3),new(414+i*4,-55));
        dc.Pop();
    }
}
internal static partial class Diagnostics
{
    static async Task CheckGlass()
    {
        var surface=new DemoSurface();
        var backdrop = new Window{Width=544,Height=278,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            Content=surface,Topmost=true,ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        backdrop.Show();await Task.Delay(200);
        var island = new Island{Left=backdrop.Left+(backdrop.ActualWidth-286)/2,Top=backdrop.Top+(backdrop.ActualHeight-98)/2};
        island.Optic.TestBackdrop=new System.Windows.Interop.WindowInteropHelper(backdrop).Handle;
        int samples=0;
        island.Optic.Sampled=()=>samples++;
        island.Show();
        await Task.Delay(500);
        void Snap(string name)
        {
            var bmp=new RenderTargetBitmap(1088,556,192,192,PixelFormats.Pbgra32);
            bmp.Render(surface);
            var view=new DrawingVisual();
            using(var dc=view.RenderOpen())
            {
                var pen=new VisualBrush(island.Root){Stretch=Stretch.Fill};
                dc.DrawRectangle(pen,null,new Rect(island.Left-backdrop.Left,island.Top-backdrop.Top,island.ActualWidth,island.ActualHeight));
            }
            bmp.Render(view);
            SavePng(name+".png",bmp);
        }
        Snap("Glass");Note("Live="+island.Optic.Live+", samples="+samples);
        surface.Offset=110;surface.InvalidateVisual();
        await Task.Delay(600);Snap("Glass2");
        Require(samples>=2,"live reflection changes at rest");
        island.Compact(true);island.Left=backdrop.Left+182;island.Top=backdrop.Top+72;
        await Task.Delay(390);Snap("Mini");
        Note("samples="+samples);
        island.Close();backdrop.Close();
    }
}
