using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Skydive;

// Paint the region BEHIND the glass. Reading the composited desktop directly
// feeds yesterday's glass back into today's frame and smears the actual desktop.
internal static class Backdrop
{
    [DllImport("gdi32.dll")]private static extern bool BitBlt(nint dc,int x,int y,int w,int h,nint src,int sx,int sy,uint op);
    [DllImport("gdi32.dll")]private static extern int SaveDC(nint dc);
    [DllImport("gdi32.dll")]private static extern bool RestoreDC(nint dc,int state);
    [DllImport("gdi32.dll")]private static extern int IntersectClipRect(nint dc,int left,int top,int right,int bottom);
    [DllImport("user32.dll")]private static extern nint GetWindow(nint hwnd,uint flag);
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(nint hwnd,uint attr,out int value,int size);
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(nint hwnd,uint attr,out Win.R value,int size);
    [DllImport("user32.dll")]private static extern bool IsHungAppWindow(nint hwnd);
    [DllImport("user32.dll")]private static extern nint GetWindowLongPtrW(nint hwnd,int index);
    private static readonly object imageLock=new();
    private static Bitmap? wallpaper;
    private static string wallpaperPath="";
    private static long recheck;
    internal static Func<int,int,int,int,int[]> Provider(nint owner,nint testWindow=0) =>
        (x,y,w,h)=>Behind(owner,new Rectangle(x,y,w,h),testWindow);

    private static void Wallpaper(Graphics g,Rectangle dest)
    {
        lock(imageLock)
        {
            if(Environment.TickCount64>=recheck)
            {
                recheck=Environment.TickCount64+25000;
                var file=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string;
                if(!string.IsNullOrEmpty(file) && file!=wallpaperPath && !file.StartsWith(@"\\") && File.Exists(file))
                {
                    try
                    {
                        using var picture=Image.FromFile(file);
                        var width=Math.Min(2048,picture.Width);
                        var resized=new Bitmap(picture,width,Math.Max(1,(int)(picture.Height*(double)width/picture.Width)));
                        wallpaper?.Dispose();wallpaper=resized;wallpaperPath=file;
                    }
                    catch(ArgumentException){}
                    catch(IOException){}
                }
            }
            g.Clear(Color.FromArgb(29,55,89));
            if(wallpaper==null)return;
            var bounds=System.Windows.Forms.Screen.FromRectangle(dest).Bounds;
            double scale=Math.Max(bounds.Width/(double)wallpaper.Width,bounds.Height/(double)wallpaper.Height);
            int w=(int)Math.Ceiling(wallpaper.Width*scale),h=(int)Math.Ceiling(wallpaper.Height*scale);
            g.DrawImage(wallpaper,bounds.Left+(bounds.Width-w)/2-dest.X,bounds.Top+(bounds.Height-h)/2-dest.Y,w,h);
        }
    }
    private static unsafe int[] Behind(nint owner,Rectangle dest,nint testBackground)
    {
        int w=dest.Width,h=dest.Height;
        var stack=new List<(nint id,Rectangle frame,Rectangle clip)>();
        bool covered=false;
        if(!Win.IsWindow(owner))throw new InvalidOperationException();
        var seen=new HashSet<nint>();
        for(nint id=GetWindow(owner,2);id!=0 && seen.Count<160 && seen.Add(id);id=GetWindow(id,2))
        {
            if(!Win.IsWindowVisible(id)||Win.IsIconic(id)||IsHungAppWindow(id)||!Win.GetWindowRect(id,out var rect))continue;
            if(Win.Pid(id)==Environment.ProcessId && id!=testBackground)continue;
            var frame=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
            if(!frame.IntersectsWith(dest)||frame.Width>12000||frame.Height>8000)continue;
            if(DwmGetWindowAttribute(id,14,out int cloaked,4)==0 && cloaked!=0)continue;
            string cls=Win.Class(id);
            if(cls is "WorkerW" or "Progman")break;
            if(cls is "tooltips_class32" or "SysShadow" or "Xaml_WindowedPopupClass" or "IME" or "MicrosoftWindowsIMEBridge")continue;
            if((GetWindowLongPtrW(id,-20)&0x80020)==0x80020)continue;
            var clip=frame;
            if(DwmGetWindowAttribute(id,9,out Win.R visible,16)==0)
                clip=Rectangle.Intersect(frame,Rectangle.FromLTRB(visible.Left,visible.Top,visible.Right,visible.Bottom));
            if(!clip.IntersectsWith(dest))continue;
            stack.Add((id,frame,Rectangle.Intersect(clip,dest)));
            if(clip.Contains(dest)){covered=true;break;}
            if(stack.Count>=5)break;
        }
        using var img=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(img))
        {
            if(!covered)Wallpaper(g,dest);
            var dc=g.GetHdc();
            try
            {
                for(int i=stack.Count-1;i>=0;i--)
                {
                    var (id,frame,clip)=stack[i];
                    int sx=clip.Left-frame.Left,sy=clip.Top-frame.Top;
                    using var tile=new Bitmap(sx+clip.Width,sy+clip.Height,PixelFormat.Format32bppRgb);
                    using var layer=Graphics.FromImage(tile);
                    var dc2=layer.GetHdc();
                    try
                    {
                        IntersectClipRect(dc2,sx,sy,sx+clip.Width,sy+clip.Height);
                        if(Win.PrintWindow(id,dc2,2))
                            BitBlt(dc,clip.Left-dest.X,clip.Top-dest.Y,clip.Width,clip.Height,dc2,sx,sy,0xcc0020);
                    }
                    finally{layer.ReleaseHdc(dc2);}
                }
            }
            finally{g.ReleaseHdc(dc);}
        }
        var bits=img.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{return new ReadOnlySpan<int>((void*)bits.Scan0,w*h).ToArray();}
        finally{img.UnlockBits(bits);}
    }
}
