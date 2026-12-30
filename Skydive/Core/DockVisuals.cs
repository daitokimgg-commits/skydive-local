using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using static Skydive.Paint;
using Path=System.IO.Path;

namespace Skydive;

internal static class DockVisuals
{
    internal static readonly FontFamily Symbols=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    internal static readonly FontFamily Face=new("Segoe UI Variable Text, Segoe UI");
    internal static Grid Surface(bool glass,double corner,UIElement content,out LiquidGlass lens)
    {
        var root=new Grid{UseLayoutRounding=true,SnapsToDevicePixels=true};
        root.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Skydive;component/DockTheme.xaml",UriKind.Relative)});
        TextElement.SetFontFamily(root,Face);
        root.SetResourceReference(TextElement.ForegroundProperty,"GlassInk");
        lens=new LiquidGlass{Corner=corner,ActiveGlass=glass,InkTarget=root};
        root.Children.Add(lens);
        root.Children.Add(content);
        return root;
    }

    internal static TextBlock Text(string value,double size=14,bool bold=false,bool sub=false){
        var t=new TextBlock{Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        t.SetResourceReference(TextBlock.ForegroundProperty,sub?"GlassSub":"GlassInk");
        return t;
    }
    internal static TextBlock Glyph(string glyph,double size=18){
        var t=Text(glyph,size);t.FontFamily=Symbols;t.HorizontalAlignment=HorizontalAlignment.Center;return t;
    }
    internal static FrameworkElement WindowsMark(){
        var grid=new UniformGrid{Columns=2,Rows=2,Width=17,Height=17};
        for(int i=0;i<4;i++){
            var dot=new Border{Margin=new(.65),CornerRadius=new(.65)};
            dot.SetResourceReference(Border.BackgroundProperty,"GlassInk");grid.Children.Add(dot);
        }
        return grid;
    }
    internal static Border Tile(UIElement content,double radius=17,double pad=0){
        var b=new Border{Child=content,CornerRadius=new(radius),BorderThickness=new(1),Padding=new(pad)};
        b.SetResourceReference(Border.BackgroundProperty,"GlassTile");b.SetResourceReference(Border.BorderBrushProperty,"TileEdge");return b;
    }
    internal static Button Key(string label,UIElement content,Action click,double w=double.NaN,double h=double.NaN,bool tile=false){
        var b=new Button{Content=content,Width=w,Height=h,ToolTip=label};
        if(tile){
            b.SetResourceReference(Control.BackgroundProperty,"GlassTile");
            b.SetResourceReference(Control.BorderBrushProperty,"TileEdge");
        }
        AutomationProperties.SetName(b,label);
        ToolTipService.SetInitialShowDelay(b,480);
        b.Click+=(_,_)=>click();
        return b;
    }
    internal static Button Tool(string name,string icon,Action click,double d=38)=>Key(name,Glyph(icon,17),click,d,d,true);
    internal static Border Rule(bool vertical=false)=>new(){Height=vertical?double.NaN:1,Width=vertical?1:double.NaN,
        Margin=vertical?new Thickness(7,8,7,8):new Thickness(0,12,0,12),Background=Ink("48EEEEEE")};
    internal static StackPanel Row(params UIElement[] items){
        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in items)row.Children.Add(item);return row;
    }
    internal static ScrollViewer Scroll(UIElement content)=>new(){Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,PanningMode=PanningMode.VerticalOnly};
    internal static Grid Dots(double size){
        var grid=new UniformGrid{Columns=3,Rows=3,Width=size*.57,Height=size*.57};
        for(int i=0;i<9;i++){var dot=new Ellipse{Width=size*.132,Height=size*.132};dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"GlassInk");grid.Children.Add(dot);}
        var box=new Grid{Width=size,Height=size};box.Children.Add(grid);return box;
    }
    internal static FrameworkElement Badge(UIElement mark,double size,bool dark=false){
        var tile=Tile(mark,size*.255);
        tile.Width=tile.Height=size;
        if(dark)tile.Background=Mix(117,(0,"F4535965"),(.48,"F01C1D22"),(1,"EC393944"));
        var result=new Grid{Width=size,Height=size,IsHitTestVisible=false};
        result.Children.Add(tile);
        result.Children.Add(new Border{CornerRadius=new(size*.24),Margin=new(1.3),BorderThickness=new(.9),
            BorderBrush=Mix(83,(0,"84FFFFFF"),(.32,"05FFFFFF"),(.82,"15000000"),(1,"43FFFFFF"))});
        return result;
    }

    [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory{
        [PreserveSig]int GetImage(System.Drawing.Size size,uint flags,out nint bitmap);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string path,nint bind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory factory);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint handle);
    static readonly Dictionary<string,Task<BitmapSource?>> images=new(StringComparer.OrdinalIgnoreCase);
    static readonly SemaphoreSlim iconQueue=new(3);
    static async Task<BitmapSource?> Fetch(AppEntry app)
    {
        await iconQueue.WaitAsync().ConfigureAwait(false);
        try{
            return await Task.Run(()=>{
                try{
                    var id=typeof(IShellItemImageFactory).GUID;
                    string path=app.Launch;
                    if(!path.StartsWith(@"shell:AppsFolder\",StringComparison.OrdinalIgnoreCase)){
                        if(string.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!Path.IsPathFullyQualified(path)||!File.Exists(path))path=app.Icon;
                        if(string.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!Path.IsPathFullyQualified(path))return null;
                    }
                    if(SHCreateItemFromParsingName(path,0,ref id,out var item)==0){
                        nint handle=0;
                        try{
                            if(item.GetImage(new System.Drawing.Size(72,72),4|1,out handle)==0&&handle!=0){
                                var source=Imaging.CreateBitmapSourceFromHBitmap(handle,0,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                                source.Freeze();return source;
                            }
                        }finally{if(handle!=0)DeleteObject(handle);Marshal.ReleaseComObject(item);}
                    }
                }catch{}
                return Catalog.IconOf(app);
            }).ConfigureAwait(false);
        }finally{iconQueue.Release();}
    }
    internal static FrameworkElement Icon(AppEntry app,double size)
    {
        var mark=new Grid();
        string initial=string.IsNullOrWhiteSpace(app.Name)?"•":StringInfo.GetNextTextElement(app.Name).ToUpperInvariant();
        var label=Text(initial,size*.44,true);label.HorizontalAlignment=HorizontalAlignment.Center;
        mark.Children.Add(label);
        var icon=new Image{Width=size*.86,Height=size*.86,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
        mark.Children.Add(icon);
        async void Load(object? sender,RoutedEventArgs e){
            mark.Loaded-=Load;
            try{
                string key=app.Launch+"|"+app.Icon;
                if(!images.TryGetValue(key,out var task)){
                    if(images.Count>=128){
                        foreach(var old in images.Where(p=>p.Value.IsCompleted).Take(32).Select(p=>p.Key).ToArray())images.Remove(old);
                    }
                    images[key]=task=Fetch(app);
                }
                if(await task is {} bmp){
                    icon.Source=bmp;label.Visibility=Visibility.Collapsed;
                }
            }catch{}
        }
        Load(null,new RoutedEventArgs());
        mark.Width=mark.Height=size;return mark;
    }
}
