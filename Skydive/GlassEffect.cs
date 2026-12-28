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
    internal void Update(double w,double h,double radius,double clarity){
        double r=Math.Min(Math.Min(w,h)*.5,radius);
        double rim=Math.Min(24,r*.78);
        Size=new(w,h,r,1/Math.Max(1,rim));
        Optics=new(rim*.91/w,rim*.91/h,Math.Clamp(.085+clarity*.67,.04,.86),0);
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
    internal static Brush Rim()=>Mix(67,(0,"BAF6FFFF"),(.19,"46DEFCFF"),(.45,"15CFEEFF"),(.76,"41BEDBFF"),(1,"A0F9FCFF"));
    internal static Brush Pane(bool accent=false)=>accent?
        Mix(124,(0,"525FCBFA"),(.34,"561B3557"),(.73,"79132449"),(1,"59534AA0")):
        Mix(135,(0,"432E567A"),(.26,"80152A4A"),(.73,"7311203C"),(1,"80403573"));
    internal static Border InputBox(TextBox input){
        input.BorderThickness=new Thickness(0);input.Background=Brushes.Transparent;
        return new Border{Child=input,Padding=new Thickness(5,1,5,1),Background=Mix(140,(0,"67111D3A"),(.7,"64233658"),(1,"435E6894")),BorderBrush=Rim(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(19)};
    }
}
