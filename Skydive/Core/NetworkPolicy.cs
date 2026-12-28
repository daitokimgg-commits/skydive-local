using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace Skydive;

internal static class NetworkPolicy
{
    internal static readonly Uri Ollama=new("http://127.0.0.1:11434/");
    internal static bool PublicUrl(string address)
    {
        if(string.IsNullOrWhiteSpace(address)||address.Length>8192||address.Any(char.IsControl)||
           address.Contains('\\')||!Uri.TryCreate(address,UriKind.Absolute,out var u)||
           u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!=""||u.IsLoopback||u.HostNameType!=UriHostNameType.Dns)return false;
        try
        {
            string host=u.IdnHost.TrimEnd('.');
            return host.Length is >3 and <=253&&host.Contains('.')&&!IPAddress.TryParse(host,out _)&&
                !Regex.IsMatch(host,@"(?:^|\.)(?:localhost|local|localdomain|internal|lan|home|corp|intranet|arpa|onion)$",Language.I);
        }
        catch(UriFormatException){return false;}
    }
    // Only public unicast. Never follow a mixed DNS answer into a private network.
    internal static bool Routable(IPAddress address)
    {
        if(address.IsIPv4MappedToIPv6)address=address.MapToIPv4();
        var a=address.GetAddressBytes();
        if(address.AddressFamily==AddressFamily.InterNetworkV6)
            return (a[0]&0xe0)==0x20&&address.ScopeId==0&&
                !(a[0]==0x20&&(a[1]==2||a[1]==1&&(a[2]<2||a[2]==13&&a[3]==184)))&&
                !(a[0]==0x3f&&(a[1]&0xf0)==0xf0);
        return address.AddressFamily==AddressFamily.InterNetwork&&a[0] is not (0 or 10 or 127 or >=224)
            &&!(a[0]==100&&a[1] is >=64 and <=127)
            &&!(a[0]==169&&a[1]==254)&&!(a[0]==172&&a[1] is >=16 and <=31)
            &&!(a[0]==192&&(a[1] is 168||a[1]==0&&a[2] is 0 or 2||a[1]==88&&a[2]==99))
            &&!(a[0]==198&&(a[1] is 18 or 19||a[1]==51&&a[2]==100))
            &&!(a[0]==203&&a[1]==0&&a[2]==113);
    }
    internal static async Task<IPAddress[]> Resolve(string host,CancellationToken ct)
    {
        var addresses=await Dns.GetHostAddressesAsync(host,ct);
        if(addresses.Length==0||addresses.Any(a=>!Routable(a)))throw new HttpRequestException("Адрес источника не входит в публичную сеть.");
        return addresses;
    }
    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context,CancellationToken ct)
    {
        var endpoint=context.DnsEndPoint;
        if(endpoint.Port!=443||!PublicUrl(context.InitialRequestMessage.RequestUri?.AbsoluteUri??""))
            throw new HttpRequestException("Недоступный адрес источника.");
        var addresses=await Resolve(endpoint.Host,ct);
        foreach(var ip in addresses.OrderBy(a=>a.AddressFamily==AddressFamily.InterNetwork?0:1))
        {
            ct.ThrowIfCancellationRequested();
            var socket=new Socket(ip.AddressFamily,SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
            bool connected=false;
            try
            {
                // Use the address just checked, never resolve the hostname a second time.
                await socket.ConnectAsync(new IPEndPoint(ip,443),ct);
                connected=true;
                return new NetworkStream(socket,ownsSocket:true);
            }
            catch(SocketException){}
            finally{if(!connected)socket.Dispose();}
        }
        throw new HttpRequestException("Источник не отвечает.");
    }
    internal static HttpClient PublicClient(int seconds,bool decompress=false,int redirects=4,long buffer=3_000_000)
    {
        var sockets=new SocketsHttpHandler{
            AllowAutoRedirect=false,UseProxy=false,UseCookies=false,Credentials=null,ConnectCallback=Connect,
            AutomaticDecompression=decompress?DecompressionMethods.All:DecompressionMethods.None,
            MaxResponseHeadersLength=64,MaxConnectionsPerServer=6,PooledConnectionLifetime=TimeSpan.FromMinutes(2),
            ConnectTimeout=TimeSpan.FromSeconds(8)};
        return new HttpClient(new CheckedGet(sockets,redirects)){Timeout=TimeSpan.FromSeconds(seconds),MaxResponseContentBufferSize=buffer};
    }

    internal sealed class CheckedGet(HttpMessageHandler inner,int redirects):DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            if(request.Method!=HttpMethod.Get||request.Content!=null)throw new HttpRequestException("Только чтение источника.");
            HttpRequestMessage current=request;
            var visited=new HashSet<string>(StringComparer.Ordinal);
            try
            {
                for(int hop=0;;hop++)
                {
                    ct.ThrowIfCancellationRequested();
                    if(current.RequestUri is not {} uri||!PublicUrl(uri.AbsoluteUri))throw new HttpRequestException("Для источника нужен публичный адрес HTTPS.");
                    if(!visited.Add(uri.AbsoluteUri))throw new HttpRequestException("Зацикленное перенаправление.");
                    var response=await base.SendAsync(current,ct).ConfigureAwait(false);
                    if((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)||redirects==0)return response;
                    using(response)
                    {
                        if(hop>=redirects||response.Headers.Location is not {} location)
                            throw new HttpRequestException("Слишком много перенаправлений.");
                        var next=new Uri(uri,location);
                        if(current!=request)current.Dispose();
                        current=new HttpRequestMessage(HttpMethod.Get,next);
                        current.Headers.UserAgent.AddRangeSafe(request.Headers.UserAgent);
                        current.Headers.AcceptLanguage.AddRangeSafe(request.Headers.AcceptLanguage);
                        current.Headers.Range=request.Headers.Range;
                    }
                }
            }
            finally{if(current!=request)current.Dispose();}
        }
    }

    static void AddRangeSafe<T>(this ICollection<T> dst,IEnumerable<T> src){foreach(var item in src)dst.Add(item);}
    internal static bool TextType(string? type)=>type?.ToLowerInvariant() is
        "text/html" or "text/plain" or "text/xml" or "text/csv" or "application/json" or "application/xml" or
        "application/rss+xml" or "application/atom+xml" or "application/xhtml+xml" or "application/ld+json"||
        type?.EndsWith("+json",StringComparison.OrdinalIgnoreCase)==true;
    internal static bool DownloadType(string name,string? type)
    {
        var mime=type?.ToLowerInvariant();
        if(string.IsNullOrEmpty(mime)||mime is "text/html" or "application/xhtml+xml" or "application/javascript" or "text/javascript" or "image/svg+xml")return false;
        if(mime is "application/octet-stream" or "binary/octet-stream" or "application/download" or "application/x-download")return true;
        return Path.GetExtension(name).ToLowerInvariant() switch{
            ".pdf"=>mime=="application/pdf",
            ".png"=>mime=="image/png",".jpeg" or ".jpg"=>mime=="image/jpeg",
            ".gif"=>mime=="image/gif",".webp"=>mime=="image/webp",".bmp"=>mime=="image/bmp",
            ".msi" or ".exe"=>mime is "application/x-msdownload" or "application/x-msi" or "application/vnd.microsoft.portable-executable" or "application/x-msdos-program",
            ".json" or ".csv" or ".txt" or ".md"=>mime is "application/json" or "text/plain" or "text/csv" or "text/markdown" or "application/csv",
            ".ttf" or ".otf"=>mime.StartsWith("font/")||mime.StartsWith("application/font"),
            ".wav" or ".mp3" or ".ogg" or ".flac"=>mime.StartsWith("audio/")||mime=="application/ogg",
            ".mp4" or ".webm" or ".mov" or ".mkv"=>mime.StartsWith("video/"),
            ".glb" or ".obj" or ".stl"=>mime.StartsWith("model/")||mime=="text/plain",
            ".zip" or ".7z" or ".rar" or ".gz"=>mime is "application/zip" or "application/gzip" or "application/x-gzip" or "application/x-7z-compressed" or "application/x-zip-compressed" or "application/vnd.rar" or "application/x-rar-compressed",
            ".docx" or ".pptx" or ".xlsx"=>mime.StartsWith("application/vnd.openxmlformats-officedocument.")||mime=="application/zip",
            ".odt" or ".odp" or ".ods"=>mime.StartsWith("application/vnd.oasis.opendocument."),
            _=>false
        };
    }
}
