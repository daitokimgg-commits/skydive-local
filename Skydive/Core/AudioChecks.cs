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
var p=new SkyPointer();
var mixer=new TestMixer();
var settings=new Settings();
var a=new Agent(settings,p){Mixer=mixer};
try
{
Require(AppLevel.Parse("установи громкость на 45%")==null&&AppLevel.Parse("громкость тридцать пять")==null,"global levels stay separate");
Require(AppLevel.Parse("громкость в хроме на тридцать пять процентов") is {App:"хроме",Percent:35},"spoken app level");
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
