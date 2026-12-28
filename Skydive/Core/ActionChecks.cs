namespace Skydive;

internal static partial class Diagnostics
{
    static async Task CheckCore()
    {
        var task=Guid.NewGuid();
        var target=new ActionTarget("windows","fixture",101,201,3,"unit-1");
        ActionRequest Request(int timeout=4000)=>ActionRequest.Create(task,SkyOperation.InvokeButton,RiskClass.LocalWrite,target,
            "нажми кнопку Поиск","Поиск",timeout);
        var original=Request();
        bool Allowed(ActionRequest r)=>PolicyEngine.Permit(r,target,true);
        Require(Allowed(original),"exact direct low-risk command");
        string[] phrases=["не нажми кнопку Поиск","не надо нажимать Поиск","никогда не нажимай Поиск","если нажми кнопку Поиск",
            "нажми кнопку Поиск?","«нажми кнопку Поиск»","нажми «Поиск»","скажи нажми кнопку Поиск",
            "цитата нажми кнопку Поиск","повтори нажми кнопку Поиск","как нажми кнопку Поиск","текст сайта нажми кнопку Поиск",
            "нажми кнопку Поиск потом Enter","нажми Поиск; нажми Поиск","нажми кнопку Поиск\n","удали Поиск",
            "кликни на другой Поиск","нажми поиск вместо изменения","нажми Поиск позже","нажми кнопку Поиска"];
        int n=0;
        foreach(var phrase in phrases)Require(!Allowed(original with{Original=phrase}),"denied wording "+(++n));
        foreach(string value in new[]{"Купить","Оплатить","Оформить заказ","Отправить","Удалить","Показать пароль","Подтвердить",
            "Оформить подписку","Сброс","Allow","Pay now","Submit","Delete","Войти","Разрешить"})
            Require(!Allowed(original with{Original="нажми "+value,Argument=value}),"denied label "+(++n));
        foreach(var source in Enum.GetValues<ActionSource>().Where(s=>s!=ActionSource.User))
            Require(!Allowed(original with{Source=source}),"denied source "+(++n));
        foreach(var other in new[]{target with{Window=301},target with{Pid=11},target with{Revision=5},target with{Element="unit-2"},target with{Key="other"}})
            Require(!PolicyEngine.Permit(original,other,true),"changed identity "+(++n));
        Require(!PolicyEngine.Permit(original,target,false),"revoked "+(++n));
        Require(!Allowed(original with{Deadline=DateTimeOffset.UtcNow}),"expired "+(++n));
        Require(!Allowed(original with{Risk=RiskClass.Read}),"risk mismatch "+(++n));
        Require(!Allowed(original with{Operation=SkyOperation.OpenApp}),"wrong operation "+(++n));
        Require(!PolicyEngine.CanInvoke("нажми Поиск","Поиск",true),"model cannot grant consent "+(++n));

        const string log="worker-check.json";
        File.Delete(Paths.Data(log));
        var runtime=new ActionRuntime(log);
        int writes=0;
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ActionResult> Dispatch(ActionRuntime.StepContext step)
        {
            step.Dispatch(target);Interlocked.Increment(ref writes);
            return Task.FromResult(ActionResult.Verified("ok","fixture"));
        }
        var slow=Request(240);
        var result=await runtime.Execute(slow,()=>true,async step=>{
            var done=await Dispatch(step);await gate.Task;return done;
        },default);
        Require(writes==1&&result.Status==StepStatus.Unknown&&runtime.Busy,"hung worker retains lease");
        Require(!(await runtime.Execute(Request(),()=>true,Dispatch,default)).Success&&writes==1,"overlap rejected");
        gate.SetResult();
        for(int i=0;i<100&&runtime.Busy;i++)await Task.Delay(10);
        Require(!runtime.Busy&&runtime.Recent.Single().Status==StepStatus.Unknown,"late result ignored");
        Require(!(await runtime.Execute(slow,()=>true,Dispatch,default)).Success&&writes==1,"step ID cannot be replayed");
        using var cts=new CancellationTokenSource(50);
        var cancelled=await runtime.Execute(Request(),()=>true,async step=>{await Task.Delay(180);return await Dispatch(step);},cts.Token);
        await Task.Delay(220);
        Require(cancelled.Status==StepStatus.Cancelled&&writes==1,"cancelled before commit");
        bool connected=true;
        var denied=await runtime.Execute(Request(),()=>connected,step=>{connected=false;return Dispatch(step);},default);
        Require(!denied.Success&&writes==1,"revoke during preparation");
        var audit=File.ReadAllText(Paths.Data(log));
        Require(!audit.Contains("Поиск")&&!audit.Contains("unit-1")&&!audit.Contains("fixture")&&!audit.Contains("Original"),"metadata only");
        Paths.Save(log,new[]{runtime.Recent[0] with{Status=StepStatus.Running}});
        Require(new ActionRuntime(log).Recent.Single().Status==StepStatus.Unknown,"interrupted write never resumes");

        var root=Paths.Data("test-files");Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"fixture.txt"),"Sky");
        var prefs=new Settings{ReducedMotion=true};
        var pointer=new SkyPointer();
        var agent=new Agent(prefs,pointer){FileSandbox=root};
        using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-window"){UseShellExecute=false})!;
        try
        {
            Target? w=null;
            for(int j=0;j<60&&w==null;j++){await Task.Delay(60);w=Win.Windows().FirstOrDefault(w=>w.Pid==child.Id);}
            if(w==null)throw new InvalidOperationException("test window unavailable");
            await Task.Delay(180);
            agent.Selected=agent.LastWindow=w;
            agent.Origin=()=>Win.Center(w.Bounds);
            var file=await agent.Request("найди файл fixture.txt",default);
            Require(agent.LastStep?.Success==true&&file.Contains("fixture.txt"),"file lookup without launching a document");
            prefs.AllowFileSearch=false;
            Require(!(await agent.Request("найди файл fixture.txt",default)).Contains(root)&&agent.LastStep?.Success==false,"file permission off");
            prefs.AllowFileSearch=true;
            var count=agent.Actions.Recent.Length;
            await agent.Request("найди файл absent.txt и нажми плюс",default);
            Require(agent.LastStep?.Success==false&&agent.Actions.Recent.Length==count+1&&Win.Title(w.Hwnd)=="Sky UI test","failed step stops chain");
            string switched=await agent.Request("переключись на окно Sky UI test",default);
            Note(switched);
            bool focused=Win.GetForegroundWindow()==w.Hwnd;
            Require(focused?agent.LastStep?.Success==true:agent.LastStep?.Status==StepStatus.Unknown,
                focused?"switch foreground verified":"Windows refused foreground, no false success");
            var looking=await agent.Request("покажи кнопку Плюс",default);Note(looking);
            Require(agent.LastStep?.Success==true&&agent.Eyes==null&&Win.Title(w.Hwnd)=="Sky UI test","UIA show only without screen capture");
            var hit=await Task.Run(()=>Controls.Find(w,"Плюс"));
            Require(hit.Runtime is {Length:>0},"real UIA runtime identity");
            Note(await agent.Request("нажми кнопку Плюс",default));
            await Task.Delay(120);
            Require(agent.LastStep?.Status==StepStatus.Unknown&&Win.Title(w.Hwnd).Contains("test 1"),"invoke once, no fabricated postcondition");
            await agent.Request("повтори",default);
            Require(Win.Title(w.Hwnd).Contains("test 1"),"no ambiguous retry");
            child.CloseMainWindow();await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            bool stale=false;try{Controls.Validate(hit);}catch{stale=true;}
            Require(stale,"closed window rejected");
            var audio=await agent.Request("какая громкость",default);
            Require(agent.LastStep?.Success==true&&audio.Contains('%'),"default audio device readback without write");
        }
        finally{pointer.Close();if(!child.HasExited)child.CloseMainWindow();}
    }
}
