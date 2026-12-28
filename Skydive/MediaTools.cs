using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
namespace Skydive;

internal static class MediaTools
{
    internal static string Folder=Paths.Data("MediaTools");
    const string source="https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip";
    const string archiveHash="B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD";
    static readonly Dictionary<string,string> expected=new(){
        ["ffmpeg.exe"]="ED8F66CB877087A96F5BBB40A2944F0E764F2AD8870D5CB647360D912E62BC07",
        ["ffprobe.exe"]="DF0199F606FAA88E9AD192732A7C3987ACFB647663534C297772E17730611A08"
    };
    static readonly SemaphoreSlim mutex=new(1,1);
    static bool Match(string path,string hash){
        if(!File.Exists(path))return false;
        using var s=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s))==hash;
    }
    internal static int Setup(){
        try{Ready(default).GetAwaiter().GetResult();return 0;}
        catch(Exception e){Paths.Log("media-setup",e);return 1;}
    }
    internal static async Task Ready(CancellationToken ct)
    {
        await mutex.WaitAsync(ct);
        string file=Path.Combine(Folder,"tools.zip.part");
        try{
            if(await Task.Run(()=>expected.All(p=>Match(Path.Combine(Folder,p.Key),p.Value)),ct))return;
            Directory.CreateDirectory(Folder);
            using var client=new HttpClient{Timeout=TimeSpan.FromMinutes(8)};
            using var response=await client.GetAsync(source,HttpCompletionOption.ResponseHeadersRead,ct);
            response.EnsureSuccessStatusCode();
            await using(var stream=File.Create(file)){
                await using var remote=await response.Content.ReadAsStreamAsync(ct);
                var buf=new byte[65536];int n;
                while((n=await remote.ReadAsync(buf,ct))>0){
                    if(stream.Length+n>120000000)throw new InvalidDataException("Размер пакета изменился.");
                    await stream.WriteAsync(buf.AsMemory(0,n),ct);
                }
            }
            await Task.Run(()=>{
                if(!Match(file,archiveHash))throw new InvalidDataException("Файл FFmpeg изменился. Установку остановил.");
                using var zip=ZipFile.OpenRead(file);
                foreach(var entry in zip.Entries.Where(e=>expected.ContainsKey(e.Name)||e.Name is "LICENSE" or "README.txt")){
                    string dest=Path.Combine(Folder,entry.Name);
                    entry.ExtractToFile(dest+".new",true);
                    if(expected.TryGetValue(entry.Name,out var sha)&&!Match(dest+".new",sha))throw new InvalidDataException();
                    File.Move(dest+".new",dest,true);
                }
                File.WriteAllText(Path.Combine(Folder,"Source.txt"),source+"\nhttps://www.gyan.dev/ffmpeg/builds/\nhttps://ffmpeg.org/releases/ffmpeg-9.1.tar.xz");
            },ct);
        }finally{try{File.Delete(file);}catch{}mutex.Release();}
    }
    internal static async Task<string> Run(string dir,IEnumerable<string> args,CancellationToken ct,bool probe=false)
    {
        var info=new ProcessStartInfo(Path.Combine(Folder,probe?"ffprobe.exe":"ffmpeg.exe")){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,RedirectStandardError=true,RedirectStandardOutput=true};
        foreach(var a in probe?new[]{"-v","error"}:new[]{"-nostdin","-loglevel","error","-n","-threads","3","-filter_threads","2"})info.ArgumentList.Add(a);
        foreach(var a in args)info.ArgumentList.Add(a);
        using var p=Process.Start(info)??throw new InvalidOperationException("Не получилось запустить редактор.");
        try{p.PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
        using var stop=ct.Register(()=>{try{if(!p.HasExited)p.Kill(true);}catch{}});
        var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();ct.ThrowIfCancellationRequested();
        string error=await errors;
        if(p.ExitCode!=0){
            if(Paths.Home.Contains("work",StringComparison.OrdinalIgnoreCase))Debug.WriteLine(error);
            throw new InvalidOperationException("Не удалось обработать медиа. Проверь формат, время обрезки и свободное место.");
        }
        return await output;
    }
    internal sealed record Info(int Width,int Height,double Seconds,bool Audio);
    internal static async Task<Info> Probe(string file,CancellationToken ct)
    {
        var text=await Run(Path.GetDirectoryName(file)!,["-protocol_whitelist","file","-show_entries","stream=codec_type,width,height:format=duration","-of","json","-i",file],ct,true);
        using var json=JsonDocument.Parse(text);
        int w=0,h=0;bool sound=false;double seconds=0;
        foreach(var s in json.RootElement.GetProperty("streams").EnumerateArray()){
            if(s.GetProperty("codec_type").GetString()=="audio")sound=true;
            if(w==0&&s.TryGetProperty("width",out var width)&&s.TryGetProperty("height",out var height)){w=width.GetInt32();h=height.GetInt32();}
        }
        if(json.RootElement.TryGetProperty("format",out var f)&&f.TryGetProperty("duration",out var time))double.TryParse(time.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out seconds);
        return new(w,h,seconds,sound);
    }
}
