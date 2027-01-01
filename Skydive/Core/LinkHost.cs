using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Skydive;

// Chrome and Edge launch this same binary in a non-UI mode. Never start Sky to service a page.
internal static class LinkHost
{
    internal const string Id="ldbmegahnhfaakmloeonleioelbceeke";
    internal static string Name { get; private set; }="com.skydive.sky_link";
    internal static void UseTestRegistration()=>Name="com.skydive.sky_link_qa";
    internal const string Origin="chrome-extension://"+Id+"/";
    internal const string Version="3.5.10";
    internal const int Maximum=256*1024;
    internal static string Extension=>Path.Combine(AppContext.BaseDirectory,"SkyLink");
    internal static bool ProtocolCompatible(string? peer)
    {
        return System.Version.TryParse(peer,out var client)&&System.Version.TryParse(Version,out var host)&&
            client.Major==host.Major&&client.Minor==host.Minor&&client.CompareTo(host)<=0;
    }
    static readonly string[] Roots={@"Software\Google\Chrome",@"Software\Microsoft\Edge"};
    static string Key(string browser)=>browser+@"\NativeMessagingHosts\"+Name;
    static string Manifest=>Paths.Data("sky-link-host.json");
    static string Exe=>Environment.ProcessPath??throw new InvalidOperationException();
    internal static string PipeName{
        get{
            using var self=WindowsIdentity.GetCurrent();
            var value=Exe.ToUpperInvariant()+"|"+self.User?.Value;
            return "Skydive.SkyLink."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..32];
        }
    }

    static string? Registration(string root)
    {
        using var key=Registry.CurrentUser.OpenSubKey(Key(root),false);
        return key?.GetValue(null) as string;
    }
    static bool Own(string? file)=>string.Equals(file,Manifest,StringComparison.OrdinalIgnoreCase);
    internal static bool IsManagedSkyRegistration(string? file)
    {
        try{
            if(string.IsNullOrWhiteSpace(file)||!File.Exists(file))return false;
            using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
            var m=doc.RootElement;
            if(m.GetProperty("name").GetString()!=Name||m.GetProperty("type").GetString()!="stdio"||
                !m.GetProperty("allowed_origins").EnumerateArray().Select(e=>e.GetString()).SequenceEqual(new[]{Origin}))return false;
            var host=m.GetProperty("path").GetString();
            if(string.IsNullOrWhiteSpace(host)||!Path.IsPathFullyQualified(host)||!File.Exists(host)||
                !string.Equals(Path.GetFileName(host),"Skydive.exe",StringComparison.OrdinalIgnoreCase))return false;
            var managed=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkydiveLocal"))+Path.DirectorySeparatorChar;
            return Path.GetFullPath(host).StartsWith(managed,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    static bool PointsHere()
    {
        if(!File.Exists(Manifest))return false;
        using var doc=JsonDocument.Parse(File.ReadAllBytes(Manifest));
        var m=doc.RootElement;
        return m.GetProperty("name").GetString()==Name&&m.GetProperty("type").GetString()=="stdio"&&
            string.Equals(m.GetProperty("path").GetString(),Exe,StringComparison.OrdinalIgnoreCase)&&
            m.GetProperty("allowed_origins").EnumerateArray().Select(e=>e.GetString()).SequenceEqual(new[]{Origin});
    }
    internal static bool Registered
    {
        get{try{return PointsHere()&&Roots.All(r=>Own(Registration(r)));}catch{return false;}}
    }
    // Previous unpacked installs in Chrome and Edge keep their original folder.
    // Only migrate our own, older, signed-by-key manifest and never browser preferences.
    internal static void SyncLegacy(){
        if(Paths.Trial||Paths.Recovery)return;
        var legacy=Paths.Data(Path.Combine("Sky35","app","SkyLink"));
        var file=Path.Combine(legacy,"manifest.json");
        if(!File.Exists(file)||legacy.Equals(Extension,StringComparison.OrdinalIgnoreCase))return;
        using var prior=JsonDocument.Parse(File.ReadAllBytes(file));
        using var current=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Extension,"manifest.json")));
        if(prior.RootElement.GetProperty("key").GetString()!=current.RootElement.GetProperty("key").GetString()||
            !System.Version.TryParse(prior.RootElement.GetProperty("version").GetString(),out var old)||
            old>=System.Version.Parse(Version))return;
        foreach(var item in Directory.EnumerateFiles(Extension,"*",SearchOption.AllDirectories)
            .OrderBy(x=>Path.GetFileName(x)=="manifest.json"?1:0)){
            var dest=Path.Combine(legacy,Path.GetRelativePath(Extension,item));
            var folder=Path.GetDirectoryName(dest)!;
            for(var d=new DirectoryInfo(folder);d!=null&&d.FullName.Length>=Paths.Home.Length;d=d.Parent)
                if(d.Exists&&d.Attributes.HasFlag(FileAttributes.ReparsePoint))return;
            Directory.CreateDirectory(folder);
            var temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.Copy(item,temp);File.Move(temp,dest,true);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static void Register()
    {
        var ext=Path.Combine(Extension,"manifest.json");
        using var manifest=JsonDocument.Parse(File.ReadAllBytes(ext));
        var pub=Convert.FromBase64String(manifest.RootElement.GetProperty("key").GetString()??"");
        var id=string.Concat(SHA256.HashData(pub).Take(16).Select(x=>""+(char)('a'+(x>>4))+(char)('a'+(x&15))));
        if(id!=Id||manifest.RootElement.GetProperty("version").GetString()!=Version)throw new InvalidDataException("Проверь файлы расширения.");
        var previous=Roots.ToDictionary(r=>r,Registration);
        var foreign=previous.Where(x=>x.Value!=null&&!Own(x.Value)).Select(x=>x.Key).ToArray();
        if(foreign.Any(r=>!IsManagedSkyRegistration(previous[r]))||File.Exists(Manifest)&&!PointsHere())
            throw new InvalidOperationException("Сначала отключи Sky Link в другой копии Sky.");
        if(Registered)return;
        var added=new List<string>();
        var replaced=new List<string>();
        var existed=File.Exists(Manifest);
        try{
            Paths.Save("sky-link-host.json",new{name=Name,description="Sky Link · Skydive",path=Exe,type="stdio",allowed_origins=new[]{Origin}});
            foreach(var root in foreign){Remove(root,previous[root]);replaced.Add(root);}
            foreach(var root in Roots){
                if(Own(Registration(root)))continue;
                using var k=Registry.CurrentUser.CreateSubKey(Key(root),true);
                if(k.GetValue(null)!=null)throw new IOException();
                k.SetValue("",Manifest,RegistryValueKind.String);
                added.Add(root);
            }
            if(!Registered)throw new IOException("Не удалось проверить регистрацию.");
        }catch{
            foreach(var r in added)Remove(r);
            foreach(var r in replaced)try{
                var path=previous[r];if(path==null||Registration(r)!=null)continue;
                using var k=Registry.CurrentUser.CreateSubKey(Key(r),true);k.SetValue("",path,RegistryValueKind.String);
            }catch{}
            if(!existed&&File.Exists(Manifest)&&PointsHere())File.Delete(Manifest);
            throw;
        }
    }
    static void Remove(string root,string? expected=null)
    {
        using(var key=Registry.CurrentUser.OpenSubKey(Key(root),true)){
            if(key==null||!string.Equals(key.GetValue(null) as string,expected??Manifest,StringComparison.OrdinalIgnoreCase))return;
            key.DeleteValue("",false);
            if(key.SubKeyCount!=0||key.ValueCount!=0)return;
        }
        Registry.CurrentUser.DeleteSubKey(Key(root),false);
    }
    internal static void Unregister()
    {
        if(!PointsHere())return;
        foreach(var root in Roots)Remove(root);
        File.Delete(Manifest);
    }

    [DllImport("kernel32.dll")]static extern bool GetNamedPipeClientProcessId(SafePipeHandle handle,out uint pid);
    [DllImport("kernel32.dll")]static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle,out uint pid);
    internal static bool Trusted(PipeStream pipe,bool server)
    {
        try{
            uint pid;
            if(!(server?GetNamedPipeClientProcessId(pipe.SafePipeHandle,out pid):GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid)))return false;
            using var other=Process.GetProcessById((int)pid);
            return string.Equals(other.MainModule?.FileName,Exe,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    internal static async Task<byte[]> Read(Stream stream,CancellationToken cancel)
    {
        var header=new byte[4];
        await stream.ReadExactlyAsync(header,cancel);
        int size=BinaryPrimitives.ReadInt32LittleEndian(header);
        if(size<2||size>Maximum)throw new InvalidDataException();
        var body=new byte[size];
        await stream.ReadExactlyAsync(body,cancel);
        return body;
    }
    internal static async Task Write(Stream stream,byte[] body,CancellationToken cancel)
    {
        if(body.Length is <2 or >Maximum)throw new InvalidDataException();
        var frame=new byte[body.Length+4];
        BinaryPrimitives.WriteInt32LittleEndian(frame,body.Length);
        body.CopyTo(frame,4);
        await stream.WriteAsync(frame,cancel);
        await stream.FlushAsync(cancel);
    }
    internal static bool AcceptArgs(string[] args)=>args.Length is 1 or 2&&args[0]==Origin&&
        (args.Length==1||Regex.IsMatch(args[1],@"^--parent-window=\d{1,20}$"));
    internal static int Run(string[] args)
    {
        if(!AcceptArgs(args))return 2;
        try{
            using var pipe=new NamedPipeClientStream(".",PipeName,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,TokenImpersonationLevel.Identification);
            pipe.Connect(4200);
            if(!Trusted(pipe,false))return 3;
            using var input=Console.OpenStandardInput();
            using var output=Console.OpenStandardOutput();
            using var cts=new CancellationTokenSource();
            async Task Copy(Stream from,Stream to)
            {
                while(!cts.IsCancellationRequested)
                    await Write(to,await Read(from,cts.Token),cts.Token);
            }
            // Stdin can block synchronously when inherited through the Windows native host.
            var completed=Task.WhenAny(Task.Run(()=>Copy(input,pipe)),Task.Run(()=>Copy(pipe,output))).GetAwaiter().GetResult();
            cts.Cancel();
            return completed.Exception?.GetBaseException() is InvalidDataException?4:0;
        }catch{return 3;}
    }
}
