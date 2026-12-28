namespace Skydive;

// One connection per explicitly chosen root. Only one background scan at a time
// across projects, with a bounded working set and debounce on file changes.
internal sealed class ProjectIndex:IDisposable
{
    const int MaxEntries=20000;
    static readonly SemaphoreSlim readers=new(1,1);
    readonly object gate=new();
    readonly string path;
    FileSystemWatcher? watcher;
    CancellationTokenSource? scan;
    readonly Timer debounce;
    LocalCatalog? fts;
    ProjectEntry[] entries=[];
    bool disposed,ready;
    long revision;
    internal event Action? Changed;
    internal string Status {get;private set;}="Обновляю список файлов…";
    internal bool Ready {get{lock(gate)return ready;}}
    internal bool HasFts {get{lock(gate)return fts!=null;}}
    internal long Revision {get{lock(gate)return revision;}}
    internal string Root=>path;
    internal static string ValidateRoot(string input)
    {
        var path=WorkspaceFiles.Full(input);
        var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!Directory.Exists(path)||path.Length<=3||string.Equals(path,user,StringComparison.OrdinalIgnoreCase)||
           Regex.IsMatch(path,@"(?i)^[A-Z]:\\(?:Users$|Windows\b|Program Files|ProgramData\b|Recovery\b)|\\(?:AppData|User Data|Profiles|\.ssh|\.gnupg|\.aws|\.codex|\.git|KeePass|Bitwarden|1Password)(?:\\|$)")||
           new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed)
            throw new InvalidOperationException("Выбери обычную локальную папку проекта.");
        WorkspaceFiles.EnsurePlain(path);
        return path;
    }
    internal ProjectIndex(string folder)
    {
        path=ValidateRoot(folder);
        debounce=new Timer(_=>Refresh());
        try{
            watcher=new FileSystemWatcher(path){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
            watcher.Created+=OnChange;watcher.Deleted+=OnChange;watcher.Renamed+=OnChange;watcher.Changed+=OnChange;
            watcher.Error+=(_,_)=>Schedule();
            watcher.EnableRaisingEvents=true;
        }
        catch(Exception e){watcher?.Dispose();watcher=null;Paths.Log("project-watcher",e);}
    }
    void OnChange(object sender,FileSystemEventArgs e)
    {
        bool Ignore(string? name)=>name!=null&&name.Split('\\').Any(ProjectEntry.Excluded);
        if(Ignore(e.Name)&&(e is not RenamedEventArgs rename||Ignore(rename.OldName)))return;
        Schedule();
    }
    void Schedule()
    {
        lock(gate)
        {
            if(disposed)return;
            scan?.Cancel();
            revision++;
            ready=false;
            Status="Обновляю список файлов…";
            debounce.Change(650,Timeout.Infinite);
        }
    }
    internal void Refresh(int delay=0)
    {
        lock(gate)
        {
            if(disposed)return;
            scan?.Cancel();
            scan=new CancellationTokenSource();
            var current=scan;var rev=++revision;
            ready=false;Status="Обновляю список файлов…";
            _=Task.Run(()=>Rebuild(rev,delay,current));
        }
        Changed?.Invoke();
    }
    async Task Rebuild(long rev,int delay,CancellationTokenSource current)
    {
        var ct=current.Token;
        LocalCatalog? fresh=null;
        try
        {
            await Task.Delay(delay,ct);
            await readers.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                ValidateRoot(path);
                List<ProjectEntry> items=[];
                var opts=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint};
                var todo=new Queue<DirectoryInfo>();todo.Enqueue(new(path));
                int count=0;var timer=Stopwatch.StartNew();
                while(todo.TryDequeue(out var directory))
                {
                    ct.ThrowIfCancellationRequested();
                    WorkspaceFiles.EnsurePlain(directory.FullName);
                    foreach(var item in directory.EnumerateFileSystemInfos("*",opts))
                    {
                        ct.ThrowIfCancellationRequested();
                        if(++count>MaxEntries||timer.ElapsedMilliseconds>10000)
                            throw new InvalidOperationException("Папка велика · доступен поиск Windows. Можно выбрать папку поменьше.");
                        if(ProjectEntry.Excluded(item.Name))continue;
                        items.Add(new(item.FullName,item.Name,item is DirectoryInfo,item.LastWriteTime));
                        if(item is DirectoryInfo child)todo.Enqueue(child);
                    }
                }
                try{fresh=LocalCatalog.BuildNames(items,ct);}
                catch(Exception e)when(e is IOException or DllNotFoundException or EntryPointNotFoundException){Paths.Log("project-fts",e);}
                lock(gate)
                {
                    if(ct.IsCancellationRequested||revision!=rev||disposed)return;
                    fts?.Dispose();fts=fresh;fresh=null;
                    entries=items.ToArray();ready=true;
                    Status=Path.GetFileName(path)+" · объектов "+items.Count+(watcher==null?" · обновляй вручную":" · обновляется автоматически");
                }
            }
            finally{readers.Release();}
        }
        catch(OperationCanceledException){}
        catch(Exception ex)
        {
            lock(gate)if(revision==rev)Status=ex is InvalidOperationException?ex.Message:"Папка недоступна. Обнови подключение.";
        }
        finally
        {
            fresh?.Dispose();
            bool publish;
            lock(gate){publish=current==scan;if(publish)scan=null;}
            current.Dispose();
            if(publish)Changed?.Invoke();
        }
    }
    internal ProjectEntry[] Search(ProjectQuery query,bool allowSystem,CancellationToken ct)
    {
        long expected;
        bool indexed;
        ProjectEntry[] source;
        lock(gate)
        {
            if(disposed)throw new OperationCanceledException();
            expected=revision;indexed=ready;
            source=!indexed?[]:fts!=null&&query.Tokens.Length>0?
                fts.Match(query.Tokens).Select(i=>entries[i]).ToArray():entries;
        }
        bool Valid(){lock(gate)return !disposed&&revision==expected;}
        void Check(){ct.ThrowIfCancellationRequested();if(!Valid())throw new OperationCanceledException();}
        Check();
        if(!indexed)
        {
            var rows=allowSystem?WindowsMetadata.Find(path,query,Valid,ct):[];
            Check();
            if(rows.Length==0)throw new InvalidOperationException(Status);
            return rows;
        }
        List<ProjectEntry> result=[];
        foreach(var entry in source.Where(row=>query.Fits(row)).OrderByDescending(query.Exact).ThenByDescending(r=>r.Modified))
        {
            Check();
            if(ProjectEntry.Inspect(path,entry.Path) is {} live&&query.Fits(live))result.Add(live);
            if(result.Count>=12)break;
        }
        Check();return result.ToArray();
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;
            disposed=true;++revision;scan?.Cancel();scan=null;debounce.Dispose();
            fts?.Dispose();fts=null;entries=[];ready=false;
        }
        watcher?.Dispose();
    }
}
