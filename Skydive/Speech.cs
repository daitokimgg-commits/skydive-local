using SherpaOnnx;
using System.Security.Cryptography;
using System.Speech.Synthesis;
using System.Speech.AudioFormat;
using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace Skydive;

internal sealed class SpeechModels : IDisposable
{
    // Owned by the speech worker. Only VAD is needed to listen for speech.
    private OfflineRecognizer? asr;
    private SpeakerEmbeddingExtractor? speaker;
    private readonly OfflineRecognizerConfig config;
    private readonly SpeakerEmbeddingExtractorConfig sc;
    private long decodeAt,speakerAt;
    internal void ReleaseIdle(long now)
    {
        if(asr!=null&&now-decodeAt>=120000){asr.Dispose();asr=null;}
        if(speaker!=null&&now-speakerAt>=90000){speaker.Dispose();speaker=null;}
    }
    public VoiceActivityDetector Vad { get; }
    public SpeechModels()
    {
        string Model(string name)
        {
            string path = Path.Combine(Paths.Models, name);
            if (!File.Exists(path)) throw new FileNotFoundException("Запусти установщик для загрузки голосовых моделей.", name);
            return Path.GetRelativePath(Environment.CurrentDirectory, path);
        }
        config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = 16000;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.NeMoCtc.Model = Model("model.int8.onnx");
        config.ModelConfig.Tokens = Model("tokens.txt");
        config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 3, 2, 4);
        config.ModelConfig.Provider = "cpu";
        var vc = new VadModelConfig();
        vc.SileroVad.Model = Model("silero.onnx");
        vc.SileroVad.Threshold = .40f;
        vc.SileroVad.MinSilenceDuration = .295f;
        vc.SileroVad.MinSpeechDuration = .17f;
        vc.SileroVad.MaxSpeechDuration = 19;
        vc.SileroVad.WindowSize = 512;
        vc.SampleRate = 16000;
        vc.NumThreads = 1;
        sc = new SpeakerEmbeddingExtractorConfig { Model = Model("speaker.onnx"), NumThreads = 2, Provider = "cpu" };
        Vad = new VoiceActivityDetector(vc, 32);

    }

    public string Decode(float[] samples)
    {
        if (samples.Length < 2400) return "";
        double dc=0,sum=0;
        foreach(float f in samples){dc+=f;sum+=f*f;}
        dc/=samples.Length;
        double power=Math.Sqrt(Math.Max(0,sum/samples.Length-dc*dc));
        if(power<.00028)return "";
        double boost=Math.Clamp(.052/power,.45,8);
        var clean=new float[samples.Length+1440];
        for(int i=0;i<samples.Length;i++)clean[i]=(float)Math.Clamp((samples[i]-dc)*boost,-.995,.995);
        samples=clean;
        asr??=new OfflineRecognizer(config);
        decodeAt=Environment.TickCount64;
        using var stream = asr.CreateStream();
        stream.AcceptWaveform(16000, samples);
        asr.Decode(stream);
        return stream.Result.Text.Trim();
    }
    public float[]? Signature(float[] samples)
    {
        if (samples.Length < 4400) return null;
        if(samples.Length<14400){
            var padded=new float[14400];
            for(int i=0;i<padded.Length;i++)padded[i]=samples[i%samples.Length];
            samples=padded;
        }
        speaker??=new SpeakerEmbeddingExtractor(sc);
        speakerAt=Environment.TickCount64;
        using var stream = speaker.CreateStream();
        stream.AcceptWaveform(16000, samples);
        stream.InputFinished();
        if (!speaker.IsReady(stream)) return null;
        var v = speaker.Compute(stream);
        var n = MathF.Sqrt(v.Sum(x => x * x));
        if (n < 1e-6f || !float.IsFinite(n)) return null;
        for (int i = 0; i < v.Length; i++) v[i] /= n;
        return v;
    }
    public void Dispose() { Vad.Dispose();asr?.Dispose();speaker?.Dispose(); }
}

internal sealed class VoiceIdentity
{
    const string Name = "speaker.sky";
    private float[][]? saved;
    private readonly List<float[]> pending = new();
    public bool HasProfile => saved != null;
    public bool Broken { get; private set; }
    public int Count => pending.Count;
    public static double Similarity(float[] a, float[] b)
    {
        if (a.Length != b.Length) return -1;
        double s = 0;
        for (int i = 0; i < a.Length; ++i) s += a[i] * b[i];
        return s;
    }
    public VoiceIdentity()
    {
        if (!File.Exists(Paths.Data(Name))) return;
        try
        {
            if (new FileInfo(Paths.Data(Name)).Length > 200_000) throw new InvalidDataException();
            var data = ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(Name)), null, DataProtectionScope.CurrentUser);
            var v = JsonSerializer.Deserialize<float[][]>(data);
            if (v is not { Length: 3 } || v.Any(a => a == null || a.Length < 64 || a.Length > 1024 ||
                !double.IsFinite(Similarity(a, a)) || Math.Abs(Similarity(a, a) - 1) > .01))
                throw new InvalidDataException();
            saved = v;
        }
        catch (Exception ex) { Broken = true; Paths.Log("speaker-load", ex); }
    }
    public void Reset() => pending.Clear();
    public void Remove() { File.Delete(Paths.Data(Name)); saved = null; Broken = false; Reset(); }
    public bool Enroll(float[] v)
    {
        if (pending.Count > 0 && pending.Average(r => Similarity(r, v)) < .36) return false;
        if (pending.Count < 2) { pending.Add(v); return true; }
        var refs = pending.Append(v).ToArray();
        Paths.SaveBytes(Name, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(refs), null, DataProtectionScope.CurrentUser));
        saved = refs;
        Broken = false;
        Reset();
        return true;
    }
    public bool Accepts(float[]? v,bool shortReply=false)
    {
        if(Broken)return false;
        var refs=saved;
        if(refs==null)return true;
        if(v==null||v.Length!=refs[0].Length)return false;
        var scores=refs.Select(r=>Similarity(r,v)).Order().ToArray();
        if(scores[1]>=.41&&scores.Average()>=.39)return true;
        // A normalized centroid is less affected by an outlying enrollment phrase.
        double length=Math.Sqrt(Math.Max(.01,3+2*(Similarity(refs[0],refs[1])+Similarity(refs[1],refs[2])+Similarity(refs[0],refs[2]))));
        double fused=scores.Sum()/length;
        return scores[2]>=(shortReply?.36:.395)&&scores[1]>=(shortReply?.30:.325)&&fused>=(shortReply?.37:.407);
    }
    // An additional view for speaker matching. Suppress desk rumble, silent gaps
    // and isolated spikes without lowering the enrolled voice threshold.
    internal static float[] Isolate(float[] clip)
    {
        const int n=320;int blocks=clip.Length/n;
        if(blocks<15)return clip;
        var y=new float[clip.Length];var power=new double[blocks];float prior=0,hp=0;
        for(int i=0;i<blocks*n;i++){
            hp=.965f*(clip[i]-prior+hp);prior=clip[i];y[i]=hp;power[i/n]+=hp*hp;
        }
        var sorted=power.Order().ToArray();double peak=sorted[blocks*4/5];
        double gate=Math.Max(.00004,Math.Min(peak*.09,Math.Max(peak*.008,sorted[blocks/8]*2.2)));
        float gain=(float)Math.Clamp(.075*Math.Sqrt(n/Math.Max(.0001,peak)),.6,6);
        var clean=new List<float>(clip.Length);
        for(int k=0;k<blocks;k++){
            if(power[k]<gate&&(k==0||power[k-1]<gate)&&(k==blocks-1||power[k+1]<gate))continue;
            for(int j=0;j<n;j++)clean.Add((float)Math.Tanh(y[k*n+j]*gain));
        }
        return clean.ToArray();
    }
    internal static float[] SpeechOnly(float[] input)
    {
        const int frame=320;
        if(input.Length<frame*12)return input;
        var powers=new List<double>();
        for(int p=0;p+frame<=input.Length;p+=frame)
        {
            double e=0;for(int j=p;j<p+frame;j++)e+=input[j]*input[j];
            powers.Add(Math.Sqrt(e/frame));
        }
        var sorted=powers.Order().ToArray();
        double strong=sorted[(int)(sorted.Length*.88)];
        if(strong<.0005)return [];
        double gate=Math.Max(.0003,Math.Min(strong*.25,Math.Max(strong*.055,sorted[sorted.Length/10]*2)));
        int first=powers.FindIndex(x=>x>=gate),last=powers.FindLastIndex(x=>x>=gate);
        if(first<0||last-first<7)return [];
        var result=input[(Math.Max(0,first-3)*frame)..Math.Min(input.Length,(last+4)*frame)];
        double offset=result.Average();double gain=Math.Clamp(.12/strong,.4,6);
        for(int i=0;i<result.Length;i++)result[i]=(float)Math.Clamp((result[i]-offset)*gain,-.99,.99);
        return result;
    }
}

internal static class Wake
{
    private static readonly Regex Prefix = new(
        @"^\s*(?:(?:эй|слушай|привет|окей|здравствуй)[\s,.:;!?—-]+)?(?:(?:с?s|с)[кk][аa]?[ийy](?:[ -]?(?:д[аэ]?й[вф]|даев|драйв|dive))?|sky(?:[ -]?dive)?)\b[\s,.:;!?—-]*(.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static string? Split(string text)
    {
        text=Regex.Replace(text,@"^\s*(?:(?:слушай|слушай-ка|окей|привет|эй|ну|алло|так|а|давай|ладно|йо|слышишь|слушай сюда|блин|так вот|здарова|здравствуй|приветик|бро|братан|хэй|ей|ок)[\s,.:;!?—-]+){0,4}(?:мини[- ]?)?(?:скай[- ]?(?:дайв|дайф|даев|драйв|дэйв|даив|дайвэ|дэив)|скай|скаи|с кай|ска й|скайчик|скайка|скаечек|скай дайф|sky[ -]?dive|sky)(?=$|[\s,.:;!?—-]|открой|найди|напиши|запусти|покажи|включи|нажми|закрой|сделай|нарисуй|скажи|пригласи|жми|зайди|поищи|сравни|прими|дай|подбери|ответь|отправь|пометь|отметь)","Скай ",RegexOptions.IgnoreCase);
        var match = Prefix.Match(text);
        if (!match.Success) return null;
        string value = match.Groups[1].Value.Trim();
        if (value.Length == 0 && text.TrimStart().StartsWith("привет", StringComparison.OrdinalIgnoreCase)) return "Привет";
        return value;
    }
}

internal sealed record Microphone(string Id, string Name, bool Default)
{
    internal static List<Microphone> All()
    {
        using var mm = new MMDeviceEnumerator();
        string? id = null;
        try { using var dev = mm.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia); id = dev.ID; }
        catch { }
        var list = new List<Microphone>();
        foreach (var dev in mm.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (dev) list.Add(new Microphone(dev.ID, dev.FriendlyName, dev.ID == id));
        return list;
    }
    internal static Microphone Select(string choice)
    {
        var list = All();
        var pick = choice switch
        {
            "" => list.FirstOrDefault(x => x.Default),
            "fifine" => list.FirstOrDefault(x => x.Name.Contains("fifine", StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault(x => x.Default),
            _ => list.FirstOrDefault(x => x.Id == choice)
        };
        return pick ?? throw new InvalidOperationException("Микрофон недоступен. Выбери другой в разделе «Голос».");
    }
}

// WASAPI mix format -> mono 16 kHz. Keep filter history and fractional phase across packets.
internal sealed class MicConverter
{
    private readonly int rate, channels, bytes;
    private readonly bool fp;
    private readonly float[] history = new float[32], kernel = new float[32];
    private int index, phase;
    public MicConverter(WaveFormat format)
    {
        rate = format.SampleRate;
        channels = format.Channels;
        bytes = format.BitsPerSample / 8;
        fp = format.Encoding == WaveFormatEncoding.IeeeFloat ||
             (format is WaveFormatExtensible e && e.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
        if (bytes < 2 || bytes > 4 || (fp && bytes != 4)) throw new NotSupportedException("Формат микрофона не поддерживается.");
        double cut = Math.Min(.455, 7200d / rate);
        for (int i = 0; i < kernel.Length; ++i)
        {
            double t = i - 15.5;
            kernel[i] = (float)(Math.Sin(2 * Math.PI * cut * t) / (Math.PI * t) * (.54 - .46 * Math.Cos(2 * Math.PI * i / 31)));
        }
        var sum = kernel.Sum();
        for (int i = 0; i < kernel.Length; ++i) kernel[i] /= sum;
    }
    public float[] Read(byte[] data, int length)
    {
        int count = length / (channels * bytes);
        float[] dst = new float[(phase + count * 16000) / rate];
        for (int i = 0, pos = 0, k = 0; i < count; ++i)
        {
            float sum = 0;
            for (int c = 0; c < channels; ++c, pos += bytes)
                sum += fp ? BitConverter.ToSingle(data, pos) : bytes switch
                {
                    2 => BitConverter.ToInt16(data, pos) / 32768f,
                    3 => ((data[pos] << 8) | (data[pos + 1] << 16) | (data[pos + 2] << 24)) / 2147483648f,
                    _ => BitConverter.ToInt32(data, pos) / 2147483648f
                };
            history[index] = Math.Clamp(sum / channels, -1, 1);
            index = (index + 1) & 31;
            phase += 16000;
            while (phase >= rate)
            {
                phase -= rate;
                float sample = 0;
                for (int j = 0; j < kernel.Length; ++j) sample += kernel[j] * history[(index + j) & 31];
                dst[k++] = sample;
            }
        }
        return dst;
    }
}

internal static class VoiceOut
{
    public static SpeechSynthesizer Russian()
    {
        var synth = new SpeechSynthesizer { Rate = 1, Volume = 78 };
        var v = synth.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "ru");
        if (v == null) { synth.Dispose(); throw new InvalidOperationException("В Windows не установлен русский голос."); }
        synth.SelectVoice(v.VoiceInfo.Name);
        return synth;
    }
    public static float[] TestAudio(string text)
    {
        using var synth = Russian();
        using var pcm = new MemoryStream();
        synth.SetOutputToAudioStream(pcm, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        synth.Speak(text);
        synth.SetOutputToNull();
        var bytes = pcm.ToArray();
        var result = new float[bytes.Length / 2];
        for (int i = 0; i < result.Length; ++i) result[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        return result;
    }
}
