using System.Security.Cryptography;

namespace Skydive;
internal static class OfflineWeights
{
    const string Manifest="D8B0F5E9760CD1682034F292D7EF72EC46F432149BE0DF7574BF2D6E92E38C04";
    internal static string Root=>Environment.GetEnvironmentVariable("OLLAMA_MODELS") is {Length:>0} p&&Path.IsPathFullyQualified(p)
        ?p:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".ollama","models");
    internal static async Task Install(string source,string root,Action<int> progress,CancellationToken ct){
        var file=Path.Combine(source,"4b");
        if(new FileInfo(file).Length>16384)throw new InvalidDataException("Повреждено описание Qwen.");
        var payload=await File.ReadAllBytesAsync(file,ct);
        if(Convert.ToHexString(SHA256.HashData(payload))!=Manifest)throw new InvalidDataException("Неверная версия Qwen.");
        using var json=JsonDocument.Parse(payload);
        var data=json.RootElement;
        var entries=data.GetProperty("layers").EnumerateArray().Append(data.GetProperty("config")).ToArray();
        long bytes=entries.Sum(x=>x.GetProperty("size").GetInt64()),done=0;
        var blobs=Path.Combine(root,"blobs");Directory.CreateDirectory(blobs);
        var buffer=new byte[1024*1024];
        foreach(var entry in entries){
            ct.ThrowIfCancellationRequested();
            string sha=entry.GetProperty("digest").GetString()![7..],name="sha256-"+sha;
            var dest=Path.Combine(blobs,name);var temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
            var size=entry.GetProperty("size").GetInt64();
            if(File.Exists(dest)){
                using var existing=File.OpenRead(dest);
                if(existing.Length==size&&Convert.ToHexString(await SHA256.HashDataAsync(existing,ct)).Equals(sha,StringComparison.OrdinalIgnoreCase)){
                    done+=size;continue;
                }
            }
            try{
                using var input=File.OpenRead(Path.Combine(source,name));
                if(input.Length!=size)throw new InvalidDataException("Не хватает части модели. Распакуй весь архив Sky.");
                using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1048576,true)){
                    int n,last=-1;
                    while((n=await input.ReadAsync(buffer,ct))>0){
                        digest.AppendData(buffer,0,n);await output.WriteAsync(buffer.AsMemory(0,n),ct);
                        done+=n;int percent=(int)(done*100/bytes);
                        if(percent!=last){last=percent;progress(percent);}
                    }
                }
                if(!Convert.ToHexString(digest.GetHashAndReset()).Equals(sha,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Повреждены данные Qwen. Распакуй архив заново.");
                File.Move(temp,dest,true);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        var dir=Path.Combine(root,"manifests","registry.ollama.ai","library","qwen3.5");
        Directory.CreateDirectory(dir);
        var pending=Path.Combine(root,Guid.NewGuid().ToString("N")+".partial");
        try{
            await File.WriteAllBytesAsync(pending,payload,ct);
            File.Move(pending,Path.Combine(dir,"4b"),true);
        }finally{if(File.Exists(pending))File.Delete(pending);}
        progress(100);
    }
}
