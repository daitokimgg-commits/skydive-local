using System.Windows.Automation;
using NAudio.CoreAudioApi;

namespace Skydive;

internal sealed partial class Agent
{
    internal readonly ActionRuntime Actions=new();
    internal readonly ProjectLibrary Project=new();
    internal ActionResult? LastStep {get;private set;}
    Guid taskId;
    bool unknownWrite;
    bool CanUse(string provider)=>!prefs.SessionPaused&&provider switch{
        "project"=>prefs.AllowFileSearch&&Project.AnyConnected,
        "audio"=>prefs.AllowAudioCommands,"files"=>prefs.AllowFileSearch,
        "windows" or "apps"=>prefs.AllowDesktopCommands,_=>false
    };
    static ActionTarget WindowKey(Target w,string element="")=>new("windows",w.Exe,w.Pid,w.Hwnd,Element:element);
    static bool SafeWindow(Target w)=>w is {Alive:true,Sensitive:false,Console:false}&&
        Win.Inspect(w.Hwnd) is {Sensitive:false,Console:false} current&&current.Pid==w.Pid&&current.Exe==w.Exe;
    AppEntry? ExactApp(string name)
    {
        var key=Catalog.Alias(Language.BaseName(name));
        var learned=Apps.Learned.GetValueOrDefault(Catalog.Key(name));
        var matches=Apps.Entries.Where(a=>a.CanRun&&!a.NeedsCheck&&a.Launch.Length>0&&
            (learned!=null?a.Name==learned:a.Key==key||a.ProcessKey==key||
             key is "word" or "excel" or "powerpoint"&&(a.Key=="microsoft"+key||
             a.ProcessKey==(key=="word"?"winword":key=="powerpoint"?"powerpnt":key)))).DistinctBy(a=>a.Launch,StringComparer.OrdinalIgnoreCase).ToArray();
        if(matches.Length>1)throw new InvalidOperationException("Нашёл несколько приложений. Укажи точное название в разделе «Программы».");
        return matches.SingleOrDefault();
    }
    async Task<ActionResult?> TryCore(string input,CancellationToken cancel)
    {
        string line=input.Trim().TrimEnd('.','!').Trim();
        if(preview||insidePlan||line.Length==0||line.Length>350)return null;
        bool Match(string pattern,out string arg)
        {
            var m=Regex.Match(line,pattern,RI);arg=m.Groups[1].Value.Trim();return m.Success&&arg!="";
        }
        async Task<ActionResult> Execute(SkyOperation op,RiskClass risk,ActionTarget target,string arg,
            Func<ActionRuntime.StepContext,Task<ActionResult>> handler,int timeout=5000)
        {
            var request=ActionRequest.Create(taskId,op,risk,target,line,arg,timeout);
            return await Actions.Execute(request,()=>CanUse(target.Provider)&&(target.Provider!="project"||target.Revision==Project.Revision),handler,cancel);
        }
        if(!guide&&Match(@"^(?:открой|запусти)(?: приложение| программу)? (.+)$",out string appName)&&
           appName.Length<=70&&!Regex.IsMatch(appName,@"[:/\\]|\b(?:файл|папку|сайт|фильм|аниме|окно|видео|документ|сериал|песню|мини-пк)\b",RI)
           &&ExactApp(appName) is {} app&&!PlayerClient.IsPlayer(app.Key)&&!app.Launch.StartsWith("http",StringComparison.OrdinalIgnoreCase))
        {
            BeforeDesktop();
            Target? opened=null;
            var target=new ActionTarget("apps",app.Launch);
            var outcome=await Execute(SkyOperation.OpenApp,RiskClass.LocalWrite,target,appName,async step=>{
                if(ExactApp(appName)!=app)return ActionResult.Block("Список приложений изменился. Уточни название.");
                var matches=Win.Windows().Where(w=>Catalog.Matches(app,w)).ToArray();
                if(matches.Length>1||matches.Any(w=>!SafeWindow(w)))return ActionResult.Block("Выбери одно доступное окно приложения.");
                opened=await Catalog.Start(app,step.Token,true,()=>step.Dispatch(target),matches.SingleOrDefault());
                return opened!=null&&SafeWindow(opened)&&Catalog.Matches(app,opened)
                    ?ActionResult.Verified("Открыто «"+app.Name+"».","app-window")
                    :ActionResult.Uncertain("Окно не подтвердило запуск.");
            },10000);
            if(outcome.Success&&opened!=null){working=LastWindow=opened;if(Selected!=null)Selected=opened;}
            return outcome;
        }
        if(!guide&&Match(@"^(?:переключись на|перейди в окно) (?:окно )?(.+)$",out string windowName)&&
            !Regex.IsMatch(windowName,@"\b(?:трек|песню|вкладку|канал|монитор|следующ|предыдущ|рабочий стол)\b",RI))
        {
            var windowApp=ExactApp(windowName);
            bool Matches(Target w)=>string.Equals(w.Title.Trim(),windowName,StringComparison.OrdinalIgnoreCase)||
                Catalog.Key(w.Exe)==Catalog.Alias(windowName)||windowApp!=null&&Catalog.Matches(windowApp,w);
            var options=Win.Windows().Where(Matches).Where(SafeWindow).ToArray();
            if(options.Length!=1)return ActionResult.Block(options.Length==0?"Не нашёл открытое окно.":"Уточни заголовок. Подходит несколько окон.");
            var w=options[0];
            BeforeDesktop();
            var switched=await Execute(SkyOperation.SwitchWindow,RiskClass.LocalWrite,WindowKey(w),windowName,async step=>{
                if(!SafeWindow(w)||Win.Inspect(w.Hwnd) is not {} current||current.Title!=w.Title)return ActionResult.Block("Окно изменилось.");
                step.Dispatch(WindowKey(current));Win.Activate(current);
                for(int i=0;i<12&&Win.GetForegroundWindow()!=w.Hwnd;i++)await Task.Delay(45,step.Token);
                return SafeWindow(w)&&Win.GetForegroundWindow()==w.Hwnd?
                    ActionResult.Verified("Переключился на «"+windowName+"».","foreground-pid"):
                    ActionResult.Uncertain("Фокус не подтверждён.");
            });
            if(switched.Success){working=LastWindow=w;if(Selected!=null)Selected=w;}
            return switched;
        }
        if(Match(@"^найди (?:в проекте|во всех проектах)(?: файл| папку| документ)? (.+)$",out string local))
        {
            bool all=line.StartsWith("найди во всех проектах ",StringComparison.OrdinalIgnoreCase);
            if(!prefs.AllowFileSearch||!(all?Project.AnyConnected:Project.Connected))return ActionResult.Block("Подключи рабочую папку в настройках.");
            var target=new ActionTarget("project",local,Revision:Project.Revision);
            return await Execute(SkyOperation.ReadProject,RiskClass.Read,target,local,step=>{
                step.Check(target);
                string kind=Regex.IsMatch(line,@"^найди (?:в проекте|во всех проектах) папку ",RI)?"folder":
                    Regex.IsMatch(line,@"^найди (?:в проекте|во всех проектах) (?:файл|документ) ",RI)?"file":"either";
                var query=ProjectQuery.Parse(local,kind);
                var found=Project.Search(query,all,target.Revision,step.Token)
                    .Select(x=>x.Path+(query.Start!=null?" · "+x.Modified.ToString("dd.MM HH:mm"):"")).ToArray();
                step.Check(target);
                return Task.FromResult(found.Length==0?ActionResult.Block("В подключённом проекте совпадений нет."):
                    ActionResult.Verified((all?"В проектах\n":"В проекте\n")+string.Join("\n",found),"project-revision"));
            });
        }
        if(!guide&&Regex.IsMatch(line,@"^найди (?:файл|документ|папку) ",RI)&&WorkspaceFiles.Parse(line) is {Action:"open",Name.Length:>0} spec)
        {
            var target=new ActionTarget("files",spec.Name,Element:spec.Place);
            var window=working;
            return await Execute(SkyOperation.FindFile,RiskClass.Read,target,spec.Name,async step=>{
                string? here=FileSandbox??await Win.Sta(()=>WorkspaceFiles.ExplorerFolder(window));
                var within=WorkspaceFiles.Known(spec.Place,here,FileSandbox);
                if(spec.Place!=""&&within==null)return ActionResult.Block("Укажи полный путь к папке поиска.");
                step.Check(target);
                var found=WorkspaceFiles.Find(spec.Name,spec.Kind,within,FileSandbox,here,step.Token);
                step.Check(target);
                var actual=found.Where(f=>File.Exists(f)||Directory.Exists(f)).Take(6).ToArray();
                if(actual.Length==0)return ActionResult.Block("Не нашёл «"+spec.Name+"» в доступных папках.");
                if(actual.Length>1)return ActionResult.Block("Нашёл несколько совпадений. Уточни папку.\n"+string.Join("\n",actual));
                return ActionResult.Verified("Нашёл\n"+actual[0],"exists");
            });
        }
        if(!guide&&Regex.IsMatch(line,@"\b(?:громкост\w*|звук\w*|п?о?громче|п?о?тише)\b",RI)&&Device.Parse(line) is {Kind:"volume"} cmd)
        {
            if(!prefs.AllowAudioCommands)return ActionResult.Block("Управление звуком отключено.");
            string id=await Ui(Device.OutputId,cancel);
            return await Execute(SkyOperation.Volume,cmd.Query?RiskClass.Read:RiskClass.LocalWrite,new("audio",id),line,
                step=>Task.FromResult(Device.VerifiedSound(cmd,step)));
        }
        if(!guide&&Desk is not {IsVisible:true}&&
            Match(@"^(?:нажми|кликни|жми|щ[её]лкни)(?: на)?(?: кнопку| значок| иконку)? (.+)$",out string button)&&
            !Regex.IsMatch(button,@"^(?:сюда|тут|здесь|под курсором|\d+\s*[,; ]\s*\d+|номер \d+)$",RI))
        {
            if(!PolicyEngine.CanInvoke(input,button,insidePlan))return ActionResult.Block("Защищённую кнопку нажми вручную.");
            if(working is not {} w||!SafeWindow(w))return ActionResult.Block("Выбери одно доступное окно.");
            if(!prefs.AllowDesktopCommands)return ActionResult.Block("Команды для окон отключены.");
            BeforeDesktop();
            Hit hit;
            try{hit=await Ui(()=>Controls.Find(w,button),cancel);}
            catch(InvalidOperationException ex)when(ex.Message.StartsWith("Не вижу")&&prefs.AllowVisualFallback){return null;}
            if(hit.Risk||hit.Runtime is not {Length:>0}||hit.Custom||hit.IsEdit||!IsButton(hit))
                return ActionResult.Block("Не удалось надёжно определить безопасную кнопку. Скажи «покажи кнопку "+button+"».");
            var key=WindowKey(w,string.Join('.',hit.Runtime));
            return await Execute(SkyOperation.InvokeButton,RiskClass.LocalWrite,key,button,async step=>{
                Controls.Validate(hit);
                if(Win.Title(w.Hwnd)!=w.Title)return ActionResult.Block("Заголовок окна изменился. Уточни цель.");
                var toggle=hit.Element.TryGetCurrentPattern(TogglePattern.Pattern,out var t)?(TogglePattern)t:null;
                var selection=hit.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var s)?(SelectionItemPattern)s:null;
                var was=toggle?.Current.ToggleState;
                bool? selected=selection?.Current.IsSelected;
                await pointer.Dispatcher.InvokeAsync(()=>Travel(w,hit.Spot,false,step.Token)).Task.Unwrap();
                step.Token.ThrowIfCancellationRequested();
                Controls.Invoke(hit,drive,step.Token,()=>{
                    if(!SafeWindow(w)||Win.Title(w.Hwnd)!=w.Title)throw new InvalidOperationException("Окно изменилось.");
                    Controls.Validate(hit);
                    step.Dispatch(WindowKey(w,string.Join('.',hit.Element.GetRuntimeId())));
                });
                for(int i=0;i<6;i++)
                {
                    await Task.Delay(60,step.Token);
                    if(!SafeWindow(w))break;
                    if(toggle!=null&&toggle.Current.ToggleState!=was||selected==false&&selection!.Current.IsSelected)
                        return ActionResult.Verified("Нажал «"+hit.Label+"».","control-state");
                    if(toggle==null&&selection==null)break;
                }
                return ActionResult.Uncertain("Передал нажатие. Приложение не подтвердило результат. Проверь его вручную.");
            },8000);
        }
        if(Desk is not {IsVisible:true}&&Match(@"^(?:покажи(?: где)?|подсвети|найди) (?:кнопку|значок|иконку) (.+)$",out string label))
        {
            if(working is not {} w||!SafeWindow(w))return ActionResult.Block("Выбери доступное окно, в котором нужно показать кнопку.");
            BeforeDesktop();
            return await Execute(SkyOperation.ShowButton,RiskClass.Read,WindowKey(w),label,async step=>{
                Hit? hit=null;
                try{hit=Controls.Find(w,label);}catch(InvalidOperationException)when(!Controls.Secure(label)){}
                // Only request pixels after semantic lookup, and only on the UI thread.
                if(hit==null&&prefs.AllowVisualFallback)
                    hit=await pointer.Dispatcher.InvokeAsync(()=>Locate(w,label,step.Token)).Task.Unwrap();
                if(hit==null)return ActionResult.Block("Не вижу однозначной кнопки. Уточни название или положение.");
                Controls.Validate(hit);step.Check(WindowKey(w));
                await pointer.Dispatcher.InvokeAsync(async ()=>{
                    step.Token.ThrowIfCancellationRequested();
                    await Travel(w,hit.Spot,true,step.Token);
                    pointer.Finish(true,"Здесь");
                }).Task.Unwrap();
                Controls.Validate(hit);
                return ActionResult.Verified("Вот «"+hit.Label+"».","visible-uia");
            },9000);
        }
        return null;
    }

    string FinishStep(ActionResult result)
    {
        LastStep=result;
        if(!result.Success)
        {
            Failed(result.Message);
            if(result.Status==StepStatus.Unknown)
            {
                unknownWrite=true;retryAllowed=false;retryRequest="";lastRequest="";
            }
        }
        else unknownWrite=false;
        return result.Message;
    }
}

internal static partial class Device
{
    internal static string OutputId()
    {
        using var e=new MMDeviceEnumerator();using var dev=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        return dev.ID;
    }
    internal static ActionResult VerifiedSound(Command command,ActionRuntime.StepContext step)
    {
        using var e=new MMDeviceEnumerator();using var dev=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var target=new ActionTarget("audio",dev.ID);
        step.Check(target);
        var v=dev.AudioEndpointVolume;
        int Level()=>(int)Math.Round(v.MasterVolumeLevelScalar*100);
        int expected=Level();
        if(!command.Query)
        {
            expected=TargetLevel(expected,command);
            step.Dispatch(target);
            v.MasterVolumeLevelScalar=expected/100f;
            if(expected>0&&v.Mute){step.Check(target);v.Mute=false;}
        }
        int actual=Level();
        if(OutputId()!=dev.ID||Math.Abs(actual-expected)>1||(!command.Query&&expected>0&&v.Mute))
            return ActionResult.Uncertain("Не удалось проверить громкость.");
        return ActionResult.Verified($"Громкость {actual}%."+(v.Mute?" Сейчас звук выключен.":""),"endpoint-readback");
    }
}
