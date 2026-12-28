using System.Windows.Automation;
using System.Windows;
using D=System.Drawing;
using System.Drawing.Imaging;
namespace Skydive;
internal static class InkPlan
{
    // Approximate arcs to within a single pixel and avoid redundant pointer samples on straight segments.
    internal static Point[] Simplified(Point[] path)
    {
        List<Point> output=[path[0]];
        void Segment(int i,int j)
        {
            var v=path[j]-path[i];var max=1.1;var split=-1;
            for(int k=i+1;k<j;k++){
                var rel=path[k]-path[i];
                double distance=(rel-v*Math.Clamp(Vector.Multiply(v,rel)/Math.Max(v.LengthSquared,1),0,1)).Length;
                if(distance>max){split=k;max=distance;}
            }
            if(split<0){output.Add(path[j]);return;}
            Segment(i,split);Segment(split,j);
        }
        Segment(0,path.Length-1);return output.ToArray();
    }
    internal static (int width,int height,List<Point[]> lines) Make(string original,string output,bool sketch)
    {
        using var img=new D.Bitmap(original);
        double scale=Math.Min(1,Math.Min(800d/img.Width,720d/img.Height));
        int w=(int)(img.Width*scale),h=(int)(img.Height*scale);
        using var paper=new D.Bitmap(w,h,PixelFormat.Format24bppRgb);
        using(var g=D.Graphics.FromImage(paper))
        {
            g.InterpolationMode=D.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(img,new D.Rectangle(0,0,w,h));
        }
        var gray=new int[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            var c=paper.GetPixel(x,y);gray[y*w+x]=(c.R*3+c.G*6+c.B)/10;
        }
        var edge=new int[w*h];
        int[] around=[-w,-w+1,1,w+1,w,w-1,-1,-w-1];
        var strength=new int[w*h];
        var normal=new int[w*h];
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)
        {
            int k=y*w+x;
            int dx=gray[k-w+1]+2*gray[k+1]+gray[k+w+1]-gray[k-w-1]-2*gray[k-1]-gray[k+w-1];
            int dy=gray[k+w-1]+2*gray[k+w]+gray[k+w+1]-gray[k-w-1]-2*gray[k-w]-gray[k-w+1];
            int ax=Math.Abs(dx),ay=Math.Abs(dy);
            strength[k]=dx*dx+dy*dy;
            normal[k]=ax*5<ay*2?w:ay*5<ax*2?1:dx*dy>=0?w+1:w-1;
        }
        for(int y=3;y<h-3;y++)for(int x=3;x<w-3;x++)
        {
            int k=y*w+x,d=normal[k],power=strength[k];
            if(power<(sketch?17000:45000)||Math.Min(gray[k-d],gray[k+d])>(sketch?190:90))continue;
            if(power>strength[k-d]&&power>=strength[k+d])edge[k]=Math.Min(255,(int)Math.Sqrt(power)/2);
        }
        var paths=new List<(double score,Point[] pts)>();
        for(int k=0;k<edge.Length;k++)if(edge[k]>0)
        {
            List<int> line=[k];int energy=edge[k];edge[k]=0;
            for(int side=0;side<2;side++)
            {
                if(side>0)line.Reverse();
                int at=k,dx=0,dy=0;
                for(int n=0;n<1150;n++)
                {
                    int best=0,bestValue=0;
                    for(int step=1;step<=2;step++)
                    {
                        foreach(var d in around)
                        {
                            int next=at+step*d;if(edge[next]==0)continue;
                            int value=edge[next]/5+(dx*(next%w-at%w)+dy*(next/w-at/w))*22+50;
                            if(value>bestValue){bestValue=value;best=next;}
                        }
                        if(best>0)break;
                    }
                    if(best==0)break;
                    dx=Math.Sign(best%w-at%w);dy=Math.Sign(best/w-at/w);
                    energy+=edge[best];edge[best]=0;line.Add(best);at=best;
                }
            }
            if(line.Count<7)continue;
            var pts=line.Select(t=>new Point(t%w+.5,t/w+.5)).ToArray();
            if((pts[^1]-pts[0]).Length<5&&pts.Length<15)continue;
            double near=1.35-Math.Abs(pts[0].Y/h-.5)*.8-Math.Abs(pts[0].X/w-.5)*.8;
            paths.Add((energy*near,Simplified(pts)));
        }
        var lines=paths.OrderByDescending(t=>t.score).Take(sketch?250:70).OrderBy(t=>t.pts[0].Y/75).Select(t=>t.pts).ToList();
        if(sketch){using var g=D.Graphics.FromImage(paper);g.Clear(D.Color.White);}
        paper.Save(output,ImageFormat.Png);
        return (w,h,lines);
    }
}
internal sealed partial class Agent
{
    static Rect Board(Target w)
    {
        var root=AutomationElement.FromHandle(w.Hwnd);
        var canvas=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"image"));
        if(canvas==null||canvas.Current.IsOffscreen)return Rect.Empty;
        var rect=canvas.Current.BoundingRectangle;
        return rect.Width>=110&&rect.Height>=100&&rect.Top>w.Bounds.Top+80?rect:Rect.Empty;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    internal async Task<string> PaintDrawing(string source,bool sketch,CancellationToken ct,int limit=0)
    {
        var tag="Sky-"+Guid.NewGuid().ToString("N")[..8];
        var file=Path.Combine(Path.GetDirectoryName(source)!,tag+".png");
        var plan=await Task.Run(()=>InkPlan.Make(source,file,sketch),ct);
        if(plan.lines.Count==0)return "Не выделил контуры. Готовая иллюстрация сохранена.\n"+source;
        var modified=File.GetLastWriteTimeUtc(file);
        using var app=Process.Start(new ProcessStartInfo("mspaint.exe"){UseShellExecute=true,ArgumentList={file}});
        Target? window=null;
        if(!await WaitUntil(()=>(window=Win.Windows().FirstOrDefault(t=>t.Exe.Equals("mspaint",StringComparison.OrdinalIgnoreCase)&&t.Title.Contains(tag)))!=null,ct,9500))
            return "Не смог найти новое окно Paint. Иллюстрация сохранена.\n"+source;
        var w=window!;await Foreground(w,ct);await Task.Delay(470,ct);
        if(w.Bounds.Height<plan.height+190||w.Bounds.Width<plan.width+110){Win.ShowWindowAsync(w.Hwnd,3);await Task.Delay(480,ct);}
        var buttons=await Visible(w,ct);
        var pencil=buttons.FirstOrDefault(b=>b.Id=="PencilTool"||Regex.IsMatch(b.Name,@"^(карандаш|pencil)$",RI));
        var black=buttons.FirstOrDefault(b=>Regex.IsMatch(b.Name,@"^(ч[её]рный|black)$",RI));
        if(pencil==null)return "Открыл Paint, но карандаш недоступен. Цветная версия сохранена.\n"+source;
        await Click(pencil,false,ct);
        if(black!=null)await Click(black,false,ct);
        var board=await Ui(()=>Board(w),ct);
        if(board.IsEmpty||Math.Abs(board.Width/board.Height-(double)plan.width/plan.height)>.055||!w.Bounds.Contains(board))
            return "Холст Paint виден не полностью. Цветная версия сохранена.\n"+source;
        Point Convert(Point p)=>new(Math.Round(board.Left+p.X*board.Width/plan.width),Math.Round(board.Top+p.Y*board.Height/plan.height));
        var start=Win.Mouse;Point last=start;
        bool pressed=false,interrupted=false;
        int count=0,max=limit>0?Math.Min(limit,plan.lines.Count):plan.lines.Count;
        bool Available(Point p)=>Win.GetForegroundWindow()==w.Hwnd&&w.Alive&&Win.Title(w.Hwnd).Contains(tag)&&Win.Exposed(w,p)&&
            !Win.Down(2)&&!Win.Down(17)&&!Win.Down(18)&&!Win.Down(91)&&!Win.Down(27)&&(Win.Mouse-last).Length<5;
        int ox=GetSystemMetrics(76),oy=GetSystemMetrics(77),vw=GetSystemMetrics(78),vh=GetSystemMetrics(79);
        void Move(Point p)
        {
            ct.ThrowIfCancellationRequested();
            if(!Available(p))throw new OperationCanceledException();
            Win.Send(new Win.Input{MouseX=(int)((p.X-ox+.5)*65536/vw),MouseY=(int)((p.Y-oy+.5)*65536/vh),MouseFlags=0xE001});
            last=p;pointer.BrushAt(p);
        }
        Progress("Рисую в Paint · Esc для остановки");
        await Task.Delay(240,ct);last=Win.Mouse;
        try
        {
            foreach(var stroke in plan.lines.Take(max))
            {
                ct.ThrowIfCancellationRequested();
                if(count%10==0)
                {
                    Rect live=await Ui(()=>Board(w),ct);if(live!=board)throw new OperationCanceledException();
                    Progress($"Карандаш · {count+1} из {max}");
                }
                var from=Convert(stroke[0]);
                if(!Win.Exposed(w,from)||!board.Contains(from))continue;
                if(Win.Down(1))throw new OperationCanceledException();
                var prev=last;
                int steps=Math.Clamp((int)((prev-from).Length/95),1,6);
                for(int i=1;i<=steps;i++)
                {
                    var q=prev+(from-prev)*(i/(double)steps);
                    if(!Win.Exposed(w,q))continue;
                    Move(q);await Task.Delay(6,ct);
                }
                Move(from);await Task.Delay(10,ct);
                if(!Available(from))throw new OperationCanceledException();
                Win.Send(new Win.Input{MouseFlags=2});pressed=true;
                try{
                    await Task.Delay(6,ct);
                    foreach(var p in stroke.Skip(1))
                    {
                        var dest=Convert(p);
                        if(!board.Contains(dest))break;
                        Move(dest);
                        await Task.Delay(14,ct);
                    }
                }
                finally{Win.Send(new Win.Input{MouseFlags=4});pressed=false;}
                count++;
                await Task.Delay(12,ct);
            }
            if(count==0)return "Холст Paint перекрыт. Цветная версия сохранена.\n"+source;
            await Task.Delay(300,ct);
            if(!Available(last))throw new OperationCanceledException();
            Hotkey(w,17,83);
            bool saved=await WaitUntil(()=>File.GetLastWriteTimeUtc(file)>modified,ct,3200);
            pointer.Finish(true,"Нарисовал");
            return (saved?$"Нарисовал в Paint · штрихов {count}.\n{file}":"Штрихи в Paint. Сохранение не подтверждено.")+(sketch?"":"\nЦветная версия · "+source);
        }
        catch(OperationCanceledException){interrupted=true;pointer.Dismiss();throw;}
        finally
        {
            if(pressed)Win.Send(new Win.Input{MouseFlags=4});
            if(!interrupted&&(Win.Mouse-last).Length<4&&Win.GetForegroundWindow()==w.Hwnd)Win.SetCursorPos((int)start.X,(int)start.Y);
        }
    }
}
