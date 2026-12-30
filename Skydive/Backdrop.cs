using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Skydive;

// No full-screen capture and no synchronous requests to foreign processes.
// The desktop lens uses the local wallpaper. Over other windows the centre
// is optically clear: the compositor supplies the actual moving background.
internal sealed class Backdrop
{
    [DllImport("user32.dll")]private static extern nint GetWindow(nint hwnd,uint flag);
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(nint hwnd,uint attr,out int value,int size);
    [DllImport("user32.dll")]private static extern nint GetWindowLongPtrW(nint hwnd,int index);
    private static readonly object imageLock=new();
    private static Bitmap? wallpaper;
    private static string wallpaperPath="";
    private static long recheck,stamp,revision;
    private Rectangle lastArea,lastBounds;
    private int[]? cached;
    private long version;
    internal void Release()=>cached=null;

    static void CheckWallpaper()
    {
        if(Environment.TickCount64<recheck)return;
        recheck=Environment.TickCount64+20000;
        string folder=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string file=Path.Combine(folder,@"Microsoft\Windows\Themes\TranscodedWallpaper");
        if(!File.Exists(file))
            file=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string??"";
        if(string.IsNullOrEmpty(file)||file.StartsWith(@"\\")||!Path.IsPathFullyQualified(file)||!File.Exists(file)){
            if(wallpaper!=null){wallpaper.Dispose();wallpaper=null;wallpaperPath="";revision++;}
            return;
        }
        try{
            var date=File.GetLastWriteTimeUtc(file).Ticks;
            if(wallpaperPath==file&&stamp==date)return;
            using var picture=Image.FromFile(file);
            double shrink=Math.Min(1,2048d/Math.Max(picture.Width,picture.Height));
            var resized=new Bitmap(picture,Math.Max(1,(int)(picture.Width*shrink)),Math.Max(1,(int)(picture.Height*shrink)));
            wallpaper?.Dispose();wallpaper=resized;wallpaperPath=file;stamp=date;revision++;
        }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or ExternalException or OutOfMemoryException){
            wallpaper?.Dispose();wallpaper=null;wallpaperPath="";revision++;
        }
    }

    static bool Obscured(nint owner,Rectangle dest)
    {
        int count=0;
        for(nint id=GetWindow(owner,2);id!=0&&count++<128;id=GetWindow(id,2)){
            if(!Win.IsWindowVisible(id)||Win.IsIconic(id)||!Win.GetWindowRect(id,out var r)||
                !Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom).IntersectsWith(dest)||Win.Pid(id)==Environment.ProcessId)continue;
            string cls=Win.Class(id);
            if(cls is "WorkerW" or "Progman")break;
            if(cls is "tooltips_class32" or "SysShadow" or "Xaml_WindowedPopupClass" or "IME" or "MicrosoftWindowsIMEBridge")continue;
            if((GetWindowLongPtrW(id,-20)&0x80020)==0x80020)continue;
            if(DwmGetWindowAttribute(id,14,out int cloaked,4)==0&&cloaked!=0)continue;
            return true;
        }
        return false;
    }

    internal int[] Sample(nint owner,nint testWindow,int x,int y,int w,int h)
    {
        if(!Win.IsWindow(owner))return [];
        var area=new Rectangle(x,y,w,h);
        if(testWindow!=0){
            // The optical regression test owns its animated backdrop.
            if(Win.Pid(testWindow)!=Environment.ProcessId||!Win.GetWindowRect(testWindow,out var r))return [];
            using var shot=new Bitmap(Math.Clamp(r.Right-r.Left,1,3072),Math.Clamp(r.Bottom-r.Top,1,2048),PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(shot)){
                var dc=g.GetHdc();
                try{if(!Win.PrintWindow(testWindow,dc,2))return [];}
                finally{g.ReleaseHdc(dc);}
            }
            return Crop(shot,new Rectangle(r.Left,r.Top,shot.Width,shot.Height),area);
        }
        if(Obscured(owner,area)){cached=null;return [];}
        var bounds=System.Windows.Forms.Screen.FromRectangle(area).Bounds;
        lock(imageLock){
            CheckWallpaper();
            if(wallpaper==null)return [];
            if(cached!=null&&version==revision&&lastBounds==bounds&&lastArea==area)return cached;
            cached=Crop(wallpaper,bounds,area);
            lastBounds=bounds;lastArea=area;version=revision;
            return cached;
        }
    }

    static unsafe int[] Crop(Bitmap picture,Rectangle bounds,Rectangle dest)
    {
        int w=dest.Width,h=dest.Height;
        double scale=Math.Max(bounds.Width/(double)picture.Width,bounds.Height/(double)picture.Height);
        using var img=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(img)){
            double left=(dest.X-bounds.X-bounds.Width*.5)/scale+picture.Width*.5;
            double top=(dest.Y-bounds.Y-bounds.Height*.5)/scale+picture.Height*.5;
            g.DrawImage(picture,new Rectangle(0,0,w,h),(float)left,(float)top,(float)(w/scale),(float)(h/scale),GraphicsUnit.Pixel);
        }
        var bits=img.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{return new ReadOnlySpan<int>((void*)bits.Scan0,w*h).ToArray();}
        finally{img.UnlockBits(bits);}
    }
}
