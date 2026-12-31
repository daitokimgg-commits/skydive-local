using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Drawing.Imaging;
using static Skydive.Paint;
using static System.Math;
using PixelFormat=System.Drawing.Imaging.PixelFormat;

namespace Skydive;

// Dynamic optical backing. Only the small area below the lens is sampled, in memory.
// Live refracted background with a variable clear center and two specular edges.
public sealed class LiquidGlass : Grid
{
    readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private WriteableBitmap? texture;
    private Lens lens=new();
    private Backdrop desktop=new();
    private bool clearPane;
    private readonly Border glassImage=new(){IsHitTestVisible=false};
    private readonly Border backing=new(){IsHitTestVisible=false};
    private readonly BlurEffect diffuser=new(){KernelType=KernelType.Gaussian,RenderingBias=RenderingBias.Performance};
    private readonly GlassFinish finish;
    private readonly Grid clip=new(){IsHitTestVisible=false};
    private GlassEffect? effect;
    private int[] previous=[];
    private UIElement? child;
    public UIElement? Child{get=>child;set{if(child!=null)Children.Remove(child);child=value;if(value!=null)Children.Add(value);}}
    internal bool Accelerated=>effect!=null;
    internal long LastFrameUs;
    internal static double Clarity=.72;
    internal static bool Calm;
    private double sheen=.35,claritySeen=-1;
    private double radius=36;
    private bool enabled=true, sampling, queued;
    private nint host;
    internal nint TestBackdrop {get;set;}
    private int generation;
    private long busyUntil;
    int stable;
    // Floating surfaces may opt into dark lettering over a bright backing.
    internal FrameworkElement? InkTarget {get;set;}
    internal bool Light {get;private set;}
    internal bool SlowWhenIdle {get;set;}
    Geometry? outline;
    internal void Contour(Geometry? shape)
    {
        outline=shape;
        if(shape==null)FitClip();else clip.Clip=shape;
        InvalidateVisual();finish.InvalidateVisual();
    }
    private bool paletteReady;
    internal void MatchInk(int[] pixels)
    {
        if(InkTarget==null||pixels.Length==0)return;
        long sum=0;int count=0;
        for(int i=0;i<pixels.Length;i+=Max(1,pixels.Length/937)){
            int p=pixels[i];sum+=(p>>16&255)*3+(p>>8&255)*6+(p&255);count++;
        }
        bool light=sum>count*(paletteReady?(Light?1300:1580):1450);
        if(paletteReady&&Light==light)return;
        Light=light;paletteReady=true;
        InkTarget.Resources["GlassLinkInk"]=Ink(light?"1158A9":"ACE1FF");
        InkTarget.Resources["GlassInk"]=Ink(light?"151619":"FFFFFF");
        InkTarget.Resources["GlassSub"]=Ink(light?"C923252A":"CFFFFFFF");
        InkTarget.Resources["GlassTile"]=light?Mix(89,(0,"94FFFFFF"),(1,"63FFFFFF")):Crystal.Pane(true);
        InkTarget.Resources["GlassField"]=Ink(light?"71FFFFFF":"35FFFFFF");
        InkTarget.Resources["GlassHover"]=Ink(light?"A5FFFFFF":"53FFFFFF");
        finish.InvalidateVisual();
    }
    public bool Midnight {get;set;}
    public double Corner { get=>radius; set{radius=value; FitClip(); InvalidateVisual();} }
    public bool ActiveGlass { get=>enabled; set{if(enabled==value)return;enabled=value;Reset();} }
    internal bool Live =>texture!=null;
    internal Func<int,int,int,int,int[]>? TestSource {get;set;}
    internal Action? Sampled;
    public LiquidGlass()
    {
        glassImage.Child=backing;glassImage.ClipToBounds=true;
        clip.Children.Add(glassImage);Children.Add(clip);Children.Add(finish=new GlassFinish(this));
        if((RenderCapability.Tier>>16)>0&&RenderCapability.IsPixelShaderVersionSupported(2,0)){
            try{glassImage.Effect=effect=new GlassEffect();}
            catch(Exception e){effect=null;Paths.Log("glass-effect",e);}
        }
        timer.Interval=TimeSpan.FromMilliseconds(138);
        timer.Tick+=(_,_)=>Sample();
        Loaded+=(_,_)=>Reset();
        Unloaded+=(_,_)=>Reset();
        IsVisibleChanged+=(_,_)=>Reset();
        SizeChanged+=(_,_)=>{
            generation++;FitClip();finish.InvalidateVisual();InvalidateVisual();Schedule();
        };
        MouseMove+=(_,e)=>
        {
            if(ActualWidth<=0)return;
            var at=e.GetPosition(this);
            double f=Clamp(at.X/ActualWidth,0,1);
            if(Abs(sheen-f)>.025){sheen=f;finish.InvalidateVisual();}
        };
    }
    void FitClip()
    {
        if(outline!=null){clip.Clip=outline;return;}
        if(ActualWidth<=2||ActualHeight<=2)return;
        double round=Min(radius,Min(ActualWidth,ActualHeight)*.5);
        clip.Clip=new RectangleGeometry(new Rect(.8,.8,ActualWidth-1.6,ActualHeight-1.6),round,round);
    }
    internal void Schedule()
    {
        busyUntil=Environment.TickCount64+400;
        if(!IsVisible||!enabled)return;
        if(!sampling&&!queued){
            queued=true;
            Dispatcher.InvokeAsync(()=>{queued=false;Sample();},DispatcherPriority.Background);
        }
    }
    private void Reset()
    {
        generation++;
        texture=null;backing.Background=null;previous=[];stable=0;clearPane=false;
        lens=new();desktop=new();
        if(Light&&InkTarget!=null)MatchInk([0]);
        paletteReady=false;Light=false;finish.InvalidateVisual();
        timer.Stop();
        host=(PresentationSource.FromVisual(this) as HwndSource)?.Handle??0;
        if(IsVisible && IsLoaded && enabled){timer.Start();Schedule();}
        InvalidateVisual();
    }
    private async void Sample()
    {
        if(sampling||!IsVisible||!IsLoaded||!enabled||PresentationSource.FromVisual(this)==null)return;
        var dpi=VisualTreeHelper.GetDpi(this);
        var origin=PointToScreen(new Point(0,0));
        if(Motion.Opening(this)&&Window.GetWindow(this) is {} owner){
            var root=owner.PointToScreen(new Point(0,0));
            if(double.IsFinite(root.X)&&double.IsFinite(root.Y))
                origin=new Point(root.X+Math.Max(0,owner.ActualWidth-ActualWidth)*dpi.DpiScaleX/2,root.Y+Math.Max(0,owner.ActualHeight-ActualHeight)*dpi.DpiScaleY/2);
        }
        int w=(int)Round(ActualWidth*dpi.DpiScaleX),h=(int)Round(ActualHeight*dpi.DpiScaleY);
        if(w<20||h<18)return;
        if(w>6144||h>4096||(long)w*h>6_000_000){ShowClearPane();return;}
        var fast=Environment.TickCount64<busyUntil;
        if(texture!=null&&(Motion.Opening(this)||Window.GetWindow(this)?.Content is Grid menu&&Motion.Flowing(menu))){
            timer.Interval=TimeSpan.FromMilliseconds(85);return;
        }
        if(host==0)host=(PresentationSource.FromVisual(this) as HwndSource)?.Handle??0;
        if(host==0)return;
        timer.Interval=TimeSpan.FromMilliseconds(TestBackdrop!=0||TestSource!=null?95:
            fast?64:stable>=3?(SlowWhenIdle||Calm?1500:840):Calm?520:260);
        var gen=generation;
        if(Math.Abs(claritySeen-Clarity)>.001){claritySeen=Clarity;finish.InvalidateVisual();}
        double r=Min(radius*dpi.DpiScaleX, Min(w,h)*.5);
        var provider=TestSource;
        var scene=desktop;var capture=lens;var target=host;var demo=TestBackdrop;
        int x=(int)Round(origin.X),y=(int)Round(origin.Y);
        sampling=true;
        try
        {
            var clock=Stopwatch.StartNew();
            bool gpu=effect!=null,adaptive=InkTarget!=null;
            var frame=await Task.Run(()=>
            {
                var pixels=provider!=null?provider(x,y,w,h):scene.Sample(target,demo,x,y,w,h);
                if(pixels.Length==0)return (pixels,changed:false,first:false);
                if(!gpu)return capture.Render(x,y,w,h,r,(_,_,_,_)=>pixels,adaptive);
                bool fresh=!ReferenceEquals(previous,pixels)&&!pixels.AsSpan().SequenceEqual(previous);
                return (pixels:pixels,changed:fresh,first:false);
            });
            LastFrameUs=clock.ElapsedTicks*1000000/Stopwatch.Frequency;
            if(gen!=generation || !IsVisible || !enabled)return;
            if(frame.pixels.Length==0){ShowClearPane();return;}
            Present(frame.pixels,frame.changed,w,h,gpu);
        }
        catch(Exception ex){if(ex is not TaskCanceledException)Paths.Log("glass",ex);timer.Interval=TimeSpan.FromSeconds(1);}
        finally{sampling=false;if(gen!=generation&&IsVisible&&IsLoaded&&enabled)Schedule();}
    }
    void ShowClearPane()
    {
        if(clearPane){stable=Min(40,stable+1);return;}
        clearPane=true;stable=0;texture=null;previous=[];backing.Background=null;
        lens=new();desktop.Release();if(Light)MatchInk([0]);
        InvalidateVisual();finish.InvalidateVisual();
    }
    internal void Present(int[] pixels,bool changed,int w,int h,bool gpu)
    {
            clearPane=false;
            bool create=texture==null || texture.PixelWidth!=w||texture.PixelHeight!=h;
            if(gpu)previous=pixels;
            if(create||changed)MatchInk(pixels);
            if(create){
                texture=new WriteableBitmap(w,h,96,96,PixelFormats.Bgr32,null);
                backing.Background=new ImageBrush(texture){Stretch=Stretch.Fill};
                backing.Effect=gpu?diffuser:null;
                FitClip();
                finish.InvalidateVisual();
            }
            // Keep the centre genuinely translucent, even over live wallpapers.
            // Apply opacity after the pixel shader. It emits opaque RGB, so opacity
            // on its own input does not make the composed window transparent.
            clip.Opacity=1-.86*Clamp(Clarity,0,1);
            if(create&&gpu&&w*h<260000)glassImage.CacheMode=new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
            if(gpu)diffuser.Radius=2.2+Math.Pow(1-Clamp(Clarity,0,1),1.25)*19;
            effect?.Update(ActualWidth,ActualHeight,radius,Clarity,InkTarget!=null);
            if(changed || create)
                texture!.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
            stable=changed||create?0:Math.Min(40,stable+1);
            if(!create && !changed)return;
            if(create)InvalidateVisual();
            Sampled?.Invoke();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<10||h<10)return;
        double r=Min(radius,Min(w,h)*.5);
        var rect=new Rect(.8,.8,w-1.6,h-1.6);
        if(outline!=null){
            if(!enabled||texture==null)dc.DrawGeometry(Ink(enabled?"79111317":"F0212226"),null,outline);
            return;
        }
        for(int i=6;i>0;i--)
        {
            double d=i*1.3;
            dc.DrawRoundedRectangle(Ink("05000000"),null,new Rect(-d,3-d,w+d+d,h+d+d),r+d,r+d);
        }
        if(!enabled)dc.DrawRoundedRectangle(Mix(126,(0,"F338383C"),(.5,"F51D1E21"),(1,"F42B2C31")),null,rect,r,r);
        else if(texture==null){
            dc.PushOpacity((InkTarget==null?.76:.66)-.32*Clamp(Clarity,0,1));
            dc.DrawRoundedRectangle(Ink("101115"),null,rect,r,r);
            dc.Pop();
        }
    }
    internal void Highlights(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<10||h<10)return;
        double r=Min(radius,Min(w,h)*.5);
        var rect=new Rect(.8,.8,w-1.6,h-1.6);
        double clear=Clamp(Clarity,0,1);
        if(outline!=null){
            dc.PushOpacity((Light?.15:.1)+(1-clear)*.32);
            dc.DrawGeometry(Light?Brushes.White:Ink("08090C"),null,outline);
            dc.Pop();
            dc.DrawGeometry(Mix(102,(0,"12FFFFFF"),(.4,"01FFFFFF"),(1,"10FFFFFF")),new Pen(Ink("24FFFFFF"),4.1),outline);
            dc.DrawGeometry(Glow(sheen*.78+.11,-.26,.62,(0,"21FFFFFF"),(1,"00FFFFFF")),new Pen(Crystal.Rim(),1.7),outline);
            return;
        }
        // Transparent, colour-neutral centre. Only the backing supplies hue.
        if(texture!=null){
            dc.PushOpacity(Light?.18+(1-clear)*.38:(InkTarget==null?.25:.09)+(1-clear)*.32);
            dc.DrawRoundedRectangle(Light?Brushes.White:Ink("08090C"),null,rect,r,r);
            dc.Pop();
        }
        dc.DrawRoundedRectangle(Mix(110,(0,"11FFFFFF"),(.32,"01FFFFFF"),(.77,"01000000"),(1,"0DFFFFFF")),null,rect,r,r);
        dc.DrawRoundedRectangle(Glow(sheen*.78+.11,-.26,.62,(0,"24FFFFFF"),(.64,"04FFFFFF"),(1,"00FFFFFF")),null,rect,r,r);
        // The bevel has an outer glint, an inner dark caustic and a second thin highlight.
        double angle=57+(sheen-.5)*34;
        dc.DrawRoundedRectangle(null,new Pen(Mix(angle,(0,"F4FFFFFF"),(.17,"66FFFFFF"),(.43,"16FFFFFF"),(.72,"31FFFFFF"),(1,"EBFFFFFF")),1.34),rect,r,r);
        rect.Inflate(-1.35,-1.35);
        dc.DrawRoundedRectangle(null,new Pen(Mix(100,(0,"38FFFFFF"),(.37,"1A000000"),(.79,"31000000"),(1,"44FFFFFF")),2.3),rect,r-1.35,r-1.35);
        rect.Inflate(-1.5,-1.5);
        dc.DrawRoundedRectangle(null,new Pen(Mix(angle+19,(0,"96FFFFFF"),(.25,"0AFFFFFF"),(.66,"06FFFFFF"),(1,"81FFFFFF")),.95),rect,r-2.85,r-2.85);
        rect.Inflate(-1.5,-1.5);
        dc.DrawRoundedRectangle(null,new Pen(Glow(sheen,-.06,.32,(0,"9CFFFFFF"),(.47,"27FFFFFF"),(1,"00FFFFFF")),1.55),rect,r-4.35,r-4.35);
    }
}

internal sealed class Lens
{
    private int[] output=[],tmp=[],blur=[],map=[],last=[];
    private int width,height;
    private double corner;
    double lastClarity=-1;
    internal bool Presented => output.Length>0;
    internal unsafe (int[] pixels,bool changed,bool first) Render(int x,int y,int w,int h,double r,Func<int,int,int,int,int[]>? source,bool adaptive=false)
    {
        double clarity=Clamp(LiquidGlass.Clarity,0,1);
        bool first=width!=w||height!=h||Abs(r-corner)>.5;
        bool adjust=Abs(clarity-lastClarity)>.003;
        lastClarity=clarity;
        int n=w*h;
        if(first)
        {
            width=w;height=h;corner=r;
            output=new int[n];map=new int[n];last=new int[n];
            blur=new int[n];tmp=new int[n];
            double cx=w*.5,cy=h*.5,meniscus=Min(24,r*.78);
            for(int j=0,k=0;j<h;j++)for(int i=0;i<w;i++,k++)
            {
                double dx=Max(0,Abs(i+.5-cx)-cx+r),dy=Max(0,Abs(j+.5-cy)-cy+r);
                double l=Sqrt(dx*dx+dy*dy);
                double t=Clamp(1-(r-l)/meniscus,0,1);
                // Snell-like inward bend at grazing angles, shallow magnification at the center.
                double shift=(1-Sqrt(Max(.01,1-t*t)))*meniscus*1.58;
                double nx=dx/Max(1,l)*Sign(i+.5-cx),ny=dy/Max(1,l)*Sign(j+.5-cy);
                int u=Clamp((int)Round(i-shift*nx+(cx-i)*.014),0,w-1);
                int v=Clamp((int)Round(j-shift*ny+(cy-j)*.014),0,h-1);
                map[k]=v*w+u | ((int)(t*t*244)<<23);
            }
        }
        bool changed=first||adjust;
        if(source!=null)
        {
            var src=source(x,y,w,h);
            changed|=!src.AsSpan().SequenceEqual(last);
            src.CopyTo(last,0);
        }
        else
        {
            using var raw=new System.Drawing.Bitmap(w,h,PixelFormat.Format32bppRgb);
            using(var g=System.Drawing.Graphics.FromImage(raw))
                g.CopyFromScreen(x,y,0,0,raw.Size,System.Drawing.CopyPixelOperation.SourceCopy);
            var b=raw.LockBits(new System.Drawing.Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                var src=new ReadOnlySpan<int>((void*)b.Scan0,n);
                changed|=!src.SequenceEqual(last);
                src.CopyTo(last);
            }
            finally{raw.UnlockBits(b);}
        }
        if(!changed)return(output,false,first);
        int radius=Clamp((int)Math.Round(r*(.35-.27*clarity)),1,14);
        Smooth(last,tmp,w,h,radius);Smooth(tmp,blur,h,w,radius);
        if(clarity<.60){Smooth(blur,tmp,w,h,radius);Smooth(tmp,blur,h,w,radius);}
        int clearMix=(int)(clarity*clarity*66);
        for(int i=0;i<n;++i)
        {
            int m=map[i],idx=m&0x7fffff,a=m>>23;
            int pixel=blur[idx];
            int raw=last[idx];
            int left=a<36?raw:last[Max(0,idx-1)],right=a<36?raw:last[Min(n-1,idx+1)];
            a+=((248-a)*clearMix)>>8;
            int blend=256-a;
            int red=(((pixel>>16)&255)*blend+((left>>16)&255)*a)>>8;
            int green=(((pixel>>8)&255)*blend+((raw>>8)&255)*a)>>8;
            int blue=((pixel&255)*blend+(right&255)*a)>>8;
            int luma=(red*3+green*6+blue)/10;
            // Darken very bright backdrops locally so white labels survive a white window.
            int exposure=adaptive?256:256-Math.Max(0,luma-77)*148/178;
            int Channel(int v)=>Clamp(((v*5-luma)*exposure)>>10,0,255);
            output[i]=(Channel(red)<<16)|(Channel(green)<<8)|Channel(blue);
        }
        return(output,true,first);
    }
    // Sliding box filter, transposing between passes for cache locality.
    static void Smooth(int[] src,int[] dst,int w,int h,int radius)
    {
        int count=radius*2+1;
        for(int y=0;y<h;y++)
        {
            int r=0,g=0,b=0,start=y*w;
            for(int i=-radius;i<=radius;i++)
            {
                int p=src[start+Clamp(i,0,w-1)];
                r+=(p>>16)&255;g+=(p>>8)&255;b+=p&255;
            }
            for(int i=0;i<w;i++)
            {
                dst[i*h+y]=((r/count)<<16)|((g/count)<<8)|(b/count);
                int a=src[start+Max(0,i-radius)],z=src[start+Min(w-1,i+radius+1)];
                r+=((z>>16)&255)-((a>>16)&255);
                g+=((z>>8)&255)-((a>>8)&255);b+=(z&255)-(a&255);
            }
        }
    }
}
