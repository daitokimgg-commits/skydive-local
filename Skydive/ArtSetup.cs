using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace Skydive;
internal static class ArtSetup
{
    internal static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkydiveLocal","Illustrator");
    record Part(string name,string url,long bytes,string sha256);
    static Part[] Parts()=>JsonSerializer.Deserialize<Part[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Assets","ArtModels.json")))!;
    internal static bool Ready=>File.Exists(Path.Combine(Root,"sd-cli.exe"))&&File.Exists(Path.Combine(Root,"stable-diffusion.dll"))&&
        Parts().Where(p=>!p.name.EndsWith(".zip")).All(p=>new FileInfo(Path.Combine(Root,p.name)) is {Exists:true} info&&info.Length==p.bytes);
    static async Task<bool> Matches(string path,Part item,CancellationToken ct)
    {
        if(!File.Exists(path)||new FileInfo(path).Length!=item.bytes)return false;
        await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*256,FileOptions.Asynchronous|FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(input,ct)).Equals(item.sha256,StringComparison.OrdinalIgnoreCase);
    }
    internal static async Task Download(Action<string,int> progress,CancellationToken ct)
    {
        Directory.CreateDirectory(Root);
        using var http=new HttpClient{Timeout=TimeSpan.FromMinutes(8)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SkydiveLocal/2.2");
        var parts=Parts();
        long total=parts.Sum(p=>p.bytes),done=0;
        var buf=new byte[512*1024];
        foreach(var item in parts)
        {
            string dest=Path.Combine(Root,item.name),tmp=dest+".part";
            int Percent(long n)=>(int)Math.Min(100,(done+n)*100/total);
            progress("Проверяю "+item.name,Percent(0));
            if(!await Matches(dest,item,ct))
            {
                for(int attempt=0;;attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        long received=File.Exists(tmp)?new FileInfo(tmp).Length:0;
                        if(received>item.bytes)received=0;
                        if(received<item.bytes)
                        {
                            using var request=new HttpRequestMessage(HttpMethod.Get,item.url+"?download=true");
                            if(received>0)request.Headers.Range=new(received,null);
                            using var res=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
                            res.EnsureSuccessStatusCode();
                            if(res.StatusCode!=HttpStatusCode.PartialContent)received=0;
                            else if(res.Content.Headers.ContentRange?.From!=received)throw new IOException("Некорректный диапазон загрузки.");
                            await using var read=await res.Content.ReadAsStreamAsync(ct);
                            await using var write=new FileStream(tmp,received==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.Read,buf.Length,true);
                            long last=0;
                            while(true)
                            {
                                int n=await read.ReadAsync(buf,ct).AsTask().WaitAsync(TimeSpan.FromMinutes(2),ct);
                                if(n==0)break;
                                if(received+n>item.bytes)throw new IOException("Размер загрузки отличается от ожидаемого.");
                                await write.WriteAsync(buf.AsMemory(0,n),ct);received+=n;
                                if(Environment.TickCount64-last>150)
                                {
                                    last=Environment.TickCount64;
                                    progress($"Рисование · {item.name}\n{(done+received)/1000000} из {total/1000000} МБ",Percent(received));
                                }
                            }
                        }
                        progress("Проверяю целостность "+item.name,Percent(received));
                        if(received!=item.bytes)throw new IOException("Загрузка не завершена.");
                        if(!await Matches(tmp,item,ct)){File.Delete(tmp);throw new IOException("Повреждён загруженный файл.");}
                        File.Move(tmp,dest,true);break;
                    }
                    catch(Exception ex)when(attempt<3&&!ct.IsCancellationRequested&&ex is IOException or HttpRequestException or TaskCanceledException or TimeoutException)
                    {
                        progress("Продолжаю загрузку "+item.name,Percent(0));
                        await Task.Delay((attempt+1)*1600,ct);
                    }
                }
            }
            if(item.name.EndsWith(".zip"))
            {
                using var archive=ZipFile.OpenRead(dest);
                foreach(var e in archive.Entries)
                {
                    string name=Path.GetFileName(e.Name);
                    if(name!="sd-cli.exe"&&!name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&!name.Contains("LICENSE",StringComparison.OrdinalIgnoreCase))continue;
                    e.ExtractToFile(Path.Combine(Root,name),true);
                }
            }
            done+=item.bytes;
        }
        if(!Ready)throw new IOException("Отсутствуют компоненты рисования.");
        progress("Рисование готово",100);
    }
}
