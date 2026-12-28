using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Drawing.Imaging;
using System.Drawing;
using Point=System.Windows.Point;

namespace Skydive;
internal static partial class Diagnostics
{
    static void RunUI(Func<Task> test)
    {
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Exception? error=null;
        app.Dispatcher.InvokeAsync(async ()=>
        {
            try{await test();}
            catch(Exception e){error=e;}
            finally{app.Shutdown();}
        });
        app.Run();
        if(error!=null)throw new InvalidOperationException("UI test",error);
    }
    internal static string CalcDisplay(Target target)
    {
        var result=AutomationElement.FromHandle(target.Hwnd).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty,"CalculatorResults"));
        return result?.Current.Name??"";
    }
    static void ImageOf(Target target,string tag)
    {
        if(!target.Alive)return;
        var r=target.Bounds;
        int w=(int)r.Width-20,h=(int)r.Height-20;
        if(w<=10||h<=10||w>2300||h>1800)return;
        using var img=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using var g=Graphics.FromImage(img);
        if(Win.GetForegroundWindow()==target.Hwnd && Win.Exposed(target,Win.Center(r)))
            g.CopyFromScreen((int)r.Left+10,(int)r.Top+10,0,0,img.Size,CopyPixelOperation.SourceCopy);
        else
        {
            var dc=g.GetHdc();try{ Win.PrintWindow(target.Hwnd,dc,2); } finally{g.ReleaseHdc(dc);}
        }
        img.Save(Paths.Data(tag+".png"),ImageFormat.Png);
    }
    static async Task CheckCalculator()
    {
        var existing=Win.Windows().Where(w=>w.Exe=="CalculatorApp").ToArray();
        Note("Existing Calculator windows: "+existing.Length);
        using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"calc.exe")){UseShellExecute=true});
        Target? calc=null;
        var ptr=new SkyPointer();
        try
        {
            for(int i=0;i<60;i++)
            {
                await Task.Delay(130);
                calc=Win.Windows().FirstOrDefault(w=>w.Exe=="CalculatorApp" && existing.All(old=>old.Hwnd!=w.Hwnd));
                if(calc!=null)break;
            }
            if(calc==null)throw new Exception("No new Calculator window. Existing windows left alone.");
            await Task.Delay(1350);
            var first=await Task.Run(()=>CalcDisplay(calc));
            Note("New Calculator: "+first);
            if(!first.TrimEnd().EndsWith("0"))throw new Exception("Unexpected initial state.");
            var mouse=Win.Mouse;var startInput=Win.LastInput;
            Point origin=new Point(calc.Bounds.Left+40,calc.Bounds.Top+26);
            foreach(string k in new[]{"2","плюс","3","равно"})
            {
                var tm=Stopwatch.StartNew();
                var hit=await Task.Run(()=>Controls.Find(calc,k));
                Note($"Find {hit.Id} · {tm.ElapsedMilliseconds} ms");
                await ptr.MoveAsync(origin,hit.Spot,"Скай",false,default);
                await Task.Run(()=>Controls.Invoke(hit,false));
                if(k=="2") for(int j=0;j<12;j++)
                {
                    await Task.Delay(55);
                    if((await Task.Run(()=>CalcDisplay(calc))).EndsWith("2"))break;
                    if(j==9 && (await Task.Run(()=>CalcDisplay(calc)))==first)await Task.Run(()=>Controls.Invoke(hit,false));
                }
                await ptr.Pulse(PointerState.Press,"Скай",195,default);
                ImageOf(calc,"calc-"+k);
                Note("Display: "+await Task.Run(()=>CalcDisplay(calc)));
            }
            bool stayed=(Win.Mouse-mouse).Length<1;
            var result=await Task.Run(()=>CalcDisplay(calc));
            Require(result.EndsWith("5"),"2 + 3 = 5 via UI Automation");
            Note("User pointer unchanged during test: "+stayed+"; input events: "+(startInput!=Win.LastInput));
            ptr.Finish(true,"Готово");
            await Task.Delay(230);
            ImageOf(calc,"result");
            await Task.Delay(400);
        }
        finally
        {
            ptr.Close();
            if(calc is { Alive:true } && existing.All(x=>x.Hwnd!=calc.Hwnd))Win.PostMessageW(calc.Hwnd,0x10,0,0);
        }
    }
}
