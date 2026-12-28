namespace Skydive;

// This is deliberately a closed set of metadata. Never persist an argument, URL,
// account, file path, HWND, transcript, screenshot or provider exception.
internal sealed record StepStamp(Guid TaskId,Guid StepId,SkyOperation Operation,RiskClass Risk,ActionSource Source,
    StepStatus Status,DateTimeOffset At,long Milliseconds,bool Verified);

internal sealed class ActionRuntime
{
    readonly object gate=new();
    readonly List<StepStamp> journal;
    readonly string file;
    int busy;
    internal bool Busy=>Volatile.Read(ref busy)!=0;
    internal event Action? Changed;
    internal StepStamp[] Recent {get{lock(gate)return journal.ToArray();}}
    internal ActionRuntime(string file="steps-v1.json")
    {
        this.file=file;
        journal=(Paths.Read<StepStamp[]?>(file,null)??[]).Where(x=>x!=null).TakeLast(60).ToList();
        bool repaired=false;
        for(int i=0;i<journal.Count;i++)
        {
            var s=journal[i];
            if(s.Status is not (StepStatus.Running or StepStatus.Verifying or StepStatus.Planning))continue;
            journal[i]=s with { Status=s.Risk==RiskClass.Read?StepStatus.Cancelled:StepStatus.Unknown,Verified=false };
            repaired=true;
        }
        if(repaired)Save();
    }
    bool Save()
    {
        try{Paths.Save(file,journal);return true;}
        catch(Exception ex){Paths.Log("step-log",ex);return false;}
    }
    internal bool Clear()
    {
        lock(gate){if(Busy)return false;journal.Clear();return Save();}
    }
    bool Record(ActionRequest r,StepStatus status,long ms,bool verified=false)
    {
        bool ok;
        lock(gate)
        {
            if(status==StepStatus.Running&&journal.Any(x=>x.StepId==r.StepId))return false;
            journal.RemoveAll(x=>x.StepId==r.StepId);
            journal.Add(new(r.TaskId,r.StepId,r.Operation,r.Risk,r.Source,status,DateTimeOffset.UtcNow,ms,verified));
            if(journal.Count>60)journal.RemoveRange(0,journal.Count-60);
            ok=Save();
        }
        try{Changed?.Invoke();}catch(Exception ex){Paths.Log("step-ui",ex);}
        return ok;
    }

    internal sealed class StepContext(ActionRequest request,Func<bool> connected,CancellationToken token)
    {
        int committed;
        internal CancellationToken Token=>token;
        internal bool Dispatched=>Volatile.Read(ref committed)!=0;
        internal void Check(ActionTarget target)
        {
            token.ThrowIfCancellationRequested();
            if(!PolicyEngine.Permit(request,target,connected()))throw new InvalidOperationException("Цель или доступ изменились. Шаг остановлен.");
        }
        internal void Dispatch(ActionTarget target)
        {
            Check(target);
            if(request.Risk==RiskClass.Read||Interlocked.Exchange(ref committed,1)!=0)
                throw new InvalidOperationException("Повтор записи заблокирован.");
            token.ThrowIfCancellationRequested();
        }
    }

    // An uncooperative COM call may outlive its deadline. Keep the lease until it
    // actually exits. Never start a second worker or replay a write automatically.
    internal async Task<ActionResult> Execute(ActionRequest r,Func<bool> connected,Func<StepContext,Task<ActionResult>> handler,CancellationToken ct)
    {
        if(Interlocked.CompareExchange(ref busy,1,0)!=0)return ActionResult.Block("Предыдущий шаг ещё завершается. Повтор заблокирован.");
        var clock=Stopwatch.StartNew();
        var cts=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var step=new StepContext(r,connected,cts.Token);
        Task<ActionResult>? worker=null;
        ActionResult End(ActionResult result)
        {
            long ms=clock.ElapsedMilliseconds;
            Record(r,result.Status,ms,result.Success);
            return result with{Evidence=result.Evidence with{ElapsedMs=ms}};
        }
        void Release(){cts.Dispose();Volatile.Write(ref busy,0);}
        try
        {
            if(Recent.Any(x=>x.StepId==r.StepId))return ActionResult.Block("Шаг уже зарегистрирован.");
            if(!PolicyEngine.Permit(r,r.Target,connected()))
                return End(ActionResult.Block("Проверь команду, доступ и цель. Шаг отклонён."));
            var delay=r.Deadline-DateTimeOffset.UtcNow;
            if(delay<=TimeSpan.Zero||delay>TimeSpan.FromMinutes(2))return End(ActionResult.Block("Истёк срок действия шага."));
            cts.CancelAfter(delay);
            worker=Task.Run(async()=>{
                step.Token.ThrowIfCancellationRequested();
                if(!Record(r,StepStatus.Running,clock.ElapsedMilliseconds)&&r.Risk!=RiskClass.Read)
                    return ActionResult.Block("Не удалось сохранить состояние. Команда не запущена.");
                step.Check(r.Target);
                var result=await handler(step).ConfigureAwait(false);
                step.Token.ThrowIfCancellationRequested();
                if(result.Success && (r.Risk==RiskClass.Read||step.Dispatched)&&connected()&&DateTimeOffset.UtcNow<=r.Deadline)return result;
                if(result.Status==StepStatus.Unknown)return result;
                if(result.Status==StepStatus.Completed||step.Dispatched)return ActionResult.Uncertain("Нет подтверждения результата. Проверь его вручную.");
                return result;
            });
            return End(await worker.WaitAsync(cts.Token).ConfigureAwait(false));
        }
        catch(Exception e)
        {
            if(step.Dispatched)return End(ActionResult.Uncertain("Команда передана, результат неизвестен. Проверь его вручную, повторять не буду."));
            if(cts.IsCancellationRequested||e is OperationCanceledException)
                return End(new(StepStatus.Cancelled,ct.IsCancellationRequested?"Шаг отменён.":"Истекло время ожидания. Шаг остановлен.",new("cancelled",false)));
            Paths.Log("step",e);
            return End(ActionResult.Block(e is InvalidOperationException?e.Message:"Цель недоступна. Шаг остановлен."));
        }
        finally
        {
            if(worker==null||worker.IsCompleted)Release();
            else _=worker.ContinueWith(t=>{_=t.Exception;Release();},TaskScheduler.Default);
        }
    }
}
