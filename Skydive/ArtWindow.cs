using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;
using WPath=System.Windows.Shapes.Path;
namespace Skydive;

internal sealed class ArtWindow : Window
{
    readonly Grid stage=new(){ClipToBounds=true,Background=new SolidColorBrush(Color.FromArgb(95,18,28,54))};
    readonly Image progress=new(){Stretch=Stretch.Fill};
    readonly TextBlock label=new(){FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
    readonly Button folder,paint;
    readonly string file;
    bool complete;
    internal readonly CancellationTokenSource Stopped=new();
    static Button Make(string text)=>new(){Content=text,Padding=new Thickness(9,4,9,4),Margin=new Thickness(6,0,0,0),
        FontSize=13,Background=new SolidColorBrush(Color.FromArgb(42,210,231,255)),Foreground=Brushes.White,Cursor=Cursors.Hand,
        BorderBrush=new SolidColorBrush(Color.FromArgb(75,220,245,255)),Focusable=false};
    internal ArtWindow(string file,string prompt,bool glass,int w,int h)
    {
        this.file=file;
        string title=prompt.Length>70?prompt[..69]+"…":prompt;
        Title="Скай · Иллюстрация";
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowActivated=false;
        double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Height-165)/h,(SystemParameters.WorkArea.Width-85)/w));
        Width=Math.Round(w*scale)+42;Height=Math.Round(h*scale)+120;
        var layout=new DockPanel{Margin=new Thickness(21,15,21,17)};
        var top=new DockPanel{Height=35,Margin=new Thickness(0,0,0,12)};
        var close=Make("  ×  ");close.Click+=(_,_)=>Close();DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        var name=new TextBlock{Text="Скай    /    "+title,FontSize=15,FontWeight=FontWeights.Medium,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White};
        name.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        top.Children.Add(name);DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        var foot=new DockPanel{Height=30,Margin=new Thickness(0,11,0,0)};
        paint=Make("Открыть в Paint");folder=Make("В папке");
        foreach(var b in new[]{paint,folder}){b.Visibility=Visibility.Collapsed;DockPanel.SetDock(b,Dock.Right);foot.Children.Add(b);}
        paint.Click+=(_,_)=>OpenPaint();
        folder.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=false,Arguments="/select,\""+file+"\""});}catch(Exception e){Paths.Log("show-art",e);}};
        foot.Children.Add(label);DockPanel.SetDock(foot,Dock.Bottom);layout.Children.Add(foot);
        stage.Children.Add(progress);layout.Children.Add(stage);
        Content=new LiquidGlass{Corner=24,ActiveGlass=glass,Child=layout};
        Closed+=(_,_)=>{if(!complete)Stopped.Cancel();};
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
        label.Text="Готовлю палитру…";
    }
    internal bool OpenPaint()
    {
        try
        {
            string alias=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","mspaint.exe");
            using var p=Process.Start(new ProcessStartInfo(File.Exists(alias)?alias:"mspaint.exe"){UseShellExecute=true,ArgumentList={file}});
            return true;
        }
        catch(Exception ex){Paths.Log("paint",ex);label.Text="Файл сохранён. Не смог открыть Paint.";return false;}
    }
    internal void Update(string s)=>label.Text=s;
    static BitmapSource Read(string path)
    {
        using var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        var bitmap=BitmapFrame.Create(f,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
        bitmap.Freeze();return bitmap;
    }
    internal void Preview(string path)
    {
        try{progress.Source=Read(path);}catch(Exception e)when(e is IOException or NotSupportedException or FileFormatException or ArgumentException){}
    }
    internal async Task Finish(SkyPointer pointer,bool reduced,CancellationToken ct)
    {
        var bitmap=Read(file);
        if(bitmap.PixelWidth<320||bitmap.PixelHeight<320)throw new IOException("Некорректный размер рисунка.");
        double w=stage.ActualWidth,h=stage.ActualHeight;
        if(!reduced&&w>0&&h>0)
        {
            label.Text="Наношу последние штрихи…";
            var color=new ImageBrush(bitmap){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,bitmap.Width,bitmap.Height),
                ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,w,h),Stretch=Stretch.Fill};
            color.Freeze();
            var figure=new PathFigure{StartPoint=new Point(0,0),IsClosed=false,IsFilled=false};
            var strokes=new PolyLineSegment();figure.Segments.Add(strokes);
            var brush=new WPath{Data=new PathGeometry([figure]),Stroke=color,StrokeThickness=h/5,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round};
            stage.Children.Add(brush);
            for(int y=0;y<7;y++)for(int x=0;x<=16;x++)
            {
                ct.ThrowIfCancellationRequested();
                double t=x/16d;
                var pt=new Point(w*(y%2==0?t:1-t),h*((y+.5)/7+.022*Math.Sin(t*Math.PI*2)));
                strokes.Points.Add(pt);
                pointer.BrushAt(stage.PointToScreen(pt));
                await Task.Delay(12,ct);
            }
            stage.Children.Remove(brush);
        }
        progress.Source=bitmap;
        complete=true;
        label.Text=$"Сохранено   ·   {bitmap.PixelWidth} × {bitmap.PixelHeight}";
        folder.Visibility=paint.Visibility=Visibility.Visible;
        pointer.Finish(true,"Готово");
    }
}
