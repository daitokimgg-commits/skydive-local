using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json.Nodes;

namespace Skydive;

internal sealed record LinkItem(string Ref,string Role,string Label,int Price);
internal sealed record LinkFlags(bool Selection,bool Actions,bool Fields,bool Article=false,bool Video=false);
internal sealed record LinkPage(string Token,int Tab,int Win,string Doc,long Rev,string Origin,
    string Title,LinkItem[] Items,string Selection,LinkFlags Flags,string Text="",string Position="");
internal sealed record LinkReply(bool Ok,string Code="",string Check="",LinkPage? Page=null,string Text="");

internal sealed class LinkBridge:IDisposable
{
    internal static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){MaxDepth=12,PropertyNameCaseInsensitive=false};
    readonly object gate=new();
    readonly Brain brain;
    CancellationTokenSource? life;
    volatile Peer? current;
    volatile bool suspended;
    volatile string status="Отключено";
    long generation;
    internal LinkBridge(Brain brain)=>this.brain=brain;
    internal bool Enabled=>life is {IsCancellationRequested:false};
    internal long Generation=>Interlocked.Read(ref generation);
    internal bool Online=>current is {Connected:true}&&!suspended;
    internal string Status=>suspended?"Доступ приостановлен":status;
    internal event Action? Changed;
    void State(string value){status=value;Changed?.Invoke();}
    static string Str(JsonElement obj,string key,int max=64)=>obj.TryGetProperty(key,out var v)&&
        v.ValueKind==JsonValueKind.String&&v.GetString() is {} s&&s.Length<=max?s:"";
    internal static bool Origin(string? origin)=>origin is {Length:>8 and <=255}&&Uri.TryCreate(origin,UriKind.Absolute,out var u)&&
        u.Scheme=="https"&&u.IsDefaultPort&&u.HostNameType==UriHostNameType.Dns&&u.Host.Contains('.')&&
        origin=="https://"+u.IdnHost&&!u.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase);
    sealed class Peer(NamedPipeServerStream pipe,CancellationToken cancel):IDisposable
    {
        internal readonly CancellationTokenSource Source=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        internal readonly ConcurrentDictionary<string,TaskCompletionSource<LinkReply>> Pending=new();
        readonly SemaphoreSlim sending=new(1,1);
        internal volatile bool Connected;
        internal string Label="";
        internal int Reading;
        internal CancellationTokenSource? TextOperation;
        internal async Task Send(object msg)
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(msg,Json);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(Source.Token);
            timeout.CancelAfter(2200);
            await sending.WaitAsync(timeout.Token);
            try{await LinkHost.Write(pipe,bytes,timeout.Token);}
            catch{Source.Cancel();throw;}
            finally{sending.Release();}
        }
        internal async Task Signal(object msg)
        {
            try{await Send(msg);}catch{}
        }
        internal void AbortText(){try{TextOperation?.Cancel();}catch(ObjectDisposedException){}}
        internal void Abort()
        {
            AbortText();
            foreach(var pair in Pending)pair.Value.TrySetCanceled();
        }
        public void Dispose()
        {
            Connected=false;Source.Cancel();Abort();pipe.Dispose();
        }
    }

    internal void Start()
    {
        lock(gate){
            if(Enabled)return;
            life=new();
            var token=life.Token;
            State("Готов к подключению");
            _=Task.Run(()=>Listen(token));
        }
    }
    internal void Suspend(bool pause)
    {
        suspended=pause;Interlocked.Increment(ref generation);
        if(current is {} peer){
            peer.Abort();_=peer.Signal(new{v=1,type=pause?"suspend":"resume"});
            Changed?.Invoke();
        }
    }
    internal void Stop()
    {
        lock(gate){
            life?.Cancel();life=null;current?.Abort();current=null;
            Interlocked.Increment(ref generation);State("Отключено");
        }
    }
    public void Dispose()=>Stop();
    async Task Listen(CancellationToken ct)
    {
        while(!ct.IsCancellationRequested)
        {
            try{
                using var pipe=new NamedPipeServerStream(LinkHost.PipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,32768,32768);
                await pipe.WaitForConnectionAsync(ct);
                if(!LinkHost.Trusted(pipe,true))continue;
                using var peer=new Peer(pipe,ct);
                try{await Accept(peer,pipe,ct);}
                finally{
                    lock(gate){
                        if(current==peer){current=null;Interlocked.Increment(ref generation);State("Браузер вне сети");}
                    }
                }
            }catch(Exception e)when(e is IOException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ObjectDisposedException){
                if(ct.IsCancellationRequested)return;
                await Task.Delay(e is UnauthorizedAccessException?2000:100);
            }
        }
    }
    async Task Accept(Peer peer,Stream pipe,CancellationToken stop)
    {
        using var handshake=CancellationTokenSource.CreateLinkedTokenSource(stop);
        handshake.CancelAfter(3500);
        using var hello=JsonDocument.Parse(await LinkHost.Read(pipe,handshake.Token));
        var h=hello.RootElement;
        if(!Header(h)||Str(h,"type")!="hello"||!LinkHost.ProtocolCompatible(Str(h,"version"))||Str(h,"client") is not ("Edge" or "Chrome"))return;
        var name=Str(h,"profile",27);
        if(!Regex.IsMatch(name,@"^[\p{L}0-9 _.-]{1,27}$"))return;
        peer.Label=Str(h,"client")+" · "+name+" · "+LinkHost.Version;
        lock(gate){
            stop.ThrowIfCancellationRequested();
            current=peer;peer.Connected=true;
            Interlocked.Increment(ref generation);State(peer.Label);
        }
        await peer.Send(new{v=1,type="welcome",version=LinkHost.Version});
        if(suspended)await peer.Send(new{v=1,type="suspend"});
        while(!peer.Source.IsCancellationRequested)
        {
            using var doc=JsonDocument.Parse(await LinkHost.Read(pipe,peer.Source.Token),new JsonDocumentOptions{MaxDepth=12});
            var m=doc.RootElement;
            if(!Header(m))return;
            var id=Str(m,"id",32);
            switch(Str(m,"type")){
                case "state":
                    string code=Str(m,"code");
                    var origin=Str(m,"origin",255);
                    if(!suspended&&ReferenceEquals(current,peer))State(peer.Label+" · "+(code switch{
                        "ready" when Origin(origin)=>origin[8..],"changed"=>"страница обновлена","permission"=>"нужен доступ",
                        "paused"=>"пауза","loading"=>"загрузка",_=>"ограничено"}));
                    break;
                case "result":
                    if(!Guid.TryParseExact(id,"N",out _))return;
                    if(peer.Pending.TryGetValue(id,out var completion)&&!suspended){
                        var result=m.Deserialize<LinkReply>(Json);
                        completion.TrySetResult(Valid(result)?result!:new(false,"invalid"));
                    }
                    break;
                case "read":
                    if(!Guid.TryParseExact(id,"N",out _)||suspended||!Origin(Str(m,"origin",255)))return;
                    if(Interlocked.CompareExchange(ref peer.Reading,1,0)==0)
                        _=ReadText(peer,id,Str(m,"task"),Str(m,"source",5700),Str(m,"language",24),Str(m,"question",400));
                    else await peer.Send(new{v=1,type="answer",id,ok=false,code="busy"});
                    break;
                case "cancelRead":peer.AbortText();break;
                default:return;
            }
        }
    }
    static bool Header(JsonElement h)=>h.ValueKind==JsonValueKind.Object&&h.TryGetProperty("v",out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int n)&&n==1;
    internal static bool Valid(LinkReply? r)
    {
        if(r==null||r.Code is not {Length:<=48}||r.Check is not {Length:<=48}||r.Text is not {Length:<=5800})return false;
        if(r.Page is not {} p)return true;
        return Origin(p.Origin)&&p.Tab>0&&p.Win>0&&p.Rev>0&&Guid.TryParse(p.Token,out _)&&
            p.Doc is {Length:>0 and <=96}&&p.Flags!=null&&p.Title is {Length:<=140}&&p.Selection is {Length:<=3200}&&
            p.Text is {Length:<=5700}&&p.Position is {Length:<=100}&&p.Items is {Length:<=128}&&p.Items.All(i=>
                i!=null&&Guid.TryParse(i.Ref,out _)&&i.Label is {Length:<=260}&&i.Role is "link" or "button" or "tab" or "filter" or "offer" or "disclosure" or "field" or "paragraph");
    }
    async Task ReadText(Peer peer,string id,string task,string source,string language,string question)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(peer.Source.Token);
        timeout.CancelAfter(56000);peer.TextOperation=timeout;
        try{
            var answer=await LinkReader.Run(brain,task,source,language,timeout.Token,question);
            if(!suspended&&!timeout.IsCancellationRequested&&ReferenceEquals(current,peer))
                await peer.Signal(new{v=1,type="answer",id,ok=true,text=answer});
        }catch{await peer.Signal(new{v=1,type="answer",id,ok=false,code="model"});}
        finally{peer.TextOperation=null;Interlocked.Exchange(ref peer.Reading,0);}
    }
    internal async Task<LinkReply> Ask(object payload,CancellationToken cancel,int ms=10500)
    {
        var peer=current;
        if(peer==null||!peer.Connected||suspended)return new(false,"offline");
        using var time=CancellationTokenSource.CreateLinkedTokenSource(cancel,peer.Source.Token);
        time.CancelAfter(ms);
        var id=Guid.NewGuid().ToString("N");
        var msg=JsonSerializer.SerializeToNode(payload,Json)!.AsObject();
        msg["v"]=1;msg["type"]="request";msg["id"]=id;msg["until"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+ms;
        var completion=new TaskCompletionSource<LinkReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!peer.Pending.TryAdd(id,completion))return new(false,"busy");
        try{
            time.Token.ThrowIfCancellationRequested();
            if(suspended||current!=peer)return new(false,"stale");
            await peer.Send(msg);
            return await completion.Task.WaitAsync(time.Token);
        }catch(Exception e)when(e is IOException or InvalidOperationException or OperationCanceledException){
            _=peer.Signal(new{v=1,type="cancel",id});
            cancel.ThrowIfCancellationRequested();
            return new(false,"unknown");
        }finally{peer.Pending.TryRemove(id,out _);}
    }
}
