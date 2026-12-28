using StorageFolder=Windows.Storage.StorageFolder;
using Windows.Storage.Search;
namespace Skydive;

internal sealed record ProjectEntry(string Path,string Name,bool Folder,DateTime Modified)
{
    internal static bool Excluded(string name)=>name.StartsWith('.')||Regex.IsMatch(name,
        @"^(?:node_modules|bin|obj|AppData|User Data|Profiles|Cache|venv|__pycache__|KeePass|Bitwarden|1Password|Windows|ProgramData|Program Files(?: \(x86\))?)$|\.(?:kdbx?|pem|pfx|key|sky|env)$",Language.I);

    // Re-check the current metadata. The index never gives authority to open
    // an item, and Windows Search may be behind a rename or a permission change.
    internal static ProjectEntry? Inspect(string root,string path)
    {
        try{
            string canonical=WorkspaceFiles.Full(path);
            if(!canonical.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))return null;
            var parts=System.IO.Path.GetRelativePath(root,canonical).Split('\\');
            if(parts.Any(Excluded))return null;
            WorkspaceFiles.EnsurePlain(canonical);
            var current=canonical;
            foreach(var _ in parts)
            {
                if((File.GetAttributes(current)&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))!=0)return null;
                current=System.IO.Path.GetDirectoryName(current)!;
            }
            return new(canonical,System.IO.Path.GetFileName(canonical),Directory.Exists(canonical),File.GetLastWriteTime(canonical));
        }
        catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException){return null;}
    }
}

internal sealed record ProjectQuery(string Text,string Kind,string[] Tokens,DateTime? Start,DateTime? Until,string Extension)
{
    internal static string Normalize(string s)=>s.ToLowerInvariant().Replace('ё','е');
    internal static ProjectQuery Parse(string raw,string kind,DateTime? clock=null)
    {
        string request=Normalize(raw.Trim(' ','?','!','«','»','"'));
        var day=(clock??DateTime.Now).Date;
        DateTime? start=null,until=null;
        var date=Regex.Match(request,@"(?:^|[\s,]+)(?:(?:котор\w* )?(?:я )?(?:менял[аи]?|правил[аи]?|изменил[аи]?|редактировал[аи]?|измененн\w*|обновленн\w*|изменен\w*|за|от) )?(сегодня|вчера|позавчера|эту неделю|на этой неделе|последние семь дней|последние 7 дней)\s*$",Language.I);
        if(date.Success)
        {
            string key=date.Groups[1].Value;
            start=key switch{
                "вчера"=>day.AddDays(-1),"позавчера"=>day.AddDays(-2),
                "эту неделю" or "на этой неделе"=>day.AddDays(-((int)day.DayOfWeek+6)%7),
                "последние семь дней" or "последние 7 дней"=>day.AddDays(-6),
                _=>day
            };
            until=key is "вчера" or "позавчера"?start.Value.AddDays(1):day.AddDays(1);
            request=request[..date.Index].Trim(' ',',','.');
        }
        if(Regex.IsMatch(request,@"^(?:все )?папки\b",Language.I))kind="folder";
        else if(Regex.IsMatch(request,@"^(?:все )?(?:файлы|документы)\b",Language.I))kind="file";
        string text=Regex.Replace(request,@"^(?:все )?(?:файлы|папки|документы)\b\s*","",Language.I).Trim(' ','«','»','"');
        string ext="";
        if(Regex.IsMatch(text,@"^\.?(?:docx?|pptx?|xlsx?|pdf|txt|png|jpe?g|mp4|md|csv|zip)$",Language.I))
        {ext="."+text.TrimStart('.');text="";kind="file";}
        var tokens=Regex.Matches(text,@"[\p{L}\d]+").Select(x=>x.Value).Distinct().Take(9).ToArray();
        if(tokens.Length>8||tokens.Any(t=>t.Length>90)||tokens.Length==0&&ext==""&&start==null)
            throw new InvalidOperationException("Уточни имя, формат или дату изменения файла.");
        return new(text,kind,tokens,start,until,ext);
    }
    internal bool Exact(ProjectEntry row)=>Text!=""&&(Normalize(row.Name)==Text||
        !row.Folder&&Normalize(System.IO.Path.GetFileNameWithoutExtension(row.Name))==Text);
    internal bool Fits(ProjectEntry row,bool checkTokens=true)
    {
        if(Kind=="file"&&row.Folder||Kind=="folder"&&!row.Folder||Start!=null&&(row.Modified<Start||row.Modified>=Until))return false;
        if(Extension!=""&&!row.Name.EndsWith(Extension,StringComparison.OrdinalIgnoreCase))return false;
        if(!checkTokens||Tokens.Length==0||Exact(row))return true;
        var words=Regex.Matches(Normalize(row.Name),@"[\p{L}\d]+").Select(m=>m.Value).ToArray();
        return Tokens.All(t=>words.Any(word=>word.StartsWith(t,StringComparison.Ordinal)));
    }
}

internal static class WindowsMetadata
{
    internal static string FilterFor(ProjectQuery query)
    {
        // Only word tokens are eligible. Bind the scope to the picked
        // StorageFolder, never interpolate a directory into a query string.
        return string.Join(" AND ",query.Tokens.Where(t=>Regex.IsMatch(t,@"^[\p{L}\d]+$"))
            .Select(t=>"System.FileName:~\""+t+"\""));
    }
    internal static ProjectEntry[] Find(string root,ProjectQuery query,Func<bool> valid,CancellationToken cancel,Action? connected=null)
    {
        void Check(){cancel.ThrowIfCancellationRequested();if(!valid())throw new OperationCanceledException();}
        Check();
        if(query.Kind=="folder")return [];
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(2200);
        try
        {
            var folder=StorageFolder.GetFolderFromPathAsync(ProjectIndex.ValidateRoot(root)).AsTask(limit.Token).GetAwaiter().GetResult();
            Check();
            var options=new QueryOptions(CommonFileQuery.DefaultQuery,query.Extension==""?Array.Empty<string>():new[]{query.Extension}){
                FolderDepth=FolderDepth.Deep,IndexerOption=IndexerOption.OnlyUseIndexer,
                ApplicationSearchFilter=FilterFor(query)
            };
            var request=folder.CreateFileQueryWithOptions(options);
            var results=request.GetFilesAsync(0,100).AsTask(limit.Token).GetAwaiter().GetResult();
            Check();connected?.Invoke();
            var matches=new List<ProjectEntry>();
            foreach(var file in results)
            {
                Check();
                if(ProjectEntry.Inspect(root,file.Path) is {} item&&query.Fits(item))matches.Add(item);
                if(matches.Count==12)break;
            }
            return matches.ToArray();
        }
        catch(Exception ex)when(!cancel.IsCancellationRequested&&valid())
        {Paths.Log("windows-search",ex);return [];}
    }
}
