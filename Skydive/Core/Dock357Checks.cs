using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Skydive;

internal static partial class Diagnostics
{
    [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]static extern nint GetThreadDesktop(uint thread);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformationW(nint h,int index,StringBuilder buffer,int length,out uint bytes);

    internal static bool IsolatedDockDesktop()
    {
        var name=new StringBuilder(128);
        return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()),2,name,256,out _)&&
            Regex.IsMatch(name.ToString(),@"^SkyQA[a-f0-9]{12}$");
    }
    static async Task Dock357Checks()
    {
        Paths.Trial=true;
        var key=new WinTap();
        foreach(int vk in new[]{0x5B,0x5C}){
            Require(!key.Change(vk,true)&&!key.Change(vk,true)&&key.Change(vk,false)&&!key.Change(vk,false),"single Win key and auto-repeat "+vk);
            foreach(int other in new[]{0x45,0x44,0x52,0x09,0x10,0x58,0x20}){
                key.Change(vk,true);key.Change(other,true);key.Change(other,false);
                Require(!key.Change(vk,false),"Win chord passed through "+vk+"/"+other);
            }
            key.Change(vk,true,true);
            Require(!key.Change(vk,false),"modifier held before Win");
        }
        key.Change(0x5B,true);key.Change(0x5C,true);
        Require(!key.Change(0x5B,false)&&!key.Change(0x5C,false),"two Win keys are not a tap");
        var mode=new DockVisibility();
        bool Show(long ms,bool hide=true,bool game=false,bool edge=false,bool inside=false,bool menu=false)=>
            mode.Visible(ms,hide,game,edge,inside,menu);
        Require(Show(0,false)&&!Show(0),"pinned and hidden modes");
        Require(Show(100,edge:true)&&Show(400)&&Show(900,inside:true)&&Show(1490,menu:true)&&!Show(2250),"edge, pointer and menu delay hiding");
        Require(!Show(2260,false,true,true,true,true),"games override edge and pinned mode");
        mode.Invoke(2300);
        Require(Show(2301,game:true)&&Show(2460,game:true,menu:true)&&!Show(3300,game:true),"Win temporarily opens over a game and returns to play");
        mode.Reset();
        var monitor=new System.Drawing.Rectangle(0,0,1920,1080);
        Require(DockVisibility.GameEdge(new(0,1079),monitor)&&DockVisibility.GameEdge(new(1919,1078),monitor)&&
            !DockVisibility.GameEdge(new(150,1077),monitor)&&!DockVisibility.GameEdge(new(1920,1079),monitor),"bottom two pixels across primary monitor only");
        Require(!Show(10,game:true,edge:true)&&!Show(95,game:true)&&!Show(320,game:true,edge:true),"quick brush does not open or accumulate");
        Require(!Show(490,game:true,edge:true)&&Show(575,game:true,edge:true),"dwell at bottom during gameplay reveals dock");
        Require(Show(985,game:true,inside:true)&&Show(1650,game:true,menu:true)&&!Show(2500,game:true),"dock stays for pointer and menu then retreats");
        mode.Reset();mode.Invoke(3000);
        Require(Show(3100,edge:true)&&Show(3950,inside:true)&&!Show(4150,game:true),"old hover cannot defeat a subsequent game");
        Require(DockVisibility.GameName("cs2",[])&&DockVisibility.GameName("RobloxPlayerBeta",[])&&
            !DockVisibility.GameName("Steam",[])&&!DockVisibility.GameName("chrome",[]),"recognize games without hiding over their launchers");
        Require(DockVisibility.GameName("customGame",[new("Game","game.exe","customGame.exe",SourceKind.Epic)]),"catalog based game recognition");
        Require(DockInventory.Listable(true,0,0)&&!DockInventory.Listable(false,1,1),"minimized windows remain visible");
        var a=new Target(123,456,"demo","old");
        var b=new Target(5,6,"second","window");
        Require(DockInventory.LayoutKey([a,b])==DockInventory.LayoutKey([b,a with {Title="new"}]),"stable order when switching or updating a title");
        Require(DockInventory.LayoutKey([a])!=DockInventory.LayoutKey([a with {Pid=2}]),"detect stale handles");
        Require(!DockInventory.Matches(new("Диск D","D:\\","explorer.exe",SourceKind.Menu),new(0,0,"explorer","Проводник")),"folder shortcuts are not arbitrary Explorer windows");
        using var lease=new TaskbarLease();
        Require(!await lease.Acquire(()=>throw new InvalidOperationException()),"portable sessions never take over the shell");
        if(!IsolatedDockDesktop()){Note("SKIP live window checks require a private SkyQA desktop");return;}

        static async Task<bool> Wait(Func<bool> done,int ms=2500){
            var timer=Stopwatch.StartNew();
            while(!done()&&timer.ElapsedMilliseconds<ms)await Task.Delay(30);
            return done();
        }
        string path=Environment.ProcessPath!;
        Process Child()=>Process.Start(new ProcessStartInfo(path,"--test-window"){UseShellExecute=false,CreateNoWindow=true})!;
        async Task<Target> Find(Process child){
            Target? target=null;
            bool found=await Wait(()=>(target=DockInventory.Windows().FirstOrDefault(w=>w.Pid==child.Id&&w.Title.StartsWith("Sky UI test")) )!=null,7000);
            Require(found,"child discovered on isolated desktop");
            return target!;
        }
        using(var child=Child()){
            var target=await Find(child);
            Require(!DockInventory.RequestClose(target with {Pid=Environment.ProcessId})&&!child.HasExited,"reused window never closed");
            Win.ShowWindowAsync(target.Hwnd,6);
            Require(await Wait(()=>Win.IsIconic(target.Hwnd))&&DockInventory.Windows().Any(t=>t.Hwnd==target.Hwnd),"real minimized child listed");
            var focused=await DockInventory.Activate(target,false,default);
            Require(await Wait(()=>!Win.IsIconic(target.Hwnd)),"real minimized child restored");
            Note("Private desktop foreground="+focused);
            Require(DockInventory.RequestClose(target)&&await Wait(()=>child.HasExited),"normal close via WM_CLOSE");
        }
        // The QA launcher uses a distinct test-host filename so the production
        // exclusions for Sky and other system processes stay in force.
        if(Path.GetFileNameWithoutExtension(path)=="SkyDockFixture357"){
            foreach(bool graceful in new[]{true,false}){
                using var child=Child();
                var target=await Find(child);
                var app=new AppEntry("Fixture",path,path,SourceKind.Portable);
                Win.ShowWindowAsync(target.Hwnd,0);
                Require(await Wait(()=>!Win.IsWindowVisible(target.Hwnd)),"fixture hidden");
                var items=await Task.Run(()=>DockInventory.BackgroundApps([app],DockInventory.Windows(),default));
                var item=items.SingleOrDefault(x=>x.Pid==child.Id);
                Require(item!=null&&item.Window==target.Hwnd,"background discovered with hidden window");
                var row=item!;
                Require(!DockInventory.CloseParked(row with {Started=1},true)&&!child.HasExited,"stale identity rejected");
                if(graceful){
                    Require(DockInventory.CloseParked(row,false)&&await Wait(()=>child.HasExited),"hidden child closed normally");
                }else{
                    Win.ShowWindowAsync(target.Hwnd,4);
                    Require(await Wait(()=>Win.IsWindowVisible(target.Hwnd))&&!DockInventory.CloseParked(row,true)&&!child.HasExited,"newly visible child not terminated");
                    Win.ShowWindowAsync(target.Hwnd,0);
                    Require(await Wait(()=>!Win.IsWindowVisible(target.Hwnd)),"child hidden again");
                    row=row with {Window=0};
                    Require(!DockInventory.CloseParked(row,false)&&!child.HasExited,"no process exit before confirmation");
                    Require(await Task.Run(()=>DockInventory.CloseParked(row,true))&&child.HasExited,"confirmed windowless fixture exits");
                }
            }
        }
        using var controller=new Controller(true);
        var prefs=controller.Settings;
        prefs.DockEnabled=true;prefs.DockReplacesBar=false;prefs.DockAutoHide=false;prefs.Glass=true;
        using var dock=new SkyDock(controller);
        var current=Application.Current.Windows.Count;
        try{
            LiquidGlass.Calm=false;
            dock.Sync();
            await Task.Delay(380);
            Require(dock.IsVisible&&dock.Bar.Height==57&&dock.Bar.Opacity>.99,"compact bar visible");
            var rowButtons=DockChildren<Button>(dock.Bar).Where(x=>x.IsVisible).ToArray();
            var cursor=RowGlide.Follow(rowButtons.First());
            Require(cursor!=null&&cursor.Destination.Width>20&&!cursor.IsHitTestVisible,"dock has one click-through selection marker");
            var x0=cursor!.Current.Left;
            Require(ReferenceEquals(cursor,RowGlide.Follow(rowButtons.Last())),"same marker follows buttons on the same row");
            double goal=cursor.Destination.Left;
            if(!Motion.CalmNow){
                await Task.Delay(115);
                var x1=cursor.Current.Left;
                Require(goal>x1&&x1>x0,"marker travels across the row without jumping to the destination");
                RowGlide.Follow(rowButtons[1]);
                Require(Math.Abs(cursor.Current.Left-x1)<.25,"rapid retarget starts from the actual animated position");
            }
            Require(await Wait(()=>Math.Abs(cursor.Current.Left-cursor.Destination.Left)<.1),"selection marker settles on the correct icon");
            if(Path.GetFileNameWithoutExtension(path)=="SkyDockFixture357"){
                string shortcut=Paths.Data("Тест панели Sky 357.lnk");
                await Win.Sta(()=>{
                    var shell=Agent.NewShellLink();
                    try{
                        var link=(Agent.ILink)shell;
                        link.SetPath(path);
                        link.SetArguments("--test-window-isolated");
                        link.SetWorkingDirectory(AppContext.BaseDirectory);
                        ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Save(shortcut,true);
                        return true;
                    }finally{Marshal.FinalReleaseComObject(shell);}
                });
                Require(string.Equals(await Win.Sta(()=>Catalog.LinkFile(shortcut)),path,StringComparison.OrdinalIgnoreCase),"Unicode .lnk and target path preserved");
                var fixture=new AppEntry("Sky QA 357",shortcut,path,SourceKind.Menu);
                dock.Pins=[fixture];dock.All=[fixture];dock.Rebuild(1200);
                dock.UpdateLayout();
                var start=DockChildren<Button>(dock.Bar).First(x=>AutomationProperties.GetName(x)==fixture.Name);
                var recording=new List<(DockFlight view,double p,System.Windows.Media.Imaging.RenderTargetBitmap image)>();
                void Capture(object? sender,EventArgs args){
                    if(Application.Current.Windows.OfType<DockFlight>().FirstOrDefault() is not {} view||
                       !view.IsLoaded||view.Fraction is <.04 or >.96||view.Content is not Grid panel||
                       panel.ActualWidth<10||recording.Count>24)return;
                    if(recording.Count>0&&recording[^1].view==view&&Math.Abs(recording[^1].p-view.Fraction)<.16)return;
                    var snap=new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1,(int)(view.Width*.52)),
                        Math.Max(1,(int)(view.Height*.52)),49.92,49.92,System.Windows.Media.PixelFormats.Pbgra32);
                    snap.Render(panel);snap.Freeze();recording.Add((view,view.Fraction,snap));
                }
                System.Windows.Media.CompositionTarget.Rendering+=Capture;
                try{
                start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Target? launched=null;
                Require(await Wait(()=>(launched=DockInventory.Windows().FirstOrDefault(w=>w.Exe=="SkyDockFixture357"&&w.Title.StartsWith("Sky UI test")))!=null,7000),"real dock click launches a .lnk with arguments");
                var started=launched!;
                using var owner=Process.GetProcessById(started.Pid);
                void DesktopButton(string label){
                    dock.Toggle("windows");
                    var menuWindow=Application.Current.Windows.OfType<Window>().Single(w=>w.IsVisible&&w.Title=="Sky · Окна");
                    menuWindow.UpdateLayout();
                    DockChildren<Button>(menuWindow).First(x=>AutomationProperties.GetName(x)==label)
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                DesktopButton("Показать рабочий стол");
                Require(await Wait(()=>Win.IsIconic(started.Hwnd)),"show desktop minimizes test window");
                DesktopButton("Вернуть окна");
                Require(await Wait(()=>!Win.IsIconic(started.Hwnd)),"restore previously minimized test window");
                Win.ShowWindowAsync(started.Hwnd,6);
                Require(await Wait(()=>Win.IsIconic(started.Hwnd)),"minimize before dock restore");
                dock.SelectWindow(started);
                var stream=Application.Current.Windows.OfType<DockFlight>().SingleOrDefault();
                Note("DWM slices before restore: "+(stream?.Streams??0));
                if(stream!=null)Require(Win.IsIconic(started.Hwnd),"flight starts before window shows");
                Require(await Wait(()=>!Win.IsIconic(started.Hwnd)),"restore through dock");
                await Task.Delay(150);
                Require(!Application.Current.Windows.OfType<DockFlight>().Any(),"no second overlay after restore");
                dock.TrackExit([started]);
                Require(string.Equals(owner.MainModule?.FileName,path,StringComparison.OrdinalIgnoreCase)&&CloseWindow.Try(started,out _)
                    &&await Wait(()=>owner.HasExited),"close only the window launched from the dock");
                await Task.Delay(480);
                }finally{System.Windows.Media.CompositionTarget.Rendering-=Capture;}
                int track=0;
                foreach(var group in recording.GroupBy(r=>r.view)){
                    ++track;
                    Note($"Motion {track} closing={group.Key.ClosingFlight}, drawn={group.Key.DrawnFrames}, maxGap={group.Key.MaxGapMs:0.0}ms, samples={group.Count()}");
                    foreach(var sample in group){
                        var codec=new System.Windows.Media.Imaging.PngBitmapEncoder();
                        codec.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sample.image));
                        using var dest=File.Create(Paths.Data($"motion-{track}-{sample.p*100:000}.png"));codec.Save(dest);
                    }
                    Require(group.Count()>=2&&group.Key.DrawnFrames>=4,"visible intermediate animation frames");
                }
                if(!Motion.CalmNow)Require(track==3&&recording.Last().view.ClosingFlight,
                    "one launch, one restore and one verified close transition");
            }
            dock.SetAutoHide();
            Require(await Wait(()=>!dock.IsVisible),"chevron hides the live bar");
            dock.InvokeMenu();
            Require(dock.IsVisible&&dock.queryBox!=null,"Win action restores launcher");
            dock.InvokeMenu();
            Require(await Wait(()=>!dock.IsVisible&&dock.queryBox==null),"second Win dismisses launcher and bar");
            dock.SetAutoHide();
            Require(dock.IsVisible&&!prefs.DockAutoHide,"pin restores the dock");
            if(!Motion.CalmNow){
                dock.Toggle("calendar");
                var page=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="Sky · Календарь");
                var body=(Grid)page.Content;
                Require(body.Clip!=null&&body.Clip.Bounds.Width<58,"first layout is clipped to the trigger");
                await Task.Delay(105);
                double between=body.Clip?.Bounds.Width??body.ActualWidth;
                dock.Toggle("calendar");
                Require(body.Clip==null||Math.Abs(between-body.Clip.Bounds.Width)<.1,"reversing mid-animation has no contour jump");
                Note("Intermediate width "+between.ToString("0.#"));
                Require(await Wait(()=>!page.IsVisible),"reverse finishes and closes");
            }else Note("SKIP hardware motion because reduced motion is enabled");
            for(int i=0;i<3;i++){
                foreach(var id in new[]{"apps","controls","windows","calendar","notices"}){
                    dock.Toggle(id);
                    await Task.Delay(65);
                    dock.Toggle(id);
                    await Task.Delay(20);
                }
            }
            Require(await Wait(()=>Application.Current.Windows.Count<=current),"rapid menu switches release all windows");
            prefs.SessionPaused=true;dock.Sync();
            Require(!dock.IsVisible,"session pause removes bar");
            prefs.SessionPaused=false;dock.Sync();
            Require(dock.IsVisible,"session resume restores bar");
            dock.InvokeMenu();
            await Task.Delay(520);
            var menu=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.Title=="Sky · Приложения"&&w.IsVisible);
            Require(menu?.Content is Grid g&&g.Clip==null&&g.Opacity>.99,"animation finishes without residual clip");
            dock.InvokeMenu();
            Require(await Wait(()=>Application.Current.Windows.Count<=current),"closed launcher released");
        }finally{
            dock.Dispose();controller.Studio.ClosingNow=true;controller.Studio.Close();controller.Island.Close();controller.Pointer.Close();
        }
    }
}
