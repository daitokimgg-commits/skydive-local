using D=System.Drawing;
using System.Windows;
namespace Skydive;

// Swatches are temporary paint samples in an otherwise empty white margin.
// The image itself is drawn exclusively by the actual pencil on the live canvas.
internal sealed class Tones
{
    internal record struct Patch(D.Color Color,int X,int Y);
    internal readonly List<Patch> Samples=new();
    internal readonly int Width,Height;
    public const int Border=11;
    internal Tones(D.Bitmap source,int w,int h,int limit=42)
    {
        Width=w;Height=h;
        int n=Math.Min(limit,(w-10)/6);
        if(n<4)return;
        var colors=Choose(source,n);
        for(int i=0;i<colors.Count;i++)Samples.Add(new(colors[i],5+i*6,h-6));
    }
    internal void Paint(D.Graphics g)
    {
        foreach(var s in Samples){
            using var brush=new D.SolidBrush(s.Color);
            g.FillRectangle(brush,s.X-2,s.Y-2,5,5);
        }
    }
    internal Point At(Rect board,double x,double y)=>new(Math.Floor(board.Left+(x+.5)*board.Width/Width),Math.Floor(board.Top+(y+.5)*board.Height/Height));
    internal List<ColorPlot.Swatch> Swatches(Rect board)=>Samples.Select(t=>new ColorPlot.Swatch(t.Color,At(board,t.X,t.Y))).ToList();

    sealed record Cell(int Amount,int R,int G,int B);
    sealed class Bin
    {
        public Cell[] Items;
        public long Score;
        public D.Color Mean;
        public Bin(Cell[] items)
        {
            Items=items;
            int n=items.Sum(p=>p.Amount);
            int r=(int)Math.Round(items.Sum(p=>(long)p.R*p.Amount)/(double)n),g=(int)Math.Round(items.Sum(p=>(long)p.G*p.Amount)/(double)n),b=(int)Math.Round(items.Sum(p=>(long)p.B*p.Amount)/(double)n);
            Mean=D.Color.FromArgb(r,g,b);
            long vr=0,vg=0,vb=0;
            foreach(var c in items){vr+=(long)c.Amount*(c.R-r)*(c.R-r);vg+=(long)c.Amount*(c.G-g)*(c.G-g);vb+=(long)c.Amount*(c.B-b)*(c.B-b);}
            Score=(long)((vr*3+vg*4+vb*2)/Math.Sqrt(n));
            if(Score==0||items.Length<2)return;
            Func<Cell,int> channel=vr*3>=vg*4&&vr*3>=vb*2?p=>p.R:vg*4>=vb*2?p=>p.G:p=>p.B;
            Array.Sort(Items,(a,b)=>channel(a).CompareTo(channel(b)));
            int split=1,remaining=n;
            for(;split<Items.Length-1;split++){
                remaining-=Items[split-1].Amount;
                if(remaining<=n/2&&channel(Items[split-1])!=channel(Items[split]))break;
            }
            Cut=split;
        }
        public int Cut;
    }
    internal static List<D.Color> Choose(D.Bitmap src,int n)
    {
        var hist=new Dictionary<int,(int Count,int R,int G,int B)>();
        int step=Math.Max(1,Math.Max(src.Width,src.Height)/420);
        for(int y=0;y<src.Height;y+=step)for(int x=0;x<src.Width;x+=step){
            var v=src.GetPixel(x,y);
            if(v.A<16||v.R>248&&v.G>248&&v.B>248)continue;
            int key=(v.R>>3)<<10|(v.G>>3)<<5|(v.B>>3);
            var p=hist.GetValueOrDefault(key);
            hist[key]=(p.Count+1,p.R+v.R,p.G+v.G,p.B+v.B);
        }
        if(hist.Count==0)return [];
        List<Bin> bins=[new(hist.Values.Select(p=>new Cell(p.Count,p.R/p.Count,p.G/p.Count,p.B/p.Count)).ToArray())];
        while(bins.Count<n){
            var b=bins.MaxBy(b=>b.Score)!;
            if(b.Score==0||b.Cut==0)break;
            bins.Remove(b);bins.Add(new(b.Items[..b.Cut]));bins.Add(new(b.Items[b.Cut..]));
        }
        return bins.Select(b=>b.Mean).Distinct().ToList();
    }
}
