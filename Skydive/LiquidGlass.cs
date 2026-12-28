using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    private readonly Lens lens=new();
    private readonly Border glassImage=new(){IsHitTestVisible=false};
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
    public bool Midnight {get;set;}
    public double Corner { get=>radius; set{radius=value; InvalidateVisual();} }
    public bool ActiveGlass { get=>enabled; set{if(enabled==value)return;enabled=value;Reset();} }
    internal bool Live =>texture!=null;
    internal Func<int,int,int,int,int[]>? TestSource {get;set;}
    internal Action? Sampled;
    public LiquidGlass()
    {
        clip.Children.Add(glassImage);Children.Add(clip);Children.Add(finish=new GlassFinish(this));
        if((RenderCapability.Tier>>16)>0&&RenderCapability.IsPixelShaderVersionSupported(2,0)){
            try{glassImage.Effect=effect=new GlassEffect();}
            catch(Exception e){effect=null;Paths.Log("glass-effect",e);}
        }
        timer.Interval=TimeSpan.FromMilliseconds(138);
        timer.Tick+=(_,_)=>Sample();
        Loaded+=(_,_)=>Reset();
        Unloaded+=(_,_)=>timer.Stop();
        IsVisibleChanged+=(_,_)=>Reset();
        SizeChanged+=(_,_)=>{generation++;finish.InvalidateVisual();InvalidateVisual();Schedule();};
        MouseMove+=(_,e)=>
        {
            if(ActualWidth<=0)return;
            var at=e.GetPosition(this);
            double f=Clamp(at.X/ActualWidth,0,1);
            if(Abs(sheen-f)>.025){sheen=f;finish.InvalidateVisual();}
        };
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
        texture=null;glassImage.Background=null;previous=[];finish.InvalidateVisual();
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
        if(w<20||h<18||w>6144||h>4096)return;
        var fast=Environment.TickCount64<busyUntil;
        if(Motion.Opening(this)&&texture!=null){timer.Interval=TimeSpan.FromMilliseconds(85);return;}
        if(host==0)host=(PresentationSource.FromVisual(this) as HwndSource)?.Handle??0;
        if(host==0)return;
        timer.Interval=TimeSpan.FromMilliseconds(Calm?325:fast?29:stable>10?315:stable>4?160:w*h>110000?94:67);
        var gen=generation;
        if(Math.Abs(claritySeen-Clarity)>.001){claritySeen=Clarity;finish.InvalidateVisual();}
        double r=Min(radius*dpi.DpiScaleX, Min(w,h)*.5);
        var src=TestSource??Backdrop.Provider(host,TestBackdrop);
        sampling=true;
        try
        {
            var clock=Stopwatch.StartNew();
            bool gpu=effect!=null;
            var frame=await Task.Run(()=>
            {
                if(!gpu)return lens.Render((int)origin.X,(int)origin.Y,w,h,r,src);
                var pixels=src((int)origin.X,(int)origin.Y,w,h);
                bool fresh=!pixels.AsSpan().SequenceEqual(previous);
                return (pixels:pixels,changed:fresh,first:false);
            });
            LastFrameUs=clock.ElapsedTicks*1000000/Stopwatch.Frequency;
            if(gen!=generation || !IsVisible || !enabled)return;
            bool create=texture==null || texture.PixelWidth!=w||texture.PixelHeight!=h;
            if(gpu)previous=frame.pixels;
            if(create){
                texture=new WriteableBitmap(w,h,96,96,PixelFormats.Bgr32,null);
                glassImage.Background=new ImageBrush(texture){Stretch=Stretch.Fill};
                double round=Min(radius,Min(ActualWidth,ActualHeight)*.5);
                clip.Clip=new RectangleGeometry(new Rect(.8,.8,ActualWidth-1.6,ActualHeight-1.6),round,round);
                finish.InvalidateVisual();
            }
            effect?.Update(ActualWidth,ActualHeight,radius,Clarity);
            if(frame.changed || create)
                texture!.WritePixels(new Int32Rect(0,0,w,h),frame.pixels,w*4,0);
            stable=frame.changed||create?0:Math.Min(40,stable+1);
            if(!create && !frame.changed)return;
            if(create)InvalidateVisual();
            Sampled?.Invoke();
        }
        catch(Exception ex){if(ex is not TaskCanceledException)Paths.Log("glass",ex);timer.Interval=TimeSpan.FromSeconds(1);}
        finally{sampling=false;}
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<10||h<10)return;
        double r=Min(radius,Min(w,h)*.5);
        var rect=new Rect(.8,.8,w-1.6,h-1.6);
        for(int i=6;i>0;i--)
        {
            double d=i*1.3;
            dc.DrawRoundedRectangle(Ink("09020A23"),null,new Rect(-d,3-d,w+d+d,h+d+d),r+d,r+d);
        }
        if(texture==null)dc.DrawRoundedRectangle(Mix(120,(0,"E247638C"),(.53,"EB253753"),(1,"EA503978")),null,rect,r,r);
    }
    internal void Highlights(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<10||h<10)return;
        double r=Min(radius,Min(w,h)*.5);
        var rect=new Rect(.8,.8,w-1.6,h-1.6);
        double clear=Clamp(Clarity,0,1);
        if(texture!=null)dc.PushOpacity(.95-.69*clear);
        var wash=texture==null?Mix(90,(0,"3E274267"),(1,"89121A36")):
            Mix(83,(0,"554A6486"),(.38,"8E102443"),(.84,"9C0F1636"),(1,"92212C48"));
        dc.DrawRoundedRectangle(wash,null,rect,r,r);
        if(texture!=null)dc.Pop();
        dc.DrawRoundedRectangle(Mix(135,(0,"5AF5FFFF"),(.19,"0CDFFBFF"),(.51,"00FFFFFF"),(.81,"085E95FF"),(1,"258975FF")),null,rect,r,r);
        if(w>640&&h>350){
            dc.DrawRoundedRectangle(Glow(.12,.06,.86,(0,"6B2A88BB"),(.55,"2C17376A"),(1,"07142049")),null,rect,r,r);
            dc.DrawRoundedRectangle(Glow(.90,.73,.60,(0,"664D34A9"),(.49,"36584197"),(1,"00142049")),null,rect,r,r);
        }
        dc.DrawRoundedRectangle(Glow(sheen*.7+.1,-.28,.86,(0,"44FFFFFF"),(.55,"08FFFFFF"),(1,"00FFFFFF")),null,rect,r,r);
        if(Midnight){
            // Preserve the clear curved rim, keep letters readable over bright moving windows.
            dc.PushOpacity(.97-.32*clear);
            dc.DrawRoundedRectangle(Mix(102,(0,"E31A2845"),(.28,"F0040D20"),(.72,"F5040C1C"),(1,"C61B2350")),null,rect,r,r);
            dc.Pop();
        }
        dc.DrawRoundedRectangle(null,new Pen(Mix((sheen-.5)*18+60,(0,"FFFFFFFF"),(.23,"69F8FAFF"),(.43,"15FFFFFF"),(.64,"55BDE6FF"),(.86,"42D2DEFF"),(1,"EDFFFFFF")),1.55),rect,r,r);
        rect.Inflate(-1.6,-1.6);
        dc.DrawRoundedRectangle(null,new Pen(Mix(109,(0,"7DF5FFFF"),(.23,"10FFFFFF"),(.8,"0CFFFFFF"),(1,"97BFEAFF")),1.2),rect,r-1.6,r-1.6);
        rect.Inflate(-1.9,-1.9);
        dc.DrawRoundedRectangle(null,new Pen(Mix(90,(0,"2DFFFFFF"),(.18,"08FFFFFF"),(.75,"09FFFFFF"),(1,"364D6499")),2.7),rect,r-3.5,r-3.5);
    }
}

internal sealed class Lens
{
    private int[] output=[],tmp=[],blur=[],map=[],last=[];
    private int width,height;
    private double corner;
    double lastClarity=-1;
    internal bool Presented => output.Length>0;
    internal unsafe (int[] pixels,bool changed,bool first) Render(int x,int y,int w,int h,double r,Func<int,int,int,int,int[]>? source)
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
            double cx=w*.5,cy=h*.5,meniscus=Min(29,r*.76);
            for(int j=0,k=0;j<h;j++)for(int i=0;i<w;i++,k++)
            {
                double dx=Max(0,Abs(i+.5-cx)-cx+r),dy=Max(0,Abs(j+.5-cy)-cy+r);
                double l=Sqrt(dx*dx+dy*dy);
                double t=Clamp(1-(r-l)/meniscus,0,1);
                // Snell-like inward bend at grazing angles, shallow magnification at the center.
                double shift=(1-Sqrt(Max(.01,1-t*t)))*meniscus*1.58;
                double nx=dx/Max(1,l)*Sign(i+.5-cx),ny=dy/Max(1,l)*Sign(j+.5-cy);
                int u=Clamp((int)Round(i-shift*nx+(cx-i)*.024),0,w-1);
                int v=Clamp((int)Round(j-shift*ny+(cy-j)*.024),0,h-1);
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
        int radius=Clamp((int)Math.Round(r*(.26-.209*clarity)),1,14);
        Smooth(last,tmp,w,h,radius);Smooth(tmp,blur,h,w,radius);
        if(clarity<.60){Smooth(blur,tmp,w,h,radius);Smooth(tmp,blur,h,w,radius);}
        int clearMix=(int)(clarity*164);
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
            int exposure=256-Math.Max(0,luma-77)*148/178;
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
