using System.Windows.Automation;
using System.Drawing;
using System.Drawing.Imaging;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckPalette()
    {
        var dir=Path.Combine(Paths.Home,"paper");Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,"colors.png");
        using(var reference=new Bitmap(340,280)){
            using var g=Graphics.FromImage(reference);
            g.Clear(Color.FromArgb(95,186,241));
            using var wall=new SolidBrush(Color.FromArgb(230,197,122));
            using var roof=new SolidBrush(Color.FromArgb(154,55,26));
            g.FillRectangle(wall,60,125,220,155);
            g.FillPolygon(roof,new System.Drawing.Point[]{new(33,126),new(170,32),new(307,126)});
            reference.Save(path,ImageFormat.Png);
        }
        var p=new SkyPointer();var a=new Agent(new Settings(),p);
        try{
            var result=await a.PaintColors(path,false,false,default);Note(result);
            var file=result.Split('\n').Last();
            Require(File.Exists(file)&&file.StartsWith(Paths.Home),"real paint file");
            using var img=new Bitmap(file);
            foreach(var (x,y,color) in new[]{(60,40,Color.FromArgb(95,186,241)),(150,90,Color.FromArgb(154,55,26)),(150,204,Color.FromArgb(230,197,122))}){
                var actual=img.GetPixel(x+Tones.Border,y+Tones.Border);
                Note(color+" => "+actual);
                Require(ColorPlot.Distance(color,actual)<500,"custom color fidelity");
            }
            Require(img.GetPixel(6,img.Height-6).GetBrightness()>.98,"clean margin");
            var w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(Path.GetFileNameWithoutExtension(file))&&!t.Title.Contains('*'));
            if(w!=null)Win.PostMessageW(w.Hwnd,16,0,0);
        }finally{a.CloseFeed();p.Close();}
    }

    static async Task CheckPlot()
    {
        foreach(string s in new[]{"на этом сайте нарисуй смайлик","нарисуй сердце в игре","нарисуй в этой программе синий квадрат"})
            Require(Language.Drawing(s) is {} r&&Agent.HereArt(r),"external board "+s);
        var p=new SkyPointer();var a=new Agent(new Settings(),p);
        try{
            var result=await a.Request("нарисуй цветной смайлик в пейнте",default);
            Note(result);string file=result.Split('\n').Last();
            Require(File.Exists(file)&&file.StartsWith(Paths.Home),"real paint file");
            using var image=new Bitmap(file);
            int yellow=0,black=0,pink=0,red=0;
            for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){
                var c=image.GetPixel(x,y);
                if(c.R>220&&c.G>180&&c.B<100)yellow++;
                if(c.R<50&&c.G<50&&c.B<50)black++;
                if(c.R>220&&c.G<210&&c.B>120)pink++;
                if(c.R>210&&c.G<70&&c.B<70)red++;
            }
            Note($"measured black {black}, yellow {yellow}, pink {pink}, red {red}");
            var w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(Path.GetFileNameWithoutExtension(file))&&!t.Title.Contains('*'));
            if(w!=null)Win.PostMessageW(w.Hwnd,16,0,0);
            Require(black>2500&&yellow>36000&&pink>450&&red>175,"colored mouse strokes");
        }
        finally{a.CloseFeed();p.Close();}
    }
    static async Task InkCheck()
    {
        var p=new SkyPointer();
        try{
            var result=await new Agent(new Settings(),p).Request("нарисуй смайлик",default);
            Note(result);Require(result.StartsWith("Нарисовал"),"real Paint saved");
            var file=result.Split('\n')[1];
            using var after=new Bitmap(file);
            int dark=0;
            for(int y=0;y<after.Height;y++)for(int x=0;x<after.Width;x++)if(after.GetPixel(x,y).R<190)dark++;
            Require(dark>100,"Pencil changed "+dark+" pixels on blank canvas");
            var w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(Path.GetFileNameWithoutExtension(file))&&!t.Title.Contains('*'));
            if(w!=null)Win.PostMessageW(w.Hwnd,16,0,0);
        }finally{p.Close();}
    }
    static async Task InspectPaint()
    {
        string id="SkyLab-"+Guid.NewGuid().ToString("N")[..6];
        string file=Paths.Data(id+".png");
        using(var b=new Bitmap(620,560)){using var g=Graphics.FromImage(b);g.Clear(Color.White);b.Save(file,ImageFormat.Png);}
        using var paint=Process.Start(new ProcessStartInfo("mspaint.exe"){UseShellExecute=true,ArgumentList={file}});
        Target? w=null;
        if(!await Agent.WaitUntil(()=>(w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(id)))!=null,default,9500))throw new Exception("No test Paint");
        Win.Activate(w!);await Task.Delay(760);
        if(Win.GetForegroundWindow()!=w!.Hwnd)return;
        void Dump(IEnumerable<Hit> hits){
            foreach(var h in hits.Where(h=>h.Name.Length<66&&h.Type!=ControlType.ListItem&&h.Type!=ControlType.Text))
                Note(h.Type.ProgrammaticName[12..]+"|"+h.Id+"|"+h.Name+"|"+(int)h.Spot.X+" "+(int)h.Spot.Y);
        }
        var ui=await Task.Run(()=>Controls.List(w,true));Dump(ui);
        using var eye=new ScreenFeed(Win.Center(w.Bounds));await eye.Ready(default);
        foreach(var label in new[]{"Изменить цвета","Кисти"}){
            var tool=ui.FirstOrDefault(e=>e.Name.StartsWith(label)&&e.Type!=ControlType.Text);
            if(tool==null||Win.GetForegroundWindow()!=w.Hwnd)continue;
            var point=new System.Windows.Point(tool.Spot.X,label=="Кисти"?tool.Area.Bottom-5:tool.Spot.Y);
            var old=Win.Mouse;
            if(!Win.Exposed(w,point)||Win.Down(1)||Win.Down(2))break;
            Win.SetCursorPos((int)point.X,(int)point.Y);await Task.Delay(130);
            if((point-Win.Mouse).Length>3||Win.GetForegroundWindow()!=w.Hwnd)break;
            Win.Send(new Win.Input{MouseFlags=2},new Win.Input{MouseFlags=4});
            await Task.Delay(160);
            if((point-Win.Mouse).Length<3)Win.SetCursorPos((int)old.X,(int)old.Y);
            await Task.Delay(800);
            var active=Win.Inspect(Win.GetForegroundWindow());
            if(active==null||active.Pid!=w.Pid)break;
            Note("panel "+label);
            var inset=System.Windows.Rect.Intersect(active.Bounds,eye.Desktop);
            if(Win.GetForegroundWindow()!=active.Hwnd||inset.Width<200)break;
            inset=System.Windows.Rect.Intersect(inset,label=="Кисти"?new System.Windows.Rect(tool.Spot.X-180,tool.Spot.Y-55,410,580):new System.Windows.Rect(Win.Center(active.Bounds).X-415,Win.Center(active.Bounds).Y-370,830,740));
            if(!inset.IsEmpty)using(var pixels=eye.Crop(inset)){pixels.Save(Paths.Data(label+".png"),ImageFormat.Png);}
            if(Win.GetForegroundWindow()==active.Hwnd&&active.Pid==w.Pid)Agent.Hotkey(active,27);
            await Task.Delay(320);
        }
        if(w.Alive&&Win.Title(w.Hwnd).Contains(id)&&!Win.Title(w.Hwnd).Contains('*'))Win.PostMessageW(w.Hwnd,16,0,0);
    }
    static async Task CanvasInfo()
    {
        string id="SkyBrush-"+Guid.NewGuid().ToString("N")[..5];
        string file=Paths.Data(id+".png");
        using(var b=new Bitmap(620,560)){using var g=Graphics.FromImage(b);g.Clear(Color.White);b.Save(file,ImageFormat.Png);}
        using var paint=Process.Start(new ProcessStartInfo("mspaint.exe"){UseShellExecute=true,ArgumentList={file}});
        Target? w=null;
        if(!await Agent.WaitUntil(()=>(w=Win.Windows().FirstOrDefault(t=>t.Exe.ToLowerInvariant()=="mspaint"&&t.Title.Contains(id)))!=null,default,9500))throw new Exception("No test Paint");
        Win.Activate(w!);await Task.Delay(650);Note(w!.Title+" "+w.Bounds);
        await Task.Run(()=>{
            var elements=AutomationElement.FromHandle(w.Hwnd).FindAll(TreeScope.Descendants,Condition.TrueCondition);
            foreach(AutomationElement el in elements)
            {
                var o=el.Current;var area=o.BoundingRectangle;
                if(o.IsOffscreen||area.IsEmpty)continue;
                if((o.ControlType==ControlType.Button&&area.Left>225&&area.Left<455)||area.Height>300&&area.Width>300||Regex.IsMatch(o.AutomationId+" "+o.Name,"canvas|карандаш|pencil|черный|чёрный|^black|холст|Tool$|цвет|picker|ипетк|olor|Tool ",RegexOptions.IgnoreCase))
                    Note(o.ControlType.ProgrammaticName+" "+o.ClassName+" | "+o.AutomationId+" | "+o.Name[..Math.Min(o.Name.Length,40)]+" | "+area);
            }
        });
        if(w.Alive&&Win.Title(w.Hwnd).Contains(id))Win.PostMessageW(w.Hwnd,16,0,0);
    }
}
