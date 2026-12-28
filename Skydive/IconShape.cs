using System.Windows;
using System.Windows.Media;
using Bitmap=System.Drawing.Bitmap;
namespace Skydive;

// Compare only the small visible faces of real, enabled controls. Reject ties and low contrast.
internal static class IconShape
{
    internal sealed record Stencil(string Key,string Path,double Stroke=1.95);
    internal static readonly Stencil[] Library=[
        new("search","M16 9 A7 7 0 1 1 2 9 A7 7 0 1 1 16 9 M14 14 L21 21"),
        new("search","M18 10 A8 8 0 1 1 2 10 A8 8 0 1 1 18 10 M16 16 L22 22",2.5),
        new("close","M4 4 L20 20 M4 20 L20 4"),
        new("plus","M12 3 V21 M3 12 H21"),
        new("check","M2 12 L9 19 L22 5",2.4),
        new("play","M5 2 L22 12 L5 22 Z",0),
        new("play","M5 2 L22 12 L5 22 Z"),
        new("pause","M5 3 H10 V21 H5 Z M14 3 H19 V21 H14 Z",0),
        new("pause","M5 3 H9 V21 H5 Z M15 3 H19 V21 H15 Z",0),
        new("nexttrack","M3 3 L17 12 L3 21 Z M18 3 H21 V21 H18 Z",0),
        new("prevtrack","M21 3 L7 12 L21 21 Z M3 3 H6 V21 H3 Z",0),
        new("more","M6 12 A2 2 0 1 1 2 12 A2 2 0 1 1 6 12 M14 12 A2 2 0 1 1 10 12 A2 2 0 1 1 14 12 M22 12 A2 2 0 1 1 18 12 A2 2 0 1 1 22 12",0),
        new("more","M12 6 A2 2 0 1 1 12 2 A2 2 0 1 1 12 6 M12 14 A2 2 0 1 1 12 10 A2 2 0 1 1 12 14 M12 22 A2 2 0 1 1 12 18 A2 2 0 1 1 12 22",0),
        new("menu","M3 5 H21 M3 12 H21 M3 19 H21"),
        new("back","M15 4 L7 12 L15 20"),
        new("back","M11 4 L3 12 L11 20 M3 12 H21"),
        new("forward","M9 4 L17 12 L9 20"),
        new("forward","M13 4 L21 12 L13 20 M21 12 H3"),
        new("send","M2 2 L23 12 L2 22 L2 14 L17 12 L2 10 Z",0),
        new("send","M2 2 L22 12 L2 22 L6 12 Z M6 12 H22"),
        new("send","M1 10 L23 1 L17 23 L10 15 L17 7 L8 13 Z",0),
        new("send","M2 10 L22 2 L15 22 L10 13 Z M10 13 L22 2"),
        new("bookmark","M5 3 H19 V22 L12 17 L5 22 Z"),
        new("bookmark","M5 3 H19 V22 L12 17 L5 22 Z",0),
        new("download","M12 2 V15 M6 10 L12 16 L18 10 M3 15 V21 H21 V15"),
        new("download","M12 2 V15 M6 10 L12 16 L18 10 M3 21 H21"),
        new("upload","M12 16 V2 M6 8 L12 2 L18 8 M3 15 V21 H21 V15"),
        new("reload","M21 10 A9 9 0 1 0 20 17 M21 4 V10 H15"),
        new("reload","M3 9 A9 9 0 0 1 20 8 L20 3 M20 8 H15 M21 15 A9 9 0 0 1 4 16 V21 M4 16 H9"),
        new("filter","M2 3 H22 L14 13 V19 L10 21 V13 Z"),
        new("favorite","M12 21 L3 12 C-3 4 7 -1 12 6 C17 -1 27 4 21 12 Z"),
        new("favorite","M12 21 L3 12 C-3 4 7 -1 12 6 C17 -1 27 4 21 12 Z",0),
        new("favorite","M12 2 L15 8.5 L22 9.5 L17 14.5 L18 22 L12 18.5 L6 22 L7 14.5 L2 9.5 L9 8.5 Z"),
        new("favorite","M12 2 L15 8.5 L22 9.5 L17 14.5 L18 22 L12 18.5 L6 22 L7 14.5 L2 9.5 L9 8.5 Z",0),
        new("fullscreen","M3 9 V3 H9 M15 3 H21 V9 M3 15 V21 H9 M15 21 H21 V15"),
        new("home","M2 11 L12 2 L22 11 M5 9 V21 H10 V15 H14 V21 H19 V9"),
        new("mic","M9 5 A3 3 0 0 1 15 5 V12 A3 3 0 0 1 9 12 Z M5 11 A7 7 0 0 0 19 11 M12 18 V22 M9 22 H15"),
        new("mic","M8 5 A4 4 0 0 1 16 5 V12 A4 4 0 0 1 8 12 Z M5 11 A7 7 0 0 0 19 11 M12 18 V22"),
        new("attach","M21 10 L11 20 C4 26 -2 17 4 11 L13 2 C18 -2 24 4 19 9 L10 18 C7 21 4 17 7 14 L16 5",1.65),
        new("profile","M17 7 A5 5 0 1 1 7 7 A5 5 0 1 1 17 7 M3 22 C3 12 21 12 21 22"),
        new("settings","M10 2 H14 L15 5 L18 6 L21 6 L23 10 L20 12 L20 14 L22 17 L19 20 L16 19 L14 20 L13 23 H9 L8 20 L5 19 L3 20 L1 16 L4 14 V11 L1 9 L3 5 L6 6 L9 5 Z M16 12 A4 4 0 1 1 8 12 A4 4 0 1 1 16 12",1.6),
        new("copy","M9 8 H21 V21 H9 Z M5 16 H3 V3 H16 V5"),
        new("image","M2 4 H22 V20 H2 Z M3 18 L9 11 L13 15 L17 10 L22 16 M7 8 H8"),
        new("edit","M3 16 L16 3 L21 8 L8 21 L2 22 Z M14 5 L19 10"),
        new("camera","M2 7 H7 L9 4 H15 L17 7 H22 V20 H2 Z M16 13 A4 4 0 1 1 8 13 A4 4 0 1 1 16 13")
    ];
    const int Size=22;
    sealed record Mask(float Aspect,int[] On,byte[] Distances);
    static readonly Lazy<(string Key,Mask Shape)[]> References=new(()=>Library.Select(s=>(s.Key,Make(s))).ToArray());
    static Mask Make(Stencil s)
    {
        var g=Geometry.Parse(s.Path);
        if(s.Stroke>0)g=g.GetWidenedPathGeometry(new Pen(Brushes.White,s.Stroke){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round});
        var origin=g.Bounds;
        return Normalize(origin.Width,origin.Height,(x,y)=>g.FillContains(new Point(origin.Left+x*origin.Width,origin.Top+y*origin.Height)));
    }
    static Mask Normalize(double w,double h,Func<double,double,bool> pixel)
    {
        var on=new List<int>();var distances=new byte[Size*Size];Array.Fill(distances,(byte)4);
        for(int y=0;y<Size;y++)for(int x=0;x<Size;x++){
            if(!pixel((x+.5)/Size,(y+.5)/Size))continue;
            on.Add(y*Size+x);
            for(int j=Math.Max(0,y-3);j<=Math.Min(y+3,Size-1);j++)
            for(int i=Math.Max(0,x-3);i<=Math.Min(x+3,Size-1);i++){
                int d=(int)Math.Round(Math.Sqrt((j-y)*(j-y)+(i-x)*(i-x)));
                if(d<distances[j*Size+i])distances[j*Size+i]=(byte)d;
            }
        }
        return new((float)(w/h),on.ToArray(),distances);
    }
    static Mask? Extract(Bitmap bitmap)
    {
        int w=bitmap.Width,h=bitmap.Height;
        if(w<12||h<12||w>180||h>180)return null;
        int pad=Math.Max(1,Math.Min(w,h)/9),stride=w-2*pad;
        int[] pixels=new int[stride*(h-2*pad)];int n=0;
        var hist=new Dictionary<int,int>();
        for(int y=pad;y<h-pad;y++)for(int x=pad;x<w-pad;x++){
            int rgb=bitmap.GetPixel(x,y).ToArgb();
            pixels[n++]=rgb;
            int k=rgb&0xf0f0f0;hist[k]=hist.GetValueOrDefault(k)+1;
        }
        var dominant=hist.MaxBy(p=>p.Value);
        if(dominant.Value<n*.19)return null;
        int background=dominant.Key+0x080808;
        int peak=0;
        for(int i=0;i<n;i++){
            int p=pixels[i];
            int delta=Math.Max(Math.Abs((p&255)-(background&255)),Math.Max(Math.Abs(((p>>8)&255)-((background>>8)&255)),Math.Abs(((p>>16)&255)-(background>>16))));
            pixels[i]=delta;peak=Math.Max(peak,delta);
        }
        if(peak<38)return null;
        int threshold=Math.Max(27,(int)(peak*.48)),left=stride,top=h,right=0,bottom=0,count=0;
        for(int i=0;i<n;i++){
            int x=i%stride,y=i/stride;
            if(pixels[i]<threshold)continue;
            double dx=(x+.5-stride/2d)/stride,dy=(y+.5-(h-pad*2)/2d)/(h-pad*2);
            if(dx*dx+dy*dy>.352){pixels[i]=0;continue;}
            count++;left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
        }
        int width=right-left+1,height=bottom-top+1;
        if(count<9||width<3||height<3||Math.Max(width,height)<8||count>n*.65)return null;
        if(Math.Abs((left+right+1d)/stride-1)>.38||Math.Abs((top+bottom+1d)/(h-2*pad)-1)>.38)return null;
        return Normalize(width,height,(x,y)=>pixels[(top+(int)(y*height))*stride+left+(int)(x*width)]>=threshold);
    }
    static double Cost(Mask a,Mask b)
    {
        int sum=0;
        foreach(int i in a.On)sum+=b.Distances[i];
        foreach(int i in b.On)sum+=a.Distances[i];
        return (double)sum/Math.Max(1,a.On.Length+b.On.Length)+
            .62*Math.Min(2,Math.Abs(Math.Log(a.Aspect/b.Aspect)))+
            .18*Math.Abs(Math.Log((a.On.Length+1d)/(b.On.Length+1)));
    }
    internal static (string? Key,double Cost,double Gap) Identify(Bitmap icon)
    {
        var sample=Extract(icon);
        if(sample==null||sample.On.Length<20)return(null,10,0);
        var best=References.Value.Select(x=>(x.Key,Cost:Cost(x.Shape,sample))).GroupBy(x=>x.Key)
            .Select(g=>g.MinBy(x=>x.Cost)).OrderBy(x=>x.Cost).Take(2).ToArray();
        double gap=best[1].Cost-best[0].Cost;
        if(best[0].Key is "play" or "send"&&best[1].Key is "play" or "send"&&best[0].Cost<.3&&gap<.16){
            // A solid play triangle has an uninterrupted spine. A send plane has a notch.
            bool spine=Enumerable.Range(5,12).All(y=>sample.Distances[y*Size+2]==0);
            bool filled=sample.Distances[11*Size+8]==0&&sample.Distances[11*Size+14]==0;
            if(spine&&filled)return ("play",best[0].Cost,gap);
        }
        return(best[0].Cost<=.68&&gap>=.135?best[0].Key:null,best[0].Cost,gap);
    }
}

internal sealed partial class Agent
{
    internal static async Task<Hit?> PictureButton(ScreenFeed camera,Target w,string target,IEnumerable<Hit> all,CancellationToken ct)
    {
        var need=IconSemantics.Resolve(target);
        if(need==null||Win.GetForegroundWindow()!=w.Hwnd)return null;
        var buttons=all.Where(h=>IsButton(h)&&h.Window.Hwnd==w.Hwnd&&!h.Risk&&h.Area.Width is >=14 and <=150&&h.Area.Height is >=14 and <=150&&
            h.Area.Width/h.Area.Height is >.55 and <1.82&&camera.Desktop.Contains(h.Area)&&Win.Exposed(w,h.Spot)&&
            IconSemantics.FromControl(h)==null&&(string.IsNullOrEmpty(h.Name)||h.Name.Length<=2||Regex.IsMatch(h.Name,"^(icon|кнопка|button|svg)$",Language.I)))
            .Take(65).ToArray();
        if(buttons.Length is 0 or >64)return null;
        var hits=await Task.Run(()=>{
            var matches=new List<Hit>();
            foreach(var button in buttons){
                ct.ThrowIfCancellationRequested();
                using var crop=camera.Crop(button.Area);
                var shape=IconShape.Identify(crop);
                if(shape.Key==need.Key)matches.Add(button with{VisualIcon=need.Key});
            }
            return matches;
        },ct);
        return Unique(hits);
    }
    async Task RecheckPicture(Hit hit,CancellationToken ct)
    {
        if(hit.VisualIcon.Length==0)return;
        if(Eyes==null||!hit.Window.Alive||Win.GetForegroundWindow()!=hit.Window.Hwnd||!Win.Exposed(hit.Window,hit.Spot))throw new InvalidOperationException("Кнопка больше не видна.");
        using var sample=Eyes.Crop(hit.Area);
        if((await Task.Run(()=>IconShape.Identify(sample),ct)).Key!=hit.VisualIcon)
            throw new InvalidOperationException("Значок изменился. Остановился до клика.");
    }
}
