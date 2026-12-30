using NAudio.CoreAudioApi;
namespace Skydive;

internal sealed record AppLevel(string App,int? Percent)
{
    static readonly string amount=@"(?:\d{1,3}|(?:"+Device.SpokenLevels+@")(?: (?:"+Device.SpokenLevels+@"))?)";
internal static bool Specific(string line)=>Regex.IsMatch(line,@"\b(?:громкост[ьи]|звук|тише|громче) (?:в|у|для)\s+|\b(?:в|у|для) \S+ (?:громкост[ьи]|звук|тише|громче)\b",Language.I);
internal static AppLevel? Parse(string input)
    {
        string line=input.Trim().TrimEnd('.','!','?');
        line=Regex.Replace(line,@"^(?:(?:сделай|поставь|установи|выстави|убавь|прибавь|уменьши|увеличь) )?(?:в |у |для )(.{2,36}?) (?:звук|громкость) (?:на |до )?","громкость в $1 ",Language.I);
        line=Regex.Replace(line,@"^(?:сделай|поставь|выстави|установи|уменьши|увеличь|убавь|прибавь) (?:звук (?:в |у |для )?|в |у |для )(.+?) (?:до |на )?("+amount+@")(?:\s*%| процент(?:ов|а)?)?$","громкость в $1 на $2",Language.I);
        line=Regex.Replace(line,@"^громкость (?:на |до )?("+amount+@")\s*%? (?:в|у|для) (.+)$","громкость в $2 на $1",Language.I);
        var set=Regex.Match(line,@"^(?:(?:поставь|установи|сделай) )?громкость (?:в |у |для )?(.+?) (?:на |до )?("+amount+@")(?:\s*(?:%|процент(?:ов|а)?))?$",Language.I);
        var read=Regex.Match(line,@"^(?:покажи|какая|проверь) громкость (?:в |у |для )(.+)$",Language.I);
        string name=(set.Success?set:read).Groups[1].Value.Trim();
        if(name.Length is <2 or >55||Device.TryLevel(name,out _)||Regex.IsMatch(name,@"^(?:на|до|компьютера|пк|системы|звука|системную|общую|динамиков)$",Language.I))return null;
        if(!set.Success)return new(name,null);
return Device.TryLevel(set.Groups[2].Value,out int percent)?new(name,percent):null;
    }
    internal static string Executable(string app)
    {
        string key=Catalog.Key(app);
        return key switch{
            "хром" or "хроме" or "гуглхром" or "гуглхроме" or "googlechrome"=>"chrome",
            "дискорд" or "дискорда" or "дискорде" or "дискорте"=>"discord",
            "телеграм" or "телеграме" or "телеграма" or "телеге"=>"telegram",
            "кс" or "кс2" or "ксго" or "ксдва" or "cs" or "counterstrike2"=>"cs2",
            "яндексбраузер" or "яндексбраузере"=>"browser",
            "стим" or "стима" or "стиме"=>"steam",
            "эдж" or "эдже" or "edge" or "microsoftedge"=>"msedge",
            "спотифай" or "спотифае"=>"spotify",
            "фаерфокс" or "файрфоксе"=>"firefox",
            _=>key
        };
    }
}

internal interface IAppMixer
{
    ActionTarget[] Targets(string app);
    ActionResult Apply(ActionTarget target,AppLevel cmd,ActionRuntime.StepContext step);
}

internal sealed class AppMixer:IAppMixer
{
    static IEnumerable<(ActionTarget Key,string Name,SimpleAudioVolume Volume)> Sessions(MMDevice output,bool activeOnly)
    {
        var list=output.AudioSessionManager.Sessions;
        for(int i=0;i<list.Count;i++)
        {
            using var session=list[i];
            if(session.IsSystemSoundsSession||session.State==NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired||
                activeOnly&&session.State!=NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)continue;
            int pid=(int)session.GetProcessID;
            if(pid<=0||pid==Environment.ProcessId)continue;
            string name;
            try{using var process=Process.GetProcessById(pid);name=process.ProcessName;}
            catch(Exception e)when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){continue;}
            string id=session.GetSessionInstanceIdentifier;
            if(string.IsNullOrEmpty(id))continue;
            yield return(new("audio-app",output.ID,pid,Element:id),name,session.SimpleAudioVolume);
        }
    }
    static IEnumerable<(ActionTarget Key,SimpleAudioVolume Volume)> Locate(MMDevice output,string app)
    {
        var exe=AppLevel.Executable(app);
        return Sessions(output,true).Where(x=>exe.Length!=0&&Catalog.Key(x.Name)==exe).Select(x=>(x.Key,x.Volume));
    }
    internal sealed record Row(ActionTarget Target,string Name,int Level,bool Muted);
    internal static Row[] Read()
    {
        using var e=new MMDeviceEnumerator();using var output=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        return Sessions(output,false).Select(x=>new Row(x.Key,x.Name,(int)Math.Round(x.Volume.Volume*100),x.Volume.Mute))
            .OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Target.Pid).Take(64).ToArray();
    }
    internal static bool Set(Row row,int? level,bool? muted)
    {
        if(level is <0 or >100)return false;
        using var e=new MMDeviceEnumerator();using var output=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        if(output.ID!=row.Target.Key)return false;
        foreach(var (key,name,volume) in Sessions(output,false)){
            if(key!=row.Target||name!=row.Name)continue;
            if(level.HasValue)volume.Volume=level.Value/100f;
            if(muted.HasValue)volume.Mute=muted.Value;
            return (!level.HasValue||Math.Abs(volume.Volume*100-level.Value)<=1)&&(!muted.HasValue||volume.Mute==muted);
        }
        return false;
    }
    public ActionTarget[] Targets(string app)
    {
        using var e=new MMDeviceEnumerator();using var output=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        return Locate(output,app).Select(x=>x.Key).Take(2).ToArray();
    }
    public ActionResult Apply(ActionTarget target,AppLevel cmd,ActionRuntime.StepContext step)
    {
        using var e=new MMDeviceEnumerator();using var output=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        if(output.ID!=target.Key)return ActionResult.Block("Сменилось устройство вывода.");
        foreach(var (key,control) in Locate(output,cmd.App))
        {
            step.Check(key);
            if(cmd.Percent is int percent)
            {
                if(percent is <0 or >100)return ActionResult.Block("Укажи громкость от 0 до 100%.");
                if(!Targets(cmd.App).SequenceEqual(new[]{target}))return ActionResult.Block("Сеанс приложения изменился.");
                step.Dispatch(key);
                control.Volume=percent/100f;
            }
            int level=(int)Math.Round(control.Volume*100);
            if(!Targets(cmd.App).SequenceEqual(new[]{target})||cmd.Percent is int requested&&Math.Abs(level-requested)>1)
                return ActionResult.Uncertain("Не удалось проверить громкость приложения.");
            return ActionResult.Verified($"{cmd.App} · {level}%"+(control.Mute?" · звук отключён":""),"audio-session-readback");
        }
        return ActionResult.Block("Звуковой сеанс завершился.");
    }
}

internal sealed partial class Agent
{
    internal IAppMixer Mixer=new AppMixer();
    internal async Task<ActionResult?> AppSound(string line,CancellationToken cancel)
    {
        var cmd=AppLevel.Parse(line);
        if(cmd==null)return AppLevel.Specific(line)&&Regex.IsMatch(line,@"^(?:поставь|установи|сделай|покажи|какая|проверь|громкост[ьи]|звук|тише|громче|убавь|прибавь|уменьши|увеличь|в|у|для)\b",Language.I)?ActionResult.Block("Скажи, например, «громкость в Хроме на тридцать пять процентов». Общая громкость не изменена."):null;
        if(!prefs.AllowAudioCommands)return ActionResult.Block("Управление звуком отключено.");
        if(cmd.Percent>100)return ActionResult.Block("Укажи громкость от 0 до 100%.");
        if(preview||guide)return ActionResult.Verified(cmd.Percent is {} n?$"Изменить громкость {cmd.App} до {n}%.":"Узнать громкость "+cmd.App+".","preview");
        var options=await Ui(()=>Mixer.Targets(cmd.App),cancel);
        if(options.Length!=1)return ActionResult.Block(options.Length==0?
            "Нет активного звука у «"+cmd.App+"». Общую громкость не менял.":"У приложения несколько звуковых сеансов. Общую громкость не менял.");
        var request=ActionRequest.Create(taskId,SkyOperation.AppVolume,cmd.Percent==null?RiskClass.Read:RiskClass.LocalWrite,options[0],line,cmd.App);
        return await Actions.Execute(request,()=>prefs.AllowAudioCommands&&!prefs.SessionPaused,
            step=>Task.FromResult(Mixer.Apply(options[0],cmd,step)),cancel);
    }
}
