using System.Windows;
namespace Skydive;

internal sealed partial class Agent
{
    // One bounded scan of a downsampled playfield. No frames are retained between ticks.
    internal static unsafe Point? FindBall(System.Drawing.Bitmap image,string hue,Point? previous){
        int w=image.Width,h=image.Height;
        var data=image.LockBits(new(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try{
            int step=Math.Max(1,w/600);
            bool Match(int x,int y){
                byte* p=(byte*)data.Scan0+y*data.Stride+x*4;
                int b=p[0],g=p[1],r=p[2];
                return hue switch{
                    "красн"=>r>170&&r>g+65&&r>b+60,
                    "зелён" or "зелен"=>g>150&&g>r+55&&g>b+35,
                    "син"=>b>165&&b>r+70&&b>g+35,
                    "жёлт" or "желт"=>r>175&&g>145&&b<105,
                    _=>r>225&&g>225&&b>225};
            }
            double best=double.MaxValue;Point? pick=null;
            for(int y=h/10;y<h*9/10;y+=step){
                for(int x=w/20;x<w*19/20;x+=step){
                    if(!Match(x,y))continue;
                    int a=x;
                    while(x<w-1&&Match(x,y))x++;
                    int size=x-a,cx=(x+a)/2;
                    if(size<7||size>Math.Min(w,h)/7)continue;
                    int top=y,bottom=y;
                    while(top>0&&y-top<size*2&&Match(cx,top))top--;
                    while(bottom<h-1&&bottom-y<size*2&&Match(cx,bottom))bottom++;
                    int height=bottom-top,cy=(top+bottom)/2;
                    if(height<size*.75||height>size*1.25||Math.Abs(cy-y)>step||cx-size/2<1||cx+size/2>=w)continue;
                    if(Match(a,top+1)&&Match(x-1,bottom-1))continue;
                    Point point=new(cx,cy);
                    double score=(point-(previous??new Point(w*.5,h*.5))).Length-size*.25;
                    if(score<best){best=score;pick=point;}
                }
            }
            return pick;
        }finally{image.UnlockBits(data);}
    }
    async Task<string?> Reflex(string line,CancellationToken ct){
        var m=Regex.Match(line,@"^(?:в игре )?(следи(?: курсором)? за|веди мышь за|лови|отбивай)\s+(красн|зел[её]н|син|ж[её]лт|бел)\w*\s+(?:мяч\w*|шар\w*|круг\w*)(?:\s+(\d{1,2})\s+сек\w*)?[.!]?$",RI);
        if(!m.Success)return null;
        if(preview||guide)return "Следить мышью за мячом в выбранном окне. Esc остановит движение.";
        if(!prefs.AllowVisualFallback||!prefs.AllowDesktopCommands)return "Включи распознавание экрана и управление окнами в настройках.";
        var w=Window();await Foreground(w,ct);
        if(Eyes is not {Live:true} eye)return "Не вижу игровое поле.";
        var bounds=Rect.Intersect(w.Bounds,eye.Desktop);
        bool paddle=m.Groups[1].Value.StartsWith("отбива",StringComparison.OrdinalIgnoreCase);
        int seconds=int.TryParse(m.Groups[3].Value,out var n)?Math.Clamp(n,1,90):25;
        long end=Environment.TickCount64+seconds*1000;
        Point? previous=null;var last=Win.Mouse;int hits=0,miss=0;
        string hue=m.Groups[2].Value.ToLowerInvariant();
        Progress("Esc · слежу за мячом");
        while(Environment.TickCount64<end){
            ct.ThrowIfCancellationRequested();CheckFront(w);
            if(prefs.SessionPaused||Win.Down(27)||Win.Down(1)||Win.Down(2)||(Win.Mouse-last).Length>5||Rect.Intersect(w.Bounds,eye.Desktop)!=bounds)break;
            long rev=eye.Revision;
            var at=await Task.Run(()=>{using var frame=eye.Crop(bounds);return FindBall(frame,hue,previous);},ct);
            if(at is {} ball){
                Point dest=new(bounds.X+ball.X,bounds.Y+(paddle?bounds.Height*.84:ball.Y));
                ct.ThrowIfCancellationRequested();CheckFront(w);
                if(!Win.Exposed(w,dest)||(Win.Mouse-last).Length>5||Win.Down(27)||Win.Down(1)||Win.Down(2))break;
                if(!Win.SetCursorPos((int)dest.X,(int)dest.Y))break;
                last=Win.Mouse;previous=ball;hits++;miss=0;
            }else if(++miss>45)break;
            await Task.Delay(28,ct);
            if(eye.Revision==rev)await eye.After(rev,ct,85);
        }
        return hits>0?$"Остановился. Проследил за мячом в {hits} кадрах.":"Не нашёл мяч этого цвета в окне.";
    }
}
