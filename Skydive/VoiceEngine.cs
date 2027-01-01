using System.Collections.Concurrent;
using System.Speech.Synthesis;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Skydive;

internal enum ListenMode { Off, Wake, Once, Hold, Enroll, Dictate, DictateHold }
internal sealed record SpeechEvent(string Kind, string Text, int Latency = 0,int Revision=-1);

// Both the microphone and the regression tests pass through this segmenter.
internal sealed class StreamingVoice
{
    const int Window = 512;
    private readonly SpeechModels models;
    private readonly float[] history = new float[16000*27], frame = new float[Window];
    private int used, written, speechStart = -1, draftAt, lastLoud, lastEnd;
    private float envelope, gain = 1;
    private string? draft;
    private int draftFrom;
    public Action<string, float[], int, bool>? Final;
    public Action<bool>? Speaking;
    public Action<string>? Partial;
    public int Samples => written;
    public StreamingVoice(SpeechModels models) { this.models = models; Reset(); }
    public void Reset()
    {
        models.Vad.Reset();
        written = used = lastEnd = draftAt = lastLoud = 0;
        speechStart=-1; envelope=0; draft=null; gain=1;
    }
    private float[] Slice(int start, int end)
    {
        start = Math.Max(Math.Max(start, written-history.Length), 0);
        end = Math.Min(end, written);
        if (end <= start) return [];
        var result = new float[end-start];
        int offset=start%history.Length, n=Math.Min(history.Length-offset,result.Length);
        Array.Copy(history,offset,result,0,n);
        if(n<result.Length)Array.Copy(history,0,result,n,result.Length-n);
        return result;
    }
    private void Finish()
    {
        var vad = models.Vad;
        while (!vad.IsEmpty())
        {
            var segment = vad.Front();
            int start = (int)Math.Clamp(segment.Start-7168, lastEnd, written);
            int end = (int)Math.Clamp(segment.Start+segment.Samples.Length+2000, start, written);
            var samples = Slice(start,end);
            vad.Pop();
            var timer=Stopwatch.StartNew();
            bool early = draftAt >= lastLoud && !string.IsNullOrWhiteSpace(draft) && draftAt >= end-5000;
            string words = early ? draft! : models.Decode(samples);
            lastEnd=Math.Max(0,end-1600);
            speechStart=-1; draft=null; draftAt=0; envelope=0;
            Speaking?.Invoke(false);
            if(words.Length>0) Final?.Invoke(words,samples,(int)timer.ElapsedMilliseconds,early);
        }
    }
    public void Flush() { if(used>0)Push(new float[Window-used]);models.Vad.Flush();Finish(); }
    public void Push(float[] packet)
    {
        for(int p=0; p<packet.Length;)
        {
            int n=Math.Min(Window-used,packet.Length-p);
            Array.Copy(packet,p,frame,used,n);
            used+=n; p+=n;
            if(used<Window)continue;
            used=0;
            double power=0;
            for(int j=0;j<Window;j++)power+=frame[j]*frame[j];
            float rms=(float)Math.Sqrt(power/Window);
            // Quiet USB microphones often use only a few percent of their dynamic range.
            float target=Math.Clamp(.062f/Math.Max(.0001f,rms),1,10);
            gain+=(target-gain)*(target<gain?.78f:.085f);
            for(int j=0;j<Window;j++)
            {
                history[written++%history.Length]=frame[j];
                frame[j]=Math.Clamp(frame[j]*Math.Min(gain,4),-1,1);
            }
            models.Vad.AcceptWaveform(frame);
            if(models.Vad.IsSpeechDetected() && speechStart<0)
            {
                speechStart=Math.Max(lastEnd,written-11520);
                lastLoud=written; Speaking?.Invoke(true);
            }
            if(speechStart>=0)
            {
                envelope=Math.Max(rms,envelope*.97f);
                if(rms>Math.Max(.0012f,envelope*.095f)) lastLoud=written;
                // Decode during the trailing silence, never execute a provisional result.
                if(draftAt+6400<written && lastLoud>draftAt && written-lastLoud>=1536 &&
                   written-speechStart>10240 && models.Vad.IsEmpty() && written-speechStart<16000*14)
                {
                    draftFrom=speechStart;
                    draft=models.Decode(Slice(draftFrom,written));
                    draftAt=written;
                    if(!string.IsNullOrEmpty(draft))Partial?.Invoke(draft);
                }
            }
            Finish();
            if(written>16000*900 && speechStart<0) Reset();
        }
    }
}

internal sealed class VoiceEngine : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly VoiceIdentity identity = new();
    private readonly Thread worker;
    private readonly AutoResetEvent changed = new(false);
    private volatile ListenMode mode;
    private volatile string choice = "";
    private long muteUntil,followUntil;
    public void Follow(int ms)=>Interlocked.Exchange(ref followUntil,ms>0&&Owner?Environment.TickCount64+ms:0);
    public bool InConversation=>Owner&&Interlocked.Read(ref followUntil)>Environment.TickCount64;
    private int revision;
    private int flush;
    private volatile bool wantClear, wantCancel;
    private volatile string input="";
    private volatile float meter;
    private volatile bool active;
    public float Level => meter;
    public string Input => input;
    public bool Active => active;
    public ListenMode Mode => mode;
    internal int Revision=>Volatile.Read(ref revision);
    public int Samples => identity.Count;
    public bool Owner => identity.HasProfile;
    public bool Corrupt => identity.Broken;
    public event Action<SpeechEvent>? Event;
    void Send(string kind,string text="",int ms=0) => Event?.Invoke(new(kind,text,ms));
    internal static bool NeedsMore(string line)
    {
        line=Language.Strip(line).TrimEnd(' ','.',',','?','!');
        return line.Length<175&&Regex.IsMatch(line,@"^(?:пожалуйста|давай|можешь|я хочу|я бы хотел|открой|найди|запусти|закрой|нарисуй|поставь|покажи|напиши|отправь сообщение|поищи|включи|выбери|зайди|нажми|сделай|создай|проверь|зайди в|подскажи|позови|сравни|сравни цены|пригласи|закинь|добавь|зайди в плейс|поищи на|положи в корзину|купить|купи|закупи|закупай|нажми на кнопку|нажми на значок|введи|покажи где|запиши|опиши|поищи в интернете|вруби|вруби мне|переключи на|найди мне|напиши [а-яё]{2,18}[еую])$|\b(?:потом|затем|чтобы|до|не дороже|не дешевле|по цене|с рейтингом|под названием|будь добр|сделай так чтобы|а после|а еще|а ещё|и сразу|и потом|потому что|то что|и там|по имени|в приложении|в библиотеке|вот что|и|на|для|через|с текстом|и после этого|который|стоимостью до|за цену до|в|что)$",Language.I);
    }
    public VoiceEngine()
    {
        worker = new Thread(Run) { Name="Sky • речь", IsBackground=true };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }
    public void Change(ListenMode next,string device)
    {
        if(mode==ListenMode.Enroll && next!=ListenMode.Enroll)wantCancel=true;
        Follow(0);choice=device;mode=next;Interlocked.Exchange(ref flush,0);
        Interlocked.Increment(ref revision);changed.Set();
    }
    public void RemoveOwner() { wantClear=true; changed.Set(); }
    public void Unmute() => Interlocked.Exchange(ref muteUntil,0);
    public void MuteFor(int ms) => Interlocked.Exchange(ref muteUntil,Environment.TickCount64+ms);
    public void Release() { if(mode is ListenMode.Hold or ListenMode.DictateHold)Interlocked.Exchange(ref flush,1); }
    private void Run()
    {
        SpeechModels? models=null;
        try
        {
            while(!stop.IsCancellationRequested)
            {
                try
                {
                    if(wantClear){wantClear=false;identity.Remove();Send("profile","Образцы удалены.");}
                    if(wantCancel){wantCancel=false;identity.Reset();}
                    int rev=Volatile.Read(ref revision);
                    if(mode==ListenMode.Off) {
                        if(!changed.WaitOne(15000)&&mode==ListenMode.Off){models?.Dispose();models=null;}
                        continue;
                    }
                    if(models==null){Send("loading","Подключаю распознавание…");models=new SpeechModels();}
                    if(rev!=Volatile.Read(ref revision))continue;
                    Capture(models,choice,rev);
                }
                catch(Exception e)
                {
                    Paths.Log("voice",e);
                    Send("error",e is FileNotFoundException or InvalidOperationException?e.Message:"Нет сигнала. Проверь микрофон и доступ Windows. Повторяю подключение…");
                    changed.WaitOne(3800);
                }
            }
        }
        finally {models?.Dispose();}
    }
    private void Capture(SpeechModels models,string deviceChoice,int rev)
    {
        using var mm = new MMDeviceEnumerator();
        var mic=Microphone.Select(deviceChoice);
        using var device=mm.GetDevice(mic.Id);
        using var cap=new WasapiCapture(device);
        var converter=new MicConverter(cap.WaveFormat);
        using var packets=new BlockingCollection<float[]>(100);
        int broken=0,dropped=0;
        cap.DataAvailable+=(_,e)=>
        {
            try
            {
                if(!packets.TryAdd(converter.Read(e.Buffer,e.BytesRecorded)))Interlocked.Exchange(ref dropped,1);
            }
            catch {Interlocked.Exchange(ref broken,1);}
        };
        cap.RecordingStopped+=(_,_)=>Interlocked.Exchange(ref broken,1);
        var stream=new StreamingVoice(models);
        long now=Environment.TickCount64,started=now,last=now,armed=0,diagnostic=0;
        int heard=0,wakes=0,fast=0,lastDecode=0,matched=0,mismatches=0;
        float[]? lead=null;string? prefix=null;long prefixUntil=0;bool ownerLead=false;
        long samples=0;
        bool muted=false,speaking=false,done=false;
        var kind=mode;
        void Send(string key,string text="",int ms=0)=>Event?.Invoke(new(key,text,ms,rev));
        string heldWords="";
        long releaseAt=0;
        bool Valid()=>rev==Volatile.Read(ref revision) && !stop.IsCancellationRequested && !done;
        void Status(string label)
        {
            try
            {
                Paths.Save("voice-health.json",new { pid=Environment.ProcessId,state=label,input=mic.Name,
                    sample_rate=cap.WaveFormat.SampleRate, samples, utterances=heard,wake_hits=wakes,
                    early_results=fast,matched_voice=matched,unmatched_voice=mismatches,decode_after_silence_ms=lastDecode,updated=DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
            }
            catch (Exception e){Paths.Log("health",e);}
        }
        stream.Speaking=on=>{speaking=on;if(Valid())Send(on?"hearing":"quiet");};
        stream.Partial=text=>
        {
            if(!Valid() || kind==ListenMode.Enroll)return;
            var cmd=kind==ListenMode.Wake && armed<now && !InConversation ? Wake.Split(text):text;
            if(!string.IsNullOrWhiteSpace(cmd))Send("partial",cmd);
        };
        stream.Final=(words,audio,ms,early)=>
        {
            if(!Valid())return;
            ++heard; lastDecode=ms;if(early)++fast;
            if(kind==ListenMode.Enroll)
            {
                if(audio.Length < 39000) { Send("retry","Чуть длиннее. Прочитай фразу без пауз.");return; }
                var v=models.Signature(VoiceIdentity.SpeechOnly(audio));
                if(!Valid())return;
                if(v==null || !identity.Enroll(v)) {Send("retry","Голос отличается. Попробуй ещё раз.");return;}
                started=now;
                if(identity.Count==0)
                {
                    done=true;Send("enrolled","Узнаю твой голос. Три образца сохранены на этом ПК.");
                }
                else Send("sample",identity.Count.ToString(CultureInfo.InvariantCulture));
                return;
            }
            if(kind is ListenMode.Dictate or ListenMode.DictateHold){
                if(!string.IsNullOrWhiteSpace(words)){
                    heldWords=heldWords.Length==0?words.Trim():heldWords+" "+words.Trim();
                    if(kind==ListenMode.Dictate){done=true;Send("dictated",heldWords,ms);}
                }
                return;
            }
            var wake=Wake.Split(words);
            string? cmd=kind==ListenMode.Wake ? wake??(armed>=now || InConversation || prefix!=null ? words:null) : wake??words;
            if(kind==ListenMode.Wake && cmd==null)
            {
                if(Regex.IsMatch(words,@"^(стоп|остановись|отмена)[.!?]*$",RegexOptions.IgnoreCase))Send("stop");
                return;
            }
            if(wake!=null)++wakes;
            if(kind==ListenMode.Hold){
                if(!string.IsNullOrWhiteSpace(cmd)){
                    heldWords=heldWords.Length==0?cmd.Trim():heldWords+" "+cmd.Trim();
                    Send("partial",heldWords);
                }
                return;
            }
            if(string.IsNullOrWhiteSpace(cmd))
            {
                lead=VoiceIdentity.SpeechOnly(audio);
                ownerLead=!identity.Broken&&(!identity.HasProfile||identity.Accepts(models.Signature(lead),true));
                prefix=null;armed=now+6500;Send("awake","Слушаю тебя…");return;
            }
            bool manual=kind is ListenMode.Once or ListenMode.Hold;
            bool accepted=manual || (!identity.Broken&&!identity.HasProfile);
            if(!accepted&&!identity.Broken)
            {
                var clip=VoiceIdentity.SpeechOnly(audio);
                bool shortReply=(InConversation||ownerLead&&armed>=now||prefix!=null)&&clip.Length<33500;
                accepted=identity.Accepts(models.Signature(clip),shortReply);
                if(!accepted&&clip.Length>4400)accepted=identity.Accepts(models.Signature(audio),shortReply);
                if(!accepted&&clip.Length>=8000){
                    var enhanced=VoiceIdentity.Isolate(clip);
                    if(enhanced.Length>=6400)accepted=identity.Accepts(models.Signature(enhanced),shortReply);
                }
                if(!accepted&&clip.Length>39000){
                    int part=(int)(clip.Length*.72);
                    var first=models.Signature(clip[..part]);var lastPart=models.Signature(clip[^part..]);
                    if(first!=null&&lastPart!=null&&first.Length==lastPart.Length){
                        var mean=first.Zip(lastPart,(x,y)=>x+y).ToArray();
                        float norm=MathF.Sqrt(mean.Sum(v=>v*v));
                        if(norm>1.5f)accepted=identity.Accepts(mean.Select(v=>v/norm).ToArray(),shortReply);
                    }
                }
                if(!accepted&&ownerLead&&lead is {Length:>4800}&&now<=armed&&clip.Length>=4400&&identity.Accepts(models.Signature(clip),true))
                    accepted=identity.Accepts(models.Signature(lead.Concat(clip).ToArray()));
                if(accepted)matched++;else mismatches++;
            }
            lead=null;ownerLead=false;
            if(!Valid())return;
            if(!accepted||Agent.StopWord(cmd)||wake!=null)prefix=null;
            if(accepted&&!manual){
                if(prefix!=null){cmd=prefix.TrimEnd(' ','.',',')+" "+cmd;prefix=null;}
                if(NeedsMore(cmd)){
                    prefix=cmd;prefixUntil=now+(Regex.IsMatch(cmd,@"(?: что|чтобы| в| и|до|затем|потом|по имени|текстом|ценой|не дороже|для)$",Language.I)?1450:1050);
                    Send("partial",cmd+"…");return;
                }
            }
            if(kind==ListenMode.Wake && wake!=null && Regex.IsMatch(cmd,@"^привет[!.?]*$", RegexOptions.IgnoreCase))armed=now+5500;
            else armed=0;
            if(manual)done=true;
            if(accepted)Follow(0);
            Send(accepted?"command":"unknown",cmd,ms);
        };
        try
        {
            cap.StartRecording();
            input=mic.Name;active=true;Send("ready",mic.Name);
            if(device.AudioEndpointVolume.Mute)Send("warning","Микрофон выключен в Windows.");
            while(Valid() && !wantClear)
            {
                now=Environment.TickCount64;
                if(broken!=0 || now-last>3000)throw new IOException("Capture interrupted");
                if((kind is ListenMode.Hold or ListenMode.DictateHold) && flush!=0)
                {
                    if(releaseAt==0)releaseAt=now+155;
                    if(now>=releaseAt){
                    int waiting=packets.Count;
                    while(waiting-->0&&packets.TryTake(out var finalBuf))stream.Push(finalBuf);
                    stream.Push(new float[6144]);stream.Flush();
                    if(heldWords!=""&&Valid()){
                        done=true;Send(kind==ListenMode.DictateHold?"dictated":"command",heldWords,lastDecode);break;
                    }
                    if(!done && Valid()){done=true;Send("timeout","Не расслышал. Удерживай клавиши, пока говоришь.");}
                    break;
                    }
                }
                if(kind!=ListenMode.Wake && now-started>(kind==ListenMode.Enroll?45000:kind is ListenMode.Hold or ListenMode.DictateHold?60000:speaking?25000:13000))
                {
                    done=true;Send("timeout","Не расслышал. Проверь шкалу микрофона.");break;
                }
                if(prefix!=null&&!speaking&&now>prefixUntil&&packets.Count<3){
                    var whole=prefix;prefix=null;armed=0;Follow(0);Send("command",whole,lastDecode);
                }
                if(!packets.TryTake(out var buf,55))continue;
                samples+=buf.Length;last=now;
                if(now-diagnostic>2300){if(!speaking&&armed==0)models.ReleaseIdle(now);Status("listening");diagnostic=now;}
                if(Interlocked.Exchange(ref dropped,0)!=0){stream.Reset();armed=0;prefix=null;ownerLead=false;}
                if(armed>0 && now>armed && !speaking){lead=null;armed=0;Send("disarm");}
                if(now<Interlocked.Read(ref muteUntil) && kind==ListenMode.Wake)
                {
                    if(!muted)stream.Reset();
                    muted=true;meter=0;continue;
                }
                muted=false;
                float e=0;
                foreach(float f in buf)e+=f*f;
                var rms=MathF.Sqrt(e/Math.Max(buf.Length,1));
                meter=meter*.60f+Math.Clamp((MathF.Log10(rms+.00001f)+3.42f)*.51f,0,1)*.4f;
                stream.Push(buf);
            }
            if(done && rev==Volatile.Read(ref revision))mode=ListenMode.Off;
        }
        finally
        {
            meter=0; active=false;
            cap.StopRecording();
            Status("off");
        }
    }
    public void Dispose()
    {
        stop.Cancel();
        changed.Set();
        if(worker.Join(1800)){changed.Dispose();stop.Dispose();}
    }
}

internal sealed class Replies : IDisposable
{
    private readonly VoiceEngine voice;
    private readonly object gate=new();
    private SpeechSynthesizer? current;
    private int generation;
    public event Action<bool>? Talking;
    public event Action<string>? Error;
    public Replies(VoiceEngine voice) => this.voice=voice;
    public void Cancel()
    {
        Interlocked.Increment(ref generation);
        lock(gate)
        {
            try {current?.SpeakAsyncCancelAll();} catch { }
            voice.Unmute();
        }
        Talking?.Invoke(false);
    }
    public void Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text))return;
        Cancel();
        int job=generation;
        Task.Run(()=>
        {
            try
            {
                using var synth=VoiceOut.Russian();
                synth.SetOutputToDefaultAudioDevice();
                using var complete=new ManualResetEventSlim();
                synth.SpeakCompleted+=(_,_)=>complete.Set();
                lock(gate)
                {
                    if(generation!=job)return;
                    current=synth;
                    voice.MuteFor(35000);
                    Talking?.Invoke(true);
                    synth.SpeakAsync(text[..Math.Min(text.Length,270)]);
                }
                complete.Wait(32000);
            }
            catch(Exception e){Paths.Log("tts",e);Error?.Invoke("Нет русского голоса Windows. Ответ показан текстом.");}
            finally
            {
                lock(gate)if(generation==job)
                {
                    current=null;voice.MuteFor(300);
                    Talking?.Invoke(false);
                }
            }
        });
    }
    public void Dispose()=>Cancel();
}
