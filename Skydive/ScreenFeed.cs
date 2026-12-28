using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Drawing;
using System.Drawing.Imaging;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using WinRT;
using Rect=System.Windows.Rect;
using Point=System.Windows.Point;
using WBuffer=Windows.Storage.Streams.Buffer;
namespace Skydive;

// A session is owned by a task. At most one recent frame plus an in-flight conversion.
// No files or screen history. The model sees only the relevant area when asked to reason.
internal sealed class ScreenFeed:IDisposable
{
    [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(nint a,uint type,nint sw,uint flags,nint levels,uint count,uint sdk,out nint dev,out uint level,out nint ctx);
    [DllImport("d3d11.dll")]static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi,out nint d3d);
    [DllImport("user32.dll")]static extern nint MonitorFromPoint(Win.XY xy,uint flags);
    [DllImport("combase.dll",CharSet=CharSet.Unicode)]static extern int WindowsCreateString(string text,int len,out nint h);
    [DllImport("combase.dll")]static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")]static extern int RoGetActivationFactory(nint cls,in Guid iid,out nint factory);
    static unsafe GraphicsCaptureItem Item(nint monitor)
    {
        const string cls="Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(cls,cls.Length,out var str));
        nint factory=0,item=0;
        try
        {
            Guid api=new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(str,api,out factory));
            Guid id=new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            var fn=(delegate* unmanaged[Stdcall]<nint,nint,Guid*,nint*,int>)(*(nint**)factory)[4];
            Marshal.ThrowExceptionForHR(fn(factory,monitor,&id,&item));
            return MarshalInterface<GraphicsCaptureItem>.FromAbi(item);
        }
        finally{if(item!=0)Marshal.Release(item);if(factory!=0)Marshal.Release(factory);WindowsDeleteString(str);}
    }
    static IDirect3DDevice Device()
    {
        nint dev=0,ctx=0,dxgi=0,d3d=0;
        try
        {
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(0,1,0,0x20,0,0,7,out dev,out _,out ctx));
            Guid iid=new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev,ref iid,out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out d3d));
            return MarshalInterface<IDirect3DDevice>.FromAbi(d3d);
        }
        finally{foreach(var p in new[]{d3d,dxgi,ctx,dev})if(p!=0)Marshal.Release(p);}
    }

    private IDirect3DDevice? device;
    private Direct3D11CaptureFramePool? pool;
    private GraphicsCaptureSession? capture;
    private GraphicsCaptureItem? item;
    private readonly object gate=new();
    private SoftwareBitmap? frame;
    byte[]? framePixels;
    long copiedRevision=-1;
    private volatile bool closed;
    private int converting;
    private long next,serial;
    private readonly TaskCompletionSource<bool> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Rect Desktop {get;private set;}
    internal long Revision=>Interlocked.Read(ref serial);
    internal bool Live=>!closed&&Revision>0;
    internal ScreenFeed(Point at)
    {
        try
        {
            if(!GraphicsCaptureSession.IsSupported())throw new InvalidOperationException("Видеозахват Windows недоступен.");
            var bounds=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)at.X,(int)at.Y)).Bounds;
            Desktop=new Rect(bounds.Left,bounds.Top,bounds.Width,bounds.Height);
            device=Device();item=Item(MonitorFromPoint(new Win.XY(at),2));
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,item.Size);
            capture=pool.CreateCaptureSession(item);capture.IsCursorCaptureEnabled=false;
            pool.FrameArrived+=Frame;
            capture.StartCapture();
        }
        catch{Dispose();throw;}
    }
    private async void Frame(Direct3D11CaptureFramePool source,object args)
    {
        try
        {
            using var f=source.TryGetNextFrame();
            if(f==null||closed||Environment.TickCount64<next||Interlocked.Exchange(ref converting,1)!=0)return;
            try
            {
                next=Environment.TickCount64+74;
                var copy=await SoftwareBitmap.CreateCopyFromSurfaceAsync(f.Surface,BitmapAlphaMode.Ignore);
                lock(gate)
                {
                    if(closed){copy.Dispose();return;}
                    frame?.Dispose();frame=copy;
                    Interlocked.Increment(ref serial);
                    ready.TrySetResult(true);
                }
            }
            finally{Volatile.Write(ref converting,0);}
        }
        catch(Exception e){if(!closed)ready.TrySetException(e);}
    }
    internal async Task Ready(CancellationToken token)=>await ready.Task.WaitAsync(TimeSpan.FromSeconds(3),token);
    internal async Task After(long before,CancellationToken token,int timeout=440)
    {
        long end=Environment.TickCount64+timeout;
        while(Revision<=before&&!closed&&Environment.TickCount64<end)await Task.Delay(20,token);
    }
    internal Bitmap Crop(Rect box)
    {
        box=Rect.Intersect(Desktop,box);
        if(box.IsEmpty||box.Width<2||box.Height<2)throw new InvalidOperationException("Окно за пределами рабочего стола.");
        int left=(int)(box.X-Desktop.X),top=(int)(box.Y-Desktop.Y);
        lock(gate)
        {
            if(frame==null||closed)throw new InvalidOperationException("Поток экрана остановлен.");
            int width=frame.PixelWidth,height=frame.PixelHeight;
            int required=checked(width*height*4);
            if(framePixels==null||framePixels.Length!=required){
                if(framePixels!=null)Array.Clear(framePixels);
                framePixels=new byte[required];copiedRevision=-1;
            }
            var bytes=framePixels;
            if(copiedRevision!=serial){frame.CopyToBuffer(bytes.AsBuffer());copiedRevision=serial;}
            unsafe
            {
                fixed(byte* buf=bytes)
                {
                    using var bmp=new Bitmap(width,height,width*4,PixelFormat.Format32bppRgb,(nint)buf);
                    return bmp.Clone(new Rectangle(left,top,Math.Min(width-left,(int)box.Width),Math.Min(height-top,(int)box.Height)),PixelFormat.Format32bppRgb);
                }
            }
        }
    }
    internal byte[] ForModel(Rect bounds)
    {
        using var img=Crop(bounds);
        double factor=Math.Min(1,1152d/Math.Max(img.Width,img.Height));
        using var small=new Bitmap(img,new Size((int)(img.Width*factor),(int)(img.Height*factor)));
        using var ms=new MemoryStream();small.Save(ms,ImageFormat.Png);return ms.ToArray();
    }
    internal sealed record Label(string Text,Rect Bounds)
    {
        internal Point At=>new(Bounds.Left+Bounds.Width*.5,Bounds.Top+Bounds.Height*.5);
    }
    internal async Task<List<(string Text,Point At)>> Words(Rect area,bool individualWords=true)
        =>(await Labels(area,individualWords)).Select(x=>(x.Text,x.At)).ToList();
    internal async Task<List<Label>> Labels(Rect area,bool includeWords=false,bool magnify=false,bool latin=false)
    {
        area=Rect.Intersect(Desktop,area);
        if(area.IsEmpty||area.Width<3||area.Height<3)return [];
        using var img=Crop(area);
        var mult=magnify&&Math.Max(img.Width,img.Height)*2<=OcrEngine.MaxImageDimension?2:1;
        using var larger=mult>1?new Bitmap(img,img.Width*mult,img.Height*mult):null;
        return await ReadLabels(larger??img,area,mult,includeWords,latin);
    }
    internal static async Task<List<Label>> ReadLabels(Bitmap img,Rect area,double mult,bool includeWords,bool latin)
    {
        var langs=OcrEngine.AvailableRecognizerLanguages;
        var lang=langs.FirstOrDefault(l=>l.LanguageTag.StartsWith(latin?"en":"ru"));
        var ocr=lang==null?OcrEngine.TryCreateFromUserProfileLanguages():OcrEngine.TryCreateFromLanguage(lang);
        ocr??=langs.Select(l=>OcrEngine.TryCreateFromLanguage(l)).FirstOrDefault();
        if(ocr==null)return [];
        var bytes=new byte[img.Width*img.Height*4];
        var bits=img.LockBits(new Rectangle(0,0,img.Width,img.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);}finally{img.UnlockBits(bits);}
        using var sky=SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(),BitmapPixelFormat.Bgra8,img.Width,img.Height,BitmapAlphaMode.Ignore);
        var result=await ocr.RecognizeAsync(sky);
        List<Label> items=[];
        Rect Box(Windows.Foundation.Rect r)=>new(area.Left+r.Left/mult,area.Top+r.Top/mult,r.Width/mult,r.Height/mult);
        foreach(var line in result.Lines)
        {
            if(line.Words.Count==0)continue;
            var bounds=Box(line.Words[0].BoundingRect);
            foreach(var word in line.Words.Skip(1))bounds.Union(Box(word.BoundingRect));
            items.Add(new(line.Text,bounds));
            if(includeWords&&line.Words.Count>1)foreach(var word in line.Words)items.Add(new(word.Text,Box(word.BoundingRect)));
        }
        return items;
    }
    public void Dispose()
    {
        if(closed)return;
        closed=true;
        if(pool!=null)pool.FrameArrived-=Frame;
        capture?.Dispose();pool?.Dispose();device?.Dispose();item=null;
        lock(gate){frame?.Dispose();frame=null;if(framePixels!=null)Array.Clear(framePixels);framePixels=null;}
    }
}
