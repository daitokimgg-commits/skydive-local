using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace Skydive;

internal static partial class Diagnostics
{
    static readonly StringBuilder Report = new();
    static void Note(string line)
    {
        Report.AppendLine(line);
        File.WriteAllText(Paths.Data("tests.txt"), Report.ToString());
    }
    static void Require(bool good, string fact)
    {
        Note((good ? "PASS " : "FAIL ") + fact);
        if (!good) throw new Exception(fact);
    }
    internal static int Run(string[] args)
    {
        try
        {
            Note("Skydive " + DateTimeOffset.Now);
            if(args.Contains("transfer32"))RunUI(TransferChecks);
            if(args.Contains("live32"))RunUI(LiveNavigation);
            if(args.FirstOrDefault(x=>x.StartsWith("perf33-")) is {} perf)RunUI(()=>Performance(perf[7..]));
            if(args.Contains("smoke33"))
            {
                Require(Path.TrimEndingDirectorySeparator(Environment.CurrentDirectory)==Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),"working directory");
                Require(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)=="3.5.11","version 3.5.11");
                Require(LanguageNet.Read("открой блокнот").Score>0&&LanguageNet.Error==null,"local intent assets");
                using(var speech=new SpeechModels())
                    Require(speech.Decode(VoiceOut.TestAudio("Скай, нажми плюс")).Contains("плюс",StringComparison.OrdinalIgnoreCase),"local speech models");
                Paths.Trial=true;
                RunUI(async ()=>{
                    using var c=new Controller(true);
                    try{
                        Require(!c.Settings.Listen&&!c.Settings.Warm&&!c.Studio.Startup.IsEnabled,"trial isolated defaults");
                        Require((await c.Agent.Request("Сделай доклад про Байкал",default)).Contains("Сколько страниц"),"Office follow-up");
                    }finally{c.Studio.ClosingNow=true;c.Studio.Close();c.Island.Close();}
                });
            }
            if(args.Contains("focus33"))RunUI(CheckFields);
            if(args.Contains("project33"))RunUI(CheckProject);
            if(args.Contains("library34"))RunUI(LibraryChecks);
            if(args.Contains("sky35"))RunUI(Sky35Checks);
            if(args.Contains("glassdock"))RunUI(DockChecks);
            if(args.Contains("dock357"))RunUI(Dock357Checks);
            if(args.Contains("offlineweights"))RunUI(async ()=>{
                Require(IsolatedDockDesktop(),"isolated setup");
                var src=Path.GetFullPath(Path.Combine(Paths.Home,"..","..","..","dist","Sky-3.5.11","Qwen"));
                int percent=0;
                await OfflineWeights.Install(src,Paths.Data("modeltest"),n=>percent=n,default);
                Require(percent==100&&File.Exists(Paths.Data(@"modeltest\manifests\registry.ollama.ai\library\qwen3.5\4b")),"offline model installed");
            });
            if(args.Contains("pilot"))RunUI(PilotChecks);
            if(args.Contains("dock359"))RunUI(Dock359Checks);
        if(args.Contains("link35-pipe"))RunUI(LinkFixture);
        if(args.Contains("layout34"))RunUI(ProjectLayout);
        if(args.Contains("mixer34"))RunUI(MixerChecks);
if(args.Contains("session34"))RunUI(SessionChecks);
            if(args.Contains("sources33"))RunUI(CheckSources);
            if(args.Contains("core33"))RunUI(CheckCore);
            if(args.Contains("update32"))RunUI(UpdateChecks);
            if (args.Contains("actions")) RunUI(CheckActions);
            if(args.Contains("gaming")) RunUI(CheckPlays);
            if(args.Contains("deskpage")) RunUI(CheckStudioWeb);
            if(args.Contains("extras"))RunUI(ExtrasCheck);
            if(args.Contains("office"))RunUI(OfficeCheck);
            if(args.Contains("films"))RunUI(CheckCinema);
            if(args.Contains("catalogues"))RunUI(CatalogueCheck);
            if(args.Contains("routes31"))RunUI(NewIntents);
            if(args.Contains("source31"))RunUI(LiveWebCheck);
            if(args.Contains("symbols"))RunUI(CheckSymbols);
            if(args.Contains("iconslive"))RunUI(CheckIconWindow);
            if(args.Contains("iconsweb"))RunUI(CheckIconPage);
            if(args.Contains("desktop-dictation-asr")){
                using var wav=new WaveFileReader(Path.Combine(Paths.Models,"example.wav"));
                Require(wav.WaveFormat.SampleRate==16000&&wav.WaveFormat.Channels==1&&wav.WaveFormat.BitsPerSample==16,"bundled mono speech fixture");
                byte[] pcm=new byte[(int)wav.Length];int size=0;
                for(int n;(n=wav.Read(pcm,size,pcm.Length-size))>0;)size+=n;
                var samples=new float[size/2];
                for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(pcm,i*2)/32768f;
                using var speech=new SpeechModels();
                string decoded=speech.Decode(samples);
                Require(decoded.Trim().Length>4,"local recognizer decodes bundled WAV ("+decoded.Length+" characters)");
                var stream=new StreamingVoice(speech);
                var parts=new List<string>();
                stream.Final=(words,audio,ms,draft)=>{if(!string.IsNullOrWhiteSpace(words))parts.Add(words);};
                stream.Push(new float[16000]);stream.Push(samples);stream.Push(new float[16000]);stream.Flush();
                Require(parts.Count>0,"streaming ASR produces dictation segments");
            }
            if(args.Contains("desktop-dictation")){
                Require(DesktopTextTarget.Clean("  раз\nдва\tтри  ")=="раз два три","dictation cleans control characters");
                Require(DesktopTextTarget.Valid("Привет")&&!DesktopTextTarget.Valid("")&&!DesktopTextTarget.Valid("x\n")&&!DesktopTextTarget.Valid(new string('x',2501)),"dictation length and control bounds");
                RunUI(async ()=>{
                    var panel=new DictationDraft("Блокнот","Проверка","Win + Alt + F");
                    Require(panel.Entry.Text=="Проверка"&&!panel.ShowActivated&&panel.Topmost,"non-activating preview");
                    panel.Close();await Task.CompletedTask;
                });
            }
            if(args.Contains("boundreply"))RunUI(CheckBoundReply);
            if(args.Contains("capsule"))RunUI(CheckCapsule);
            if (args.Contains("style")) RunUI(CheckStyle);
            if (args.Contains("compare")) RunUI(CheckCompare);
            if (args.Contains("checkout")) RunUI(CheckBasket);
            if (args.Contains("shops")) RunUI(CheckShops);
            if (args.Contains("palette")) RunUI(CheckPalette);
            if (args.Contains("colour")) RunUI(CheckPlot);
            if (args.Contains("ink")) RunUI(InkCheck);
            if(args.Contains("brain")){
                var rows=File.ReadAllLines(Path.GetFullPath(Path.Combine(Paths.Data("tests.txt"),"..","..","training","holdout.tsv")));
                int ok=0;var ms=new List<double>();
                var sw=Stopwatch.StartNew();
                Require(LanguageNet.Read("открой блокнот").Score>0,"ONNX "+LanguageNet.Error);
                Note("Cold "+sw.ElapsedMilliseconds+" ms");
                foreach(var row in rows){
                    string[] pair=row.Split('\t');
                    sw.Restart();var v=LanguageNet.Read(pair[1]);ms.Add(sw.Elapsed.TotalMilliseconds);
                    if(v.Kind==pair[0])ok++;
                    var line=Language.Strip(pair[1]);var r=LanguageNet.Resolve(pair[1],line,v);
                    if(r!=line||v.Kind!=pair[0])Note($"{v.Kind} {v.Score:F2} {pair[1]} => {r} | {v.Subject}");
                }
                ms.Sort();Require(ok>=rows.Length*.9,$"CPU {ok}/{rows.Length} median {ms[ms.Count/2]:F3} p95 {ms[(int)(ms.Count*.95)]:F3} ms");
            }
            if (args.Contains("play")){
                string[] inputs=["зайди в а дезерт в роблоксе","открой роблокс и зайди в плейс A desrt","найди в роблоксе брукхейвен","открой плейс 107467295209358","открой https://www.roblox.com/games/107467295209358/A-desrt","запусти сам Roblox"];
                var wanted=new[]{"A desrt","A desrt","Brookhaven","107467295209358","107467295209358",""};
                for(int i=0;i<inputs.Length;i++){var r=PlayerClient.Parse(inputs[i]);Require(r?.Query==wanted[i],inputs[i]+" => "+r?.Query);}
                Require(PlayerClient.Parse("открой Roblox Studio")==null&&PlayerClient.Parse("не заходи в плейс")==null,"avoid studio and negation");
                var player=PlayerClient.ActivePlayer();
                Require(player?.Source==SourceKind.Desktop&&File.Exists(player.Launch)&&player.Exe==PlayerClient.ProtocolPath(),"Roblox current desktop link matches live protocol");
                var games=PlayerClient.Search("A desrt",default).GetAwaiter().GetResult();
                Require(games.Length>1&&games[0].Id=="107467295209358","Roblox search · "+games.Length+" · "+games.First().Name);
            }
            if (args.Contains("routes")){
                foreach(var (phrase,detail) in new (string,int)[]{("по-быстрому нарисуй закат",-1),("нарисуй по бвстрому дом",-1),("нарисуй детализированный рисунок заката в лесу",1),("не спеши нарисуй пейзаж",1),("нарисуй кота",0)}){
                    var art=Language.Drawing(phrase);
                    Require(art!=null&&Agent.ArtDetail(art)==detail,phrase);
                }
                Require(MessageParser.Parse("напиши и отправь Варе в тг что я задержусь") is {App:"Telegram",Send:true,Person:"Варе",Body:"я задержусь"},"direct message");
                Require(MessageParser.Parse("напиши и отправь Варе в тг что я задержусь но не отправляй") is {Send:false},"negative send");
                Require(ShopQuery.Parse("добавь второй",ShopSite.Ozon) is {Choice:2,Basket:true,Pay:false},"shop follow-up");
                Require(VoiceEngine.NeedsMore("поищи")&&!VoiceEngine.NeedsMore("найди мой файл"),"pause in dictation");
                Require(SteamShelf.Rank("ассасин скрид","Assassin’s Creed Odyssey")==0,"steam alias");
                Note("Steam installed · "+SteamShelf.Games().Count);
            }
            if (args.Contains("edit")) RunUI(async ()=>{
                MediaTools.Folder=Path.GetFullPath(Path.Combine(Paths.Home,".."));
                var ct=CancellationToken.None;
                await MediaTools.Ready(ct);
                string temp=Agent.NewFolder();
                string one=Path.Combine(temp,"one.mp4"),two=Path.Combine(temp,"two.mp4");
                await MediaTools.Run(temp,["-f","lavfi","-i","testsrc2=s=320x240:r=24:d=2","-c:v","libx264",one],ct);
                await MediaTools.Run(temp,["-f","lavfi","-i","color=c=red:s=192x108:r=30:d=1","-c:v","libx264",two],ct);
                string photo=await Editing.Make([Path.Combine(AppContext.BaseDirectory,"Assets","MonaLisa.jpg")],new Cuts(Gray:true,Width:240,Rotate:90),Agent.NewFolder(),ct);
                var pi=await MediaTools.Probe(photo,ct);Require(pi.Width==240&&pi.Height<240,"photo rotated resized and filtered");
                string cut=await Editing.Make([one],new Cuts(Start:.4,End:1.6,Speed:1.5,Aspect:"9:16",Caption:"Скай",Mute:true,Fade:.15),Agent.NewFolder(),ct);
                var ci=await MediaTools.Probe(cut,ct);
                Note(ci.ToString());Require(!ci.Audio&&ci.Width<ci.Height&&ci.Seconds is >.7 and <1.0,"vertical trim speed caption mute fade");
                string joint=await Editing.Make([one,two],new Cuts(),Agent.NewFolder(),ct);
                var ji=await MediaTools.Probe(joint,ct);
                Note(ji.ToString());Require(ji.Seconds is >2.95 and <3.15,"concatenate different sizes and fps");
                Require(File.Exists(one)&&File.Exists(two),"non-destructive");
            });
            if (args.Contains("brushes")) RunUI(BrushSheet);
            if (args.Contains("tools")) RunUI(InspectPaint);
            if (args.Contains("canvas")) RunUI(CanvasInfo);
            if (args.Contains("note")) RunUI(CheckNote);
            if (args.Contains("network")) RunUI(NetworkCheck);
            if (args.Contains("media")) RunUI(CheckPlayer);
            if (args.Contains("clients")) RunUI(ClientSurface);
            if (args.Contains("files")) RunUI(CheckFiles);
            if (args.Contains("devices")) RunUI(CheckDevices);
            if (args.Contains("window")) RunUI(TestWindows);
            if (args.Contains("browser")) RunUI(BrowserCheck);
            if (args.Contains("meaning")) RunUI(CheckMeaning);
            if (args.Contains("sunset")||args.Contains("canvas-again")) RunUI(async ()=>{
                var p=new SkyPointer();var a=new Agent(new Settings(),p);
                string last="";a.Progress=s=>{if(last!=s){last=s;Note(s);}};
                try{
                    string result;
                    if(args.Contains("canvas-again")){
                        var reference=Directory.GetFiles(Paths.Data("Creations"),"drawing.png",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
                        result=await a.PaintColors(reference,false,false,default);
                    }else result=await a.Request("Нарисуй пробный детализированный и красивый рисунок заката в лесу в Пэйнте",default);
                    Note(result);Require(result.StartsWith("Провёл штрихов")&&File.Exists(result.Split('\n').Last()),"Paint finished");
                }finally{a.CloseFeed();p.Close();}
            });
            if (args.Contains("draw")) RunUI(async ()=>{
                var p=new SkyPointer();
                try{
                    var a=new Agent(new Settings(),p);
                    var answer=await a.Request("Слушай, можешь нарисовать мне крошечного котёнка в скафандре, который сидит на Луне и ловит звёзды удочкой, в стиле акварельной книжной иллюстрации?",default);
                    Note(answer);Require(File.Exists(answer.Split('\n').Last()),"new artwork created");
                }finally{p.Close();}
            });
            if (args.Contains("draft")) RunUI(TestDrafts);
            if (args.Contains("feed")) RunUI(CheckFeed);
            if (args.Contains("workflow")) RunUI(Workflow);
            if (args.Contains("full")) RunUI(CheckApp);
            if (args.Contains("calc")) RunUI(CheckCalculator);
            if (args.Contains("glass")) RunUI(CheckGlass);
            if (args.Contains("pet")) PetPreview();
            if (args.Contains("pointer")) PointerPreview();
            if (args.Contains("catalog"))
            {
                var app=new Catalog();
                var tm=Stopwatch.StartNew();
                app.Refresh();
                Note($"Catalog {app.Entries.Length} · launchable {app.Entries.Count(a=>a.CanRun)} · {tm.ElapsedMilliseconds} ms");
                foreach(var entry in app.Entries.Where(e=>Regex.IsMatch(e.Name,"assas|creed|assass|cod(a|e|o)|klaud|claude|koda|desktop|десктоп|кода|ассас|крид|ubisoft|qoda|qoder|codex|kde|opera|discord|roblox",RegexOptions.IgnoreCase))) Note("candidate: "+entry.Name+" · "+entry.Source+" · "+entry.ProcessKey);
                foreach(var k in new[]{"Калькулятор","Блокнот","Пейнт","кодекс","роблокс студио","дискорд","телеграм","блендер","годот","стим","ассасин скрид","кода дэсктоп","дотифай","фортнайт","фортик","эдж","проводник","гугл","телегу","дс","Outlook","Gmail","Яндекс Музыка"})
                {
                    try {var a=app.Resolve(k);Note(k+" => "+a.Name+" · "+a.Source+" · "+a.ProcessKey);}
                    catch(Exception ex){Note(ex.Message);}
                }
            }
            if (args.Contains("mic")) ProbeMic();
            if (args.Contains("asr")) TestSpeech();
            if (args.Contains("stream")) TestStream();
            Note("ALL PASS");
            return 0;
        }
        catch (Exception ex) { Note(ex.ToString()); return 1; }
    }
    static void ProbeMic()
    {
        var mic = Microphone.Select("fifine");
        using var mm = new MMDeviceEnumerator();
        using var device = mm.GetDevice(mic.Id);
        using var cap = new WasapiCapture(device);
        Note($"{mic.Name} · mute={device.AudioEndpointVolume.Mute} · volume={device.AudioEndpointVolume.MasterVolumeLevelScalar:0.00} · {cap.WaveFormat}");
        var converter = new MicConverter(cap.WaveFormat);
        long count = 0;
        double energy = 0, peak = 0;
        cap.DataAvailable += (_, e) =>
        {
            var v = converter.Read(e.Buffer, e.BytesRecorded);
            count += v.Length;
            foreach (float a in v) { energy += a * a; peak = Math.Max(peak, Math.Abs(a)); }
        };
        using var stopped = new ManualResetEventSlim();
        cap.RecordingStopped += (_,_) => stopped.Set();
        cap.StartRecording();
        Thread.Sleep(2100);
        cap.StopRecording();
        stopped.Wait(2000);
        Note($"samples={count} rms={Math.Sqrt(energy / Math.Max(1, count)):0.000000} peak={peak:0.000000}");
        Require(count > 22000 && mic.Name.Contains("fifine", StringComparison.OrdinalIgnoreCase), "FIFINE capture");
    }
    static void TestStream()
    {
        using var models=new SpeechModels();
        var live=new StreamingVoice(models);
        int wake=0, early=0;
        var synth=new [] {"Скай, открой калькулятор","Скай, запусти блокнот","Скайдайв, нажми на кнопку плюс","Скай, привет","Скай, открой браузер","Скай, покажи курсор","Скай", "Скай, запусти Paint", "Сегодня хорошая погода"};
        live.Final=(text,audio,ms,draft)=>
        {
            Note($"{text} -> {Wake.Split(text)??"IGNORED"} | {ms} ms final | early={draft}");
            if(Wake.Split(text)!=null)wake++;
            if(draft)early++;
        };
        foreach(string phrase in synth)
        {
            live.Push(new float[16000]);
            live.Push(VoiceOut.TestAudio(phrase));
            live.Push(new float[16000]);
        }
        live.Flush();
        Note($"matched={wake} early={early}");
    }
    static void TestSpeech()
    {
        var timer = Stopwatch.StartNew();
        using var models = new SpeechModels();
        Note($"Model init {timer.ElapsedMilliseconds} ms");
        var profile = new VoiceIdentity();
        string[] phrases = { "Скай, открой калькулятор", "Скай, запусти блокнот", "Скайдайв, нажми на кнопку плюс", "Скай, привет", "Скай, открой браузер", "Скай, покажи курсор" };
        int heard = 0;
        foreach (var phrase in phrases)
        {
            var samples = VoiceOut.TestAudio(phrase);
            timer.Restart();
            string decoded = models.Decode(samples);
            var decodeMs = timer.ElapsedMilliseconds;
            var vector = models.Signature(samples);
            Note($"{phrase} -> {decoded} · {decodeMs} ms + {timer.ElapsedMilliseconds - decodeMs} ms · {vector?.Length} dims");
            if (vector != null && !profile.HasProfile) Note("enroll=" + profile.Enroll(vector));
            else Note("match=" + profile.Accepts(vector));
            if (Wake.Split(decoded) != null) heard++;
            models.Vad.Reset();
            var padded = new float[8192 + samples.Length + 16000];
            Array.Copy(samples, 0, padded, 8192, samples.Length);
            for (int offset = 0; offset + 512 <= padded.Length; offset += 512)
                models.Vad.AcceptWaveform(padded[offset..(offset + 512)]);
            while (!models.Vad.IsEmpty())
            {
                var segment = models.Vad.Front();
                int st = (int)Math.Clamp(segment.Start - 6400, 0, padded.Length);
                Note($"VAD {segment.Start} (+{segment.Samples.Length}) -> " + models.Decode(padded[st..(int)Math.Clamp(segment.Start + segment.Samples.Length + 1600, st, padded.Length)]));
                models.Vad.Pop();
            }
        }
        Note($"Wake hits {heard}/{phrases.Length}");
    }
}
