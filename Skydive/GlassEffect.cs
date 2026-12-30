using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using static Skydive.Paint;
namespace Skydive;
internal sealed class GlassEffect:ShaderEffect
{
    internal static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty(nameof(Input),typeof(GlassEffect),0,SamplingMode.Bilinear);
    internal static readonly DependencyProperty SizeProperty=DependencyProperty.Register(nameof(Size),typeof(Point4D),typeof(GlassEffect),new UIPropertyMetadata(new Point4D(300,120,28,.04),PixelShaderConstantCallback(0)));
    internal static readonly DependencyProperty OpticsProperty=DependencyProperty.Register(nameof(Optics),typeof(Point4D),typeof(GlassEffect),new UIPropertyMetadata(new Point4D(.06,.13,.45,1),PixelShaderConstantCallback(1)));
    public Brush Input{get=>(Brush)GetValue(InputProperty);set=>SetValue(InputProperty,value);}
    public Point4D Size{get=>(Point4D)GetValue(SizeProperty);set=>SetValue(SizeProperty,value);}
    public Point4D Optics{get=>(Point4D)GetValue(OpticsProperty);set=>SetValue(OpticsProperty,value);}
    static readonly Lazy<PixelShader> Program=new(()=>{
        var ps=new PixelShader();
        using var buffer=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Assets","Glass.ps"));
        ps.SetStreamSource(buffer);ps.Freeze();return ps;
    });
    public GlassEffect(){
        PixelShader=Program.Value;
        UpdateShaderValue(InputProperty);UpdateShaderValue(SizeProperty);UpdateShaderValue(OpticsProperty);
    }
    internal void Update(double w,double h,double radius,double clarity,bool adaptive=false){
        double r=Math.Min(Math.Min(w,h)*.5,radius);
        double rim=Math.Min(24,r*.78);
        Size=new(w,h,r,1/Math.Max(1,rim));
        Optics=new(rim/w,rim/h,Math.Clamp(clarity,0,1),adaptive?0:.54);
    }
}
internal sealed class GlassFinish:FrameworkElement
{
    readonly LiquidGlass host;
    internal GlassFinish(LiquidGlass host){this.host=host;IsHitTestVisible=false;}
    protected override void OnRender(DrawingContext dc)=>host.Highlights(dc);
}
internal static class Crystal
{
    internal static Brush Rim()=>Mix(67,(0,"BAFFFFFF"),(.19,"46FFFFFF"),(.45,"1DFFFFFF"),(.76,"41FFFFFF"),(1,"A0FFFFFF"));
    internal static Brush Pane(bool accent=false)=>accent?
        Mix(124,(0,"58FFFFFF"),(.34,"27FFFFFF"),(.73,"32FFFFFF"),(1,"46FFFFFF")):
        Mix(135,(0,"38FFFFFF"),(.36,"1FFFFFFF"),(.73,"24FFFFFF"),(1,"35FFFFFF"));
    internal static Border InputBox(TextBox input){
        input.BorderThickness=new Thickness(0);input.Background=Brushes.Transparent;
        return new Border{Child=input,Padding=new Thickness(5,1,5,1),Background=Pane(),BorderBrush=Rim(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(19)};
    }
}
