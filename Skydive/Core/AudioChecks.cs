namespace Skydive;

internal static partial class Diagnostics
{
sealed class TestMixer:IAppMixer
{
internal ActionTarget Active=new("audio-app","test-device",123,Element:"session-1");
internal int Count=1,Level=70,Writes,Queries;
internal bool Changed;
public ActionTarget[] Targets(string app)
{
Queries++;
return Enumerable.Repeat(Active,Count).ToArray();
}
public ActionResult Apply(ActionTarget target,AppLevel cmd,ActionRuntime.StepContext step)
{
var current=Changed?Active with{Element="new-session"}:Active;
step.Check(current);
if(cmd.Percent is int percent){step.Dispatch(current);Writes++;Level=percent;}
return ActionResult.Verified($"{cmd.App} · {Level}%","synthetic");
}
}
static async Task MixerChecks()
{
var scheduler=new MediaSignals();
bool Tick(long t)=>scheduler.TryStart(t,false,true,true);
Require(Tick(0)&&!Tick(600)&&!Tick(6000)&&Tick(6500),"player no continuous metadata refresh");
for(int i=0;i<1000;i++)scheduler.Changed();
Require(!Tick(6600)&&Tick(6680)&&!Tick(6900),"coalesce event storm");
scheduler.Changed();
Require(Tick(7000),"deferred event preserved");
Require(scheduler.TryStart(7010,true,true,true),"manual command can refresh");
scheduler.Failed(7050);scheduler.Changed();
Require(!Tick(17000)&&Tick(19050),"bounded outage retry");
var track=new Track("Title","Artist","Test",true,false,23,27,null,default);
Require(MediaSignals.Advance(track,500,1.5).Seconds==23.75,"interpolated playback position");
Require(MediaSignals.Advance(track,5000,1).Seconds==27,"duration guard");
Require(MediaSignals.Advance(track with{Playing=false},1000,1).Seconds==23,"paused track stable");
var p=new SkyPointer();
var mixer=new TestMixer();
var settings=new Settings();
var a=new Agent(settings,p){Mixer=mixer};
try
{
Require(AppLevel.Parse("установи громкость на 45%")==null&&AppLevel.Parse("громкость тридцать пять")==null,"global levels stay separate");
Require(AppLevel.Parse("громкость в хроме на тридцать пять процентов") is {App:"хроме",Percent:35},"spoken app level");
Require(AppLevel.Parse("поставь звук в кс на 25%") is {App:"кс",Percent:25}&&AppLevel.Executable("кс")=="cs2","game volume by application");
Require(AppLevel.Parse("громкость 40% в телеграме") is {App:"телеграме",Percent:40},"level before app");
Require(AppLevel.Executable("Хроме")=="chrome"&&AppLevel.Executable("Дискорде")=="discord","app aliases");
var reply=await a.Request("поставь громкость в дискорде на 31 процент",default);
Require(reply.Contains("31%")&&mixer.Level==31&&mixer.Writes==1,"one app write and readback");
reply=await a.Request("какая громкость в дискорде",default);
Require(reply.Contains("31%")&&mixer.Writes==1,"read without write");
async Task Rejected(string text,string test)
{
Require((await a.AppSound(text,default)) is {Success:false}&&mixer.Writes==1,test);
}
await Rejected("громкость в хроме на 101","reject out of range");
await Rejected("громкость в хроме на сто пять","invalid speech does not fall through to master");
await Rejected("сделай в хроме тише","unsupported relative command cannot change system audio");
mixer.Count=2;
await Rejected("громкость в хроме на 80","ambiguous active session");
mixer.Count=0;
await Rejected("громкость в хроме на 80","missing active session");
mixer.Count=1;mixer.Changed=true;
await Rejected("громкость в хроме на 80","stale session identity");
int calls=mixer.Queries;settings.AllowAudioCommands=false;
await Rejected("громкость в хроме на 80","permission off");
Require(mixer.Queries==calls,"disabled mixer does not inspect sessions");
}
finally{a.Project.Dispose();a.Media.Dispose();p.Close();}
}
}
