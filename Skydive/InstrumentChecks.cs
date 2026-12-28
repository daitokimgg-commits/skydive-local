using System.Windows;
using D=System.Drawing;
using System.Windows.Automation;
namespace Skydive;
internal sealed partial class Agent
{
    internal async Task<Rect> TestSurface(Target w,CancellationToken ct)
    {
        await Foreground(w,ct);await Task.Delay(350,ct);
        return await Ui(()=>Board(w),ct);
    }
    internal async Task StrokeDemo(Target w,Point[] pts,CancellationToken ct)
    {
        var start=pts.First();
        var last=Win.Mouse;
        await pointer.MoveAsync(last,start,"Проба",false,ct,null,prefs.ReducedMotion);
        if((Win.Mouse-last).Length>5)throw new OperationCanceledException();
        CheckPaintPoint(w,start);
        Win.SetCursorPos((int)start.X,(int)start.Y);
        await Task.Delay(80,ct);
        CheckPaintPoint(w,start);
        Win.Send(new Win.Input{MouseFlags=2});
        try{
            last=start;
            foreach(var p in pts){
                if((Win.Mouse-last).Length>5)throw new OperationCanceledException();
                CheckPaintPoint(w,p);Win.SetCursorPos((int)p.X,(int)p.Y);
                pointer.BrushAt(p);last=p;
                await Task.Delay(12,ct);
            }
        }finally{Win.Send(new Win.Input{MouseFlags=4});}
        await Task.Delay(185,ct);
    }
}

internal static partial class Diagnostics
{
    static async Task BrushSheet()
    {
        string id="SkyTools-"+Guid.NewGuid().ToString("N")[..6];
        string file=Paths.Data(id+".png");
        using(var sheet=new D.Bitmap(650,570)){
            using var g=D.Graphics.FromImage(sheet);g.Clear(D.Color.WhiteSmoke);
            using var type=new D.Font("Segoe UI",10.25f,D.FontStyle.Regular);
            using var title=new D.Font("Segoe UI",15f,D.FontStyle.Bold);
            using var dark=new D.SolidBrush(D.Color.FromArgb(34,39,58));
            g.DrawString("Кисти Paint    /    Скай",title,dark,23,17);
            for(int i=0;i<9;i++){
                g.DrawString(Agent.PaintBrushes[i],type,dark,23,70+i*53);
                g.DrawLine(D.Pens.Gainsboro,24,52+i*53,623,52+i*53);
            }
            sheet.Save(file,D.Imaging.ImageFormat.Png);
        }
        var p=new SkyPointer();var a=new Agent(new Settings(),p);
        var original=Win.Mouse;var ct=CancellationToken.None;
        try{
            using var process=Process.Start(new ProcessStartInfo("mspaint.exe"){UseShellExecute=true,ArgumentList={file}});
            Target? w=null;
            if(!await Agent.WaitUntil(()=>(w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(id)))!=null,ct,9500))throw new Exception("No test Paint");
            var board=await a.TestSurface(w!,ct);
            Require(!board.IsEmpty&&Math.Abs(board.Width-650)<=1,"paint canvas at native zoom");
            var colors=new[]{"#DE5747","#CE4667","#9B43B8","#6B4CBE","#365CCC","#1978A9","#108775","#547926","#E68920"};
            for(int i=0;i<Agent.PaintBrushes.Length;i++){
                string name=Agent.PaintBrushes[i];
                Require(await a.SetPaintColor(w!,D.ColorTranslator.FromHtml(colors[i]),ct),"full spectrum "+colors[i]);
                Require(await a.SelectTool(w!,name,ct),"select "+name);
                var pts=Enumerable.Range(0,51).Select(n=>new Point(board.Left+225+7.5*n,board.Top+78+i*53+10*Math.Sin(n*.215))).ToArray();
                await a.StrokeDemo(w!,pts,ct);
                if(i==0||i==4||i==8){Agent.Hotkey(w!,17,83);await Task.Delay(380);}
            }
            using(var answer=new D.Bitmap(file)){
                for(int i=0;i<9;i++){
                    int count=0;
                    for(int y=59+i*53;y<99+i*53;y++)for(int x=210;x<625;x++)if(answer.GetPixel(x,y).GetSaturation()>.15)count++;
                    Require(count>160,Agent.PaintBrushes[i]+" · "+count+" colored pixels");
                }
            }
            Note(file);
            foreach(string name in new[]{"Карандаш","Заливка","Текст","Ластик","Палитра","Экранная лупа","Выбрать","Прямоугольник","Овал","Линия","Повернуть","Перевернуть","Изменить размер и наклонить","Карандаш"}){
                Require(await a.SelectTool(w!,name,ct),"tool "+name);
                await Task.Delay(150);
                if(name is "Повернуть" or "Перевернуть" or "Изменить размер и наклонить"){
                    await Task.Delay(250);
                    if(Win.GetForegroundWindow()==w!.Hwnd)Agent.Hotkey(w,27);
                    await Task.Delay(380);
                }
            }
            if(Win.GetForegroundWindow()==w!.Hwnd)Win.SetCursorPos((int)original.X,(int)original.Y);
        }finally{a.CloseFeed();p.Close();}
    }
}
