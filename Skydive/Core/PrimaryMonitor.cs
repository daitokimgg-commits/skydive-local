using System.Windows;
using Forms=System.Windows.Forms;
namespace Skydive;

internal sealed partial class Agent
{
    internal static string? MoveName(string text)
    {
        var match=Regex.Match(text.Trim().TrimEnd('.','!'),@"^(?:выведи|покажи|перенеси|перемести|перетащи) (?:мне )?(?:окно )?(.{1,110}?) (?:окно )?на (?:главный|основной) (?:экран|монитор)$",Language.I);
        if(!match.Success||!PolicyEngine.Direct(text))return null;
        var name=match.Groups[1].Value.Trim();
        return name.ToLowerInvariant() is "окно" or "это" or "активное"?"":name;
    }
    internal static Rect PrimaryBounds(Rect bounds,Rect area)
    {
        if(area.IsEmpty||bounds.IsEmpty||area.Width<=0||area.Height<=0)throw new InvalidOperationException("Нет размеров окна.");
        var width=Math.Round(Math.Clamp(bounds.Width,Math.Min(260,area.Width),area.Width));
        var height=Math.Round(Math.Clamp(bounds.Height,Math.Min(180,area.Height),area.Height));
        return new Rect(Math.Round(area.X+(area.Width-width)/2),Math.Round(area.Y+(area.Height-height)/2),width,height);
    }
    internal static Target[] MatchingWindows(IEnumerable<Target> windows,string name,AppEntry? app)
    {
        var viable=windows.Where(w=>!w.Sensitive&&!w.Console&&w.Pid!=Environment.ProcessId).ToArray();
        var titles=viable.Where(w=>w.Title.Trim().Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(titles.Length>0)return titles;
        var key=Catalog.Alias(name);
        string alias=key switch{
            "word"=>"winword","powerpoint"=>"powerpnt","блокнот"=>"notepad","хром"=>"chrome","дискорд"=>"discord",
            "телеграм"=>"telegram","браузер"=>"browser",_=>key
        };
        return viable.Where(w=>Catalog.Key(w.Exe)==alias||alias=="browser"&&w.Exe.ToLowerInvariant() is "chrome" or "msedge" or "firefox" or "browser"||
            app!=null&&Catalog.Matches(app,w)).ToArray();
    }
    async Task<ActionResult?> MovePrimary(string text,CancellationToken cancel)
    {
        if(MoveName(text) is not {} name)return null;
        if(!prefs.AllowDesktopCommands||prefs.SessionPaused||insidePlan)return ActionResult.Block("Доступ к окнам приостановлен.");
        if(preview||guide)return ActionResult.Verified("На главный экран · "+(name.Length>0?name:"активное окно"),"preview");
        var windows=name.Length>0?MatchingWindows(Win.Windows(),name,ExactApp(name)):working!=null?[working]:Array.Empty<Target>();
        if(windows.Length!=1)return ActionResult.Block(windows.Length>1?"Нашёл несколько окон. Назови точный заголовок.":"Не нашёл открытое окно.");
        var target=windows.Single();
        if(!SafeWindow(target)||target.Pid==Environment.ProcessId)return ActionResult.Block("Не могу переместить это окно.");
        var monitor=Forms.Screen.PrimaryScreen;
        if(monitor==null)return ActionResult.Block("Windows не указала основной монитор.");
        var display=monitor.DeviceName;
        var key=WindowKey(target,display);
        var request=ActionRequest.Create(taskId,SkyOperation.PrimaryMonitor,RiskClass.LocalWrite,key,text,text,6000);
        BeforeDesktop();
        return await Actions.Execute(request,()=>CanUse("windows"),async step=>{
            bool safe()=>SafeWindow(target)&&Win.Inspect(target.Hwnd)?.Title==target.Title&&Forms.Screen.PrimaryScreen?.DeviceName==display;
            if(!safe())return ActionResult.Block("Окно или экран изменились.");
            var area=monitor.WorkingArea;
            var primary=new Rect(area.X,area.Y,area.Width,area.Height);
            bool max=IsZoomed(target.Hwnd);
            step.Dispatch(key);
            if(max||Win.IsIconic(target.Hwnd)){
                Win.ShowWindowAsync(target.Hwnd,9);
                for(int i=0;i<16&&(IsZoomed(target.Hwnd)||Win.IsIconic(target.Hwnd));i++)await Task.Delay(45,step.Token);
                if(!safe()||IsZoomed(target.Hwnd)||Win.IsIconic(target.Hwnd))return ActionResult.Uncertain("Окно не восстановилось.");
            }
            step.Check(key);
            if(!safe())return ActionResult.Uncertain("Окно изменилось.");
            var original=target.Bounds;
            var bounds=PrimaryBounds(original,primary);
            if(!Place(target,bounds))return ActionResult.Uncertain("Windows не подтвердила перенос.");
            oldLayout.Clear();oldLayout.Add((target,original,max));
            await Task.Delay(130,step.Token);step.Check(key);
            if(!safe())return ActionResult.Uncertain("Окно изменилось после переноса.");
            if(max)Win.ShowWindowAsync(target.Hwnd,3);
            Win.Activate(target);
            for(int i=0;i<16;i++){
                await Task.Delay(55,step.Token);
                if(!safe())break;
                if(Forms.Screen.FromHandle(target.Hwnd).DeviceName==display&&Win.GetForegroundWindow()==target.Hwnd&&!Win.IsIconic(target.Hwnd)&&(!max||IsZoomed(target.Hwnd)))
                    return ActionResult.Verified("Окно на главном экране. Для отмены скажи «верни окна».","monitor-and-foreground");
            }
            return ActionResult.Uncertain("Не удалось подтвердить положение или фокус окна.");
        },cancel);
    }
}
