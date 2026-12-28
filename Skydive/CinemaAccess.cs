using System.Security.Cryptography;
using Microsoft.Web.WebView2.Wpf;
namespace Skydive;

internal static class CinemaAccount
{
    internal static readonly string[] Hosts=["wink.ru","www.ivi.ru","okko.tv","www.kinopoisk.ru","hd.kinopoisk.ru","www.crunchyroll.com","premier.one","start.ru","kion.ru"];
    const string FileName="cinema-contact.sky";
    internal static (string Host,string Contact) Read()
    {
        try{
            if(File.Exists(Paths.Data(FileName))){
                var plain=ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(FileName)),null,DataProtectionScope.CurrentUser);
                if(JsonSerializer.Deserialize<string[]>(plain) is [var host,var value]&&Hosts.Contains(host))return (host,value);
            }
        }catch(Exception e)when(e is IOException or CryptographicException or JsonException or UnauthorizedAccessException){}
        return ("","");
    }
    internal static void Save(string host,string contact)
    {
        if(contact==""){File.Delete(Paths.Data(FileName));return;}
        if(!Hosts.Contains(host)||!Regex.IsMatch(contact,@"^(?:[^\s@]{1,64}@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,12}|\+?\d{10,15})$"))throw new ArgumentException();
        Paths.SaveBytes(FileName,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new[]{host,contact}),null,DataProtectionScope.CurrentUser));
    }
}
internal sealed partial class SkyDesk
{
    internal static readonly Lazy<string> AccessProgram=new(()=>{
        using var s=typeof(SkyDesk).Assembly.GetManifestResourceStream("Skydive.CinemaAccess.js")!;
        using var reader=new StreamReader(s);return reader.ReadToEnd();
    });
    async Task<string> SignInToWatch(WebView2 page,CinemaPage source,CancellationToken ct)
    {
        var account=CinemaAccount.Read();
        bool opened=false,sent=false;
        var core=page.CoreWebView2;
        var start=new Uri(core.Source);
        if(!CinemaAccount.Hosts.Contains(start.IdnHost)||Cinema.Provider(start.IdnHost)!=source.Site||!start.IsDefaultPort)return "stop";
        for(int i=0;i<10;i++){
            ct.ThrowIfCancellationRequested();
            if(Dead||Active!=page||!IsVisible||!page.IsVisible||!Allowed(core.Source))return "stop";
            var uri=new Uri(core.Source);
            if(uri.GetLeftPart(UriPartial.Authority)!=start.GetLeftPart(UriPartial.Authority))return "manual";
            var args=new{origin=start.GetLeftPart(UriPartial.Authority),url=core.Source,contact=account.Host==start.IdnHost?account.Contact:"",opened,sent};
            var json=await core.ExecuteScriptAsync(AccessProgram.Value+"("+JsonSerializer.Serialize(args)+")").WaitAsync(TimeSpan.FromSeconds(4),ct);
            string state=JsonSerializer.Deserialize<string>(json)??"wait";
            if(state=="stop")return opened||sent?"manual":"stop";
            if(state=="manual")return "manual";
            if(state=="opened")opened=true;
            if(state=="sent")sent=true;
            if(state=="wait"&&i>=4)return opened||sent?"retry":"stop";
            await Task.Delay(500,ct);
        }
        return "manual";
    }
}
