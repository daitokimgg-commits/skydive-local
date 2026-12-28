using System.Windows.Interop;

namespace Skydive;

internal static partial class Diagnostics
{
    static async Task CheckWindowSubscriptions()
    {
        // No Show(), focus, keyboard, mouse, capture, or active user window.
        using var source=new HwndSource(new HwndSourceParameters("Sky UIA scope fixture"){
            WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000080,Width=1,Height=1});
        Target window=new(source.Handle,Environment.ProcessId,"Skydive","fixture");
        Require(window.Alive&&!Win.IsWindowVisible(source.Handle),"UIA test HWND is hidden");
        var timer=Stopwatch.StartNew();
        var completion=new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var actual=new ScopedAutomation(()=>{},(w,notify)=>{
            var detach=ScopedAutomation.Bind(w,notify);
            return ()=>{detach();completion.TrySetResult(timer.ElapsedMilliseconds);};
        });
        actual.Set(window);
        while(!actual.Attached&&timer.ElapsedMilliseconds<2400)await Task.Delay(10);
        Require(actual.Attached,"real scoped UIA attaches on MTA within 2400ms");
        long registered=timer.ElapsedMilliseconds;
        actual.Set(null);
        Require(!actual.Attached,"permission revoked before COM removal");
        var removed=await completion.Task.WaitAsync(TimeSpan.FromMilliseconds(2400));
        Note($"Scoped UIA attach {registered} ms, physical detach {removed-registered} ms");
        int signals=0,installed=0;
        var started=new TaskCompletionSource<Action>(TaskCreationOptions.RunContinuationsAsynchronously);
        var released=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var hold=new ManualResetEventSlim();
        using var slow=new ScopedAutomation(()=>Interlocked.Increment(ref signals),(w,onchange)=>{
            Interlocked.Increment(ref installed);
            started.TrySetResult(onchange);
            hold.Wait(4000);
            return ()=>released.TrySetResult();
        });
        slow.Set(window);
        var obsolete=await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        timer.Restart();
        for(int i=0;i<200;i++)slow.Set(window with{Title="fixture"+i});
        slow.Set(null);
        obsolete();
        Require(!slow.Attached&&signals==0&&timer.ElapsedMilliseconds<150,"revocation is independent of blocked COM");
        hold.Set();
        await released.Task.WaitAsync(TimeSpan.FromSeconds(2));
        obsolete();
        Require(!slow.Attached&&signals==0&&installed==1,"drop stale callbacks and coalesce 200 targets");
    }
    static async Task SessionChecks()
    {
        new Settings{Listen=false,ConsentVersion=1}.Save();
        using var c=new Controller(true);
        try{
            c.UpdateSession(0x2b1,7);
            Require(c.Settings.SessionPaused&&
                (await c.Agent.Request("сколько времени",default)).Contains("приостановлен"),"lock stops dispatch");
            c.UpdateSession(0x218,4);
            c.UpdateSession(0x2b1,8);
            Require(c.Settings.SessionPaused,"unlock does not resume a suspended device");
            c.UpdateSession(0x2b1,4);
            c.UpdateSession(0x218,18);
            Require(c.Settings.SessionPaused,"power resume cannot override disconnect");
            c.UpdateSession(0x2b1,3);
            Require(!c.Settings.SessionPaused&&(await c.Agent.Request("сколько времени",default)).Contains("Сейчас"),"explicit new request after reconnect");
            Require(!c.Agent.Waiting&&!c.Settings.Listen&&c.Agent.Selected==null&&c.Agent.LastWindow==null,"no restored pending target or voice session");
        }
        finally{c.Studio.ClosingNow=true;c.Studio.Close();c.Island.Close();}
    }
}
