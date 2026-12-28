using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Skydive.Paint;

namespace Skydive;
internal static partial class Diagnostics
{
    internal static void Png(string file, int width, int height, Action<DrawingContext> draw)
    {
        var vis = new DrawingVisual();
        using (var ctx = vis.RenderOpen()) draw(ctx);
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(vis);
        SavePng(file, bmp);
    }
    internal static void SavePng(string file, BitmapSource bmp)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var output = File.Create(Paths.Data(file));
        encoder.Save(output);
    }
    static void Label(DrawingContext dc, string text, double x, double y, double size, string color, bool bold = false)
    {
        var type = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
        var ft = new FormattedText(text, CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight, type, size, Ink(color), 1);
        dc.DrawText(ft, new Point(x - ft.Width * .5, y));
    }
    static void PointerPreview()
    {
        Directory.CreateDirectory(Paths.Data("frames"));
        Png("Cursor.png", 1020,211, dc=>
        {
            dc.DrawRectangle(Mix(22,(0,"0B172D"),(1,"233755")),null,new Rect(0,0,1020,211));
            string[] labels = ["Движение","Наводка","Нажатие","Пауза","Ошибка","Готово"];
            PointerState[] states = [PointerState.Move,PointerState.Guide,PointerState.Press,PointerState.Paused,PointerState.Error,PointerState.Done];
            for(int i=0;i<6;i++)
            {
                double x=85+i*170;
                dc.PushTransform(new TranslateTransform(x-27,60));
                dc.PushTransform(new ScaleTransform(1.95,1.95));
                SkyPointer.Draw(dc,states[i],.42);
                dc.Pop();dc.Pop(); Label(dc,labels[i],x,155,16,"EFF6FF",true);
            }
        });
        var pet=new SkySculpture(192);
        for(int i=0;i<156;i++)Png($"frames/{i:D3}.png",720,360,dc=>
        {
            double t=i/30d;
            dc.DrawRectangle(Mix(22,(0,"0B172D"),(1,"243659")),null,new Rect(0,0,720,360));
            dc.PushTransform(new TranslateTransform(24,105));
            dc.PushTransform(new ScaleTransform(1.15,1.15));
            Companion.Draw(dc,t<.55?Mood.Idle:t<3.75?Mood.Work:Mood.Joy,t,.7,-.1,0,pet);
            dc.Pop();dc.Pop();
            dc.DrawRoundedRectangle(Ink("80202F4A"),Line("51648DA3"),new Rect(224,39,448,270),32,32);
            Label(dc,t>=3.75?"5":t>=2.78?"2 + 3":t>=1.8?"2 +":t>=.94?"2":"0",448,65,41,"EBF5FF",true);
            string[] names = ["2","+","3","="];
            Point[] pos = [new(292,209),new(395,209),new(498,209),new(601,209)];
            for(int j=0;j<4;j++)
            {
                bool down=t>j*.95+.92 && t<j*.95+1.15;
                dc.DrawRoundedRectangle(Ink(down?"EE7956":j==3?"2769BE":"324868"),Line("525FA5DB"),new Rect(pos[j].X-42,167+(down?4:0),84,84),20,20);
                Label(dc,names[j],pos[j].X,183+(down?4:0),35,"F4F7FF",true);
            }
            int k=Math.Clamp((int)((t-.4)/.95),0,3);
            double f=t-.4-k*.95;
            Point from=k==0?new(152,194):pos[k-1],to=pos[k];
            Point loc=SkyPointer.Flight(from,to,Math.Clamp(f/.52,0,1));
            if(f<=.58)for(int j=1;j<=6;j++)
            {
                var a=SkyPointer.Flight(from,to,Math.Clamp((f-j*.017)/.52,0,1));
                dc.PushOpacity(.41*(1-j/7d));Ellipse(dc,Ink("FF8052"),a.X+14,a.Y+16,10-j,10-j);dc.Pop();
            }
            dc.PushTransform(new TranslateTransform(loc.X,loc.Y));
            SkyPointer.Draw(dc,f<.52?PointerState.Move:f<.86?PointerState.Press:t>=4?PointerState.Done:PointerState.Idle, Math.Clamp((f-.52)/.34,0,.99),t>=4?"Готово":"Скай");
            dc.Pop();
        });
        Note("Pointer preview exported.");
    }
    static void PetPreview()
    {
        var states = new[] { Mood.Watch, Mood.Listen, Mood.Think, Mood.Work, Mood.Love, Mood.Sleep };
        var labels = new[] { "Слежу за мышью", "Слушаю", "Думаю", "Стараюсь!", "Готово", "Дремлю" };
        Png("Sky.png", 1020, 226, dc =>
        {
            dc.DrawRectangle(Mix(20,(0,"0F1E38"),(.45,"1B3255"),(1,"251F49")), null,new Rect(0,0,1020,226));
            for (int i=0; i<states.Length; ++i)
            {
                dc.PushTransform(new TranslateTransform(21+i*170,22));
                Companion.Draw(dc, states[i], 1.7, i == 0 ? .9 : .1, -.2, .8);
                Label(dc, labels[i], 64, 148, 16, "E5F8FF", true);
                dc.Pop();
            }
        });
        foreach (int d in new[] { 16, 24, 32, 48, 64, 128, 256 })
            Png($"Sky-{d}.png", d,d, dc => { dc.PushTransform(new ScaleTransform(d/128d,d/128d)); Companion.Draw(dc,Mood.Idle,1.51); dc.Pop(); });
        using var f = File.Create(Paths.Data("Sky.ico"));
        using var writer = new BinaryWriter(f);
        writer.Write((short)0); writer.Write((short)1); writer.Write((short)7);
        var blobs = new List<byte[]>();
        int start = 6+16*7;
        foreach (int d in new[] { 16,24,32,48,64,128,256 })
        {
            var bytes = File.ReadAllBytes(Paths.Data($"Sky-{d}.png"));
            writer.Write(unchecked((byte)d)); writer.Write(unchecked((byte)d)); writer.Write((short)0);
            writer.Write((short)1);writer.Write((short)32);writer.Write(bytes.Length);writer.Write(start);
            start += bytes.Length;
            blobs.Add(bytes);
        }
        foreach (var b in blobs) writer.Write(b);
        Png("Sky-3D.png", 1080, 376, dc =>
        {
            dc.DrawRectangle(Mix(23,(0,"0C182D"),(.63,"22335A"),(1,"3A3058")),null,new Rect(0,0,1080,376));
            foreach(var (i,m) in new[]{ (0,Mood.Idle),(1,Mood.Think),(2,Mood.Work) })
            {
                dc.PushTransform(new TranslateTransform(20+360*i,22));
                dc.PushTransform(new ScaleTransform(2.5,2.5));
                Companion.Draw(dc,m,2.25,i==0?.58:0,-.2,0,new SkySculpture(640));
                dc.Pop();dc.Pop();
            }
        });
        var r = new SkySculpture(156);
        var tm = Stopwatch.StartNew();
        for(int frame=0;frame<100;frame++)r.Frame(Mood.Work,frame*.03f,0,0,0);
        Note("Work frame "+tm.Elapsed.TotalMilliseconds/100+" ms");
        Directory.CreateDirectory(Paths.Data("frames"));
        if (Environment.GetEnvironmentVariable("SKY_STILL")=="1") return;
        for (int i=0;i<240;i++)
        {
            double t = i/30d;
            Png($"frames/{i:D3}.png", 672, 320, dc =>
            {
                dc.DrawRectangle(Mix(20,(0,"0F1E38"),(.45,"1B3255"),(1,"251F49")), null,new Rect(0,0,672,320));
                for (int k=0;k<3;k++)
                {
                    dc.PushTransform(new TranslateTransform(16+k*224,40));
                    dc.PushTransform(new ScaleTransform(1.5,1.5));
                    var m = k == 0 ? (t<5.4 ? Mood.Idle : Mood.Watch) : k==1 ? (t<4 ? Mood.Listen : Mood.Think) : (t<6.2 ? Mood.Work : Mood.Love);
                    Companion.Draw(dc, m, t, k==0 ? Math.Sin(t*2.7):0, k==0 ? Math.Cos(t*2.9) : 0, .45+.44*Math.Sin(t*13));
                    dc.Pop(); dc.Pop();
                    Label(dc, labels[k==0 ? 0 : k==1 ? (t<4 ? 1:2) : (t<6.2 ? 3:4)], 112+k*224, 250,19,"D8F4FF",true);
                }
            });
        }
        Note("Pet animation 240 frames OK");
    }
}
