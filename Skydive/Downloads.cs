using System.Net;
using System.Net.Http;
namespace Skydive;

internal static class SkyDownload
{
    const long Limit=1024L*1024*1024;
    static readonly HttpClient Client=NetworkPolicy.PublicClient(35,redirects:0);
    internal static bool Public(string url)=>NetworkPolicy.PublicUrl(url);
    internal static string CleanName(string name)
    {
        name=Path.GetFileName(name.Trim()).Normalize();
        if(name.Length>155||name.Length<3||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
            Regex.IsMatch(name,@"[\p{Cf}]|^\s*\.|^(?:con|nul|prn|aux|com\d|lpt\d)\s*\.",Language.I)||
            !Regex.IsMatch(name,@"\.(?:pdf|docx|pptx|xlsx|odt|odp|ods|txt|csv|json|md|zip|7z|rar|gz|png|jpe?g|gif|webp|bmp|mp4|webm|mov|mkv|wav|mp3|ogg|flac|glb|obj|stl|ttf|otf|msi|exe)$",Language.I))
            throw new InvalidOperationException("Ссылка не ведёт на поддерживаемый файл с понятным именем.");
        return name;
    }
    internal static async Task<string> Save(string url,string folder,Action<string> progress,CancellationToken cancel)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromMinutes(15));var ct=limit.Token;
        if(!Public(url))throw new InvalidOperationException("Нужна публичная HTTPS-ссылка на файл.");
        string requestedExtension=Path.GetExtension(new Uri(url).AbsolutePath);
        for(int hops=0;hops<=5;hops++){
            if(!Public(url))throw new InvalidOperationException("Нужна публичная HTTPS-ссылка на файл.");
            var uri=new Uri(url);
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("SkydiveLocal/3.4");
            using var reply=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)reply.StatusCode is 301 or 302 or 303 or 307 or 308 && reply.Headers.Location is {} next){
                url=new Uri(uri,next).AbsoluteUri;continue;
            }
            if(reply.StatusCode!=HttpStatusCode.OK||reply.Content.Headers.ContentType?.MediaType is "text/html" or "application/xhtml+xml")
                throw new InvalidOperationException("Вместо файла сайт вернул страницу или запросил вход.");
            string name=CleanName(reply.Content.Headers.ContentDisposition?.FileNameStar??
                reply.Content.Headers.ContentDisposition?.FileName?.Trim('"')??Uri.UnescapeDataString(uri.AbsolutePath));
            if(!NetworkPolicy.DownloadType(name,reply.Content.Headers.ContentType?.MediaType))
                throw new InvalidOperationException("Тип файла не соответствует его имени.");
            if(Regex.IsMatch(name,@"\.(?:msi|exe)$",Language.I)&&(!Regex.IsMatch(uri.AbsolutePath,@"\.(?:exe|msi)$",Language.I)||
                !Path.GetExtension(name).Equals(requestedExtension,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Сайт предложил установщик вместо указанного файла.");
            var total=reply.Content.Headers.ContentLength;
            if(total>Limit)throw new InvalidOperationException("Файл больше 1 ГБ.");
            Directory.CreateDirectory(folder);
            string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".part");
            try{
                long count=0,last=0;
                await using(var stream=await reply.Content.ReadAsStreamAsync(ct))
                await using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)){
                    var block=new byte[81920];
                    while(true){
                        int n=await stream.ReadAsync(block,ct);if(n==0)break;
                        count+=n;if(count>Limit)throw new InvalidOperationException("Файл больше 1 ГБ.");
                        await file.WriteAsync(block.AsMemory(0,n),ct);
                        if(Environment.TickCount64-last>700){
                            progress(total>0?$"Загрузка · {count*100/total}%":$"Загрузка · {count/1048576} МБ");last=Environment.TickCount64;
                        }
                    }
                }
                if(count==0||total.HasValue&&count!=total)throw new IOException("Файл передан не полностью.");
                using(var check=new FileStream(tmp,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                var prefix=new byte[512];int length=check.Read(prefix);
                if(Regex.IsMatch(Encoding.UTF8.GetString(prefix,0,length).TrimStart('\ufeff',' ','\r','\n','\t'),@"^<(?:!doctype\s+html|html\b|head\b|script\b)",Language.I)||
                   name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)&&!prefix.AsSpan(0,length).StartsWith("%PDF-"u8)||
                   name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&!prefix.AsSpan(0,length).StartsWith("MZ"u8))
                    throw new InvalidOperationException("Содержимое не совпадает с заявленным файлом.");
            }
            await File.WriteAllTextAsync(tmp+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",Encoding.ASCII,ct);
                for(int i=0;i<1000;i++){
                    ct.ThrowIfCancellationRequested();
                    string target=Path.Combine(folder,i==0?name:$"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
                    try{File.Move(tmp,target,false);return target;}
                    catch(IOException)when(File.Exists(target)){}
                }
                throw new IOException("Слишком много копий файла.");
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        throw new InvalidOperationException("Слишком много перенаправлений.");
    }
}

internal sealed partial class Agent
{
    async Task<string?> DownloadRequest(string raw,CancellationToken ct)
    {
        if(!Regex.IsMatch(raw,@"^(?:скачай|скачать|загрузи файл|сохрани файл с сайта)\b",RI))return null;
        if(Regex.IsMatch(raw,@"\b(?:не|взлом\w*|парол\w*|торрент\w*)\b",RI))return "Уточни запрос на загрузку файла.";
        if(preview||guide)return "Скачать файл в «Загрузки» без запуска.";
        string url=Regex.Match(raw,@"https://[^\s<>""«»]+",RI).Value.TrimEnd('.',',');
        if(url==""&&Desk is {Dead:false,Active:not null} desk&&prefs.DeskEnabled&&desk.Active.CoreWebView2 is {} web){
            var original=web.Source;
            if(!SkyDownload.Public(original))return "Открой публичную страницу в мини-ПК.";
            string term=Regex.Replace(raw,@"\b(?:скачай|скачать|мне|файл|загрузи|отсюда|с (?:этой )?страницы|с (?:этого )?сайта|в загрузки|пожалуйста)\b"," ",RI).Trim(' ','.','«','»','"');
            const string script="""
            q=>{
              const ext=/\.(pdf|docx|pptx|xlsx|zip|7z|png|jpe?g|webp|txt|csv|mp4|glb|msi|exe)$/i;
              const links=[...document.querySelectorAll('a[href]')].filter(a=>a.protocol==='https:'&&a.getClientRects().length&&
                getComputedStyle(a).visibility==='visible'&&!a.closest('[hidden],[inert],[aria-disabled=true]')&&
                (a.hasAttribute('download')||ext.test(a.pathname))&&
                (q?decodeURI(a.pathname+' '+a.innerText+' '+a.download).toLowerCase().includes(q):!/\.(?:msi|exe)$/i.test(a.pathname)));
              return [...new Set(links.map(a=>a.href))].slice(0,3);
            }
            """;
            var found=JsonSerializer.Deserialize<string[]>(await web.ExecuteScriptAsync("("+script+")("+JsonSerializer.Serialize(term.ToLowerInvariant())+")"))??[];
            if(web.Source!=original||desk.Active?.CoreWebView2!=web)return "Вкладка изменилась. Загрузку остановил.";
            if(found.Length>1)return "Подходит несколько файлов. Назови точное имя или пришли прямую ссылку.";
            url=found.SingleOrDefault()??"";
        }
        if(!SkyDownload.Public(url))return "Пришли прямую HTTPS-ссылку или открой страницу в мини-ПК и скажи «скачай PDF с этой страницы».";
        State(Mood.Work,"Скачиваю файл");
        string path=await SkyDownload.Save(url,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Progress,ct);
        return "Скачал без запуска.\n"+path;
    }
}
