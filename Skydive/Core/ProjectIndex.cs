using System.Security.Cryptography;

namespace Skydive;

// One explicit project. The encrypted bookmark is the only persistent data.
// The snapshot contains file names and paths, never document text.
internal sealed class ProjectIndex:IDisposable
{
    const string Bookmark="project-root.sky";
    const int MaxEntries=20000;
    readonly object gate=new();
    string? root;
    long revision;
    FileSystemWatcher? watcher;
    CancellationTokenSource? scan;
    readonly SemaphoreSlim readers=new(1,1);
    Dictionary<string,List<string>> index=new(StringComparer.OrdinalIgnoreCase);
    bool disposed,ready;
    internal event Action? Changed;
    internal string Status {get;private set;}="Папка не подключена";
    internal bool Connected {get{lock(gate)return root!=null;}}
    internal long Revision {get{lock(gate)return revision;}}
    internal bool Ready {get{lock(gate)return ready;}}
    internal string? Root {get{lock(gate)return root;}}
    internal bool Remembered=>File.Exists(Paths.Data(Bookmark));

    static string ValidateRoot(string input)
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
    internal void Resume()
    {
        if(!Remembered||Connected||disposed)return;
        try
        {
            if(new FileInfo(Paths.Data(Bookmark)).Length>32768)throw new IOException();
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(Bookmark)),null,DataProtectionScope.CurrentUser);
            try{Connect(Encoding.UTF8.GetString(bytes),false);}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        catch(Exception ex){Paths.Log("project-resume",ex);Status="Нет доступа к папке. Выбери её заново.";Changed?.Invoke();}
    }
    internal void Connect(string input,bool save=true)
    {
        string path=ValidateRoot(input);
        lock(gate)
        {
            if(disposed)throw new ObjectDisposedException(nameof(ProjectIndex));
            if(save)Paths.SaveBytes(Bookmark,ProtectedData.Protect(Encoding.UTF8.GetBytes(path),null,DataProtectionScope.CurrentUser));
            Drop();
            root=path;
            try
            {
                watcher=new FileSystemWatcher(path){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName};
                watcher.Created+=OnChange;watcher.Deleted+=OnChange;watcher.Renamed+=OnChange;
                watcher.Error+=OnChange;
                watcher.EnableRaisingEvents=true;
            }
            catch(Exception e){watcher?.Dispose();watcher=null;Paths.Log("project-watcher",e);}
        }
        Refresh();
    }
    void OnChange(object sender,EventArgs e)
    {
        lock(gate)if(watcher!=sender||disposed)return;
        Refresh(650);
    }
    internal void Refresh(int delay=0)
    {
        lock(gate)
        {
            if(root==null||disposed)return;
            scan?.Cancel();
            scan=new CancellationTokenSource();
            var current=scan;var rev=++revision;var path=root;
            ready=false;index.Clear();Status="Обновляю список файлов…";
            _=Task.Run(()=>Rebuild(path,rev,delay,current));
        }
        if(delay==0)Changed?.Invoke();
    }
    async Task Rebuild(string path,long rev,int delay,CancellationTokenSource current)
    {
        var ct=current.Token;
        try
        {
            await Task.Delay(delay,ct);
            await readers.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                ValidateRoot(path);
                var items=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
                var opts=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.System|FileAttributes.Hidden|FileAttributes.ReparsePoint};
                var todo=new Queue<string>();todo.Enqueue(path);
                int count=0;var timer=Stopwatch.StartNew();
                while(todo.TryDequeue(out var directory))
                {
                    ct.ThrowIfCancellationRequested();
                    WorkspaceFiles.EnsurePlain(directory);
                    foreach(var item in Directory.EnumerateFileSystemEntries(directory,"*",opts))
                    {
                        ct.ThrowIfCancellationRequested();
                        if(++count>MaxEntries||timer.ElapsedMilliseconds>10000)
                            throw new InvalidOperationException("Проект слишком большой. Выбери папку поменьше.");
                        var name=Path.GetFileName(item);
                        if(name.StartsWith('.')||Regex.IsMatch(name,@"^(?:node_modules|bin|obj|AppData|User Data|Profiles|Cache|venv|__pycache__|KeePass|Bitwarden|1Password)$|\.(?:kdbx?|pem|pfx|key|sky|env)$",Language.I))continue;
                        void Add(string key)
                        {
                            if(!items.TryGetValue(key,out var rows))items[key]=rows=[];
                            if(rows.Count<25)rows.Add(item);
                        }
                        Add(name);
                        if(Directory.Exists(item))todo.Enqueue(item);
                        else if(Path.HasExtension(name))Add(Path.GetFileNameWithoutExtension(name));
                    }
                }
                lock(gate)
                {
                    if(ct.IsCancellationRequested||revision!=rev||disposed)return;
                    index=items;ready=true;
                    Status=Path.GetFileName(path)+" · просмотрено "+count+(watcher==null?" · обновляй вручную":" · слежу за именами");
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
            bool publish;
            lock(gate){publish=current==scan;if(publish)scan=null;}
            current.Dispose();
            if(publish)Changed?.Invoke();
        }
    }
    internal string[] Find(string name,string kind,long expected)
    {
        lock(gate)
        {
            if(!ready||expected!=revision||root==null)throw new InvalidOperationException("Индекс изменился или ещё обновляется.");
            if(!index.TryGetValue(name,out var paths))return [];
            return paths.Where(p=>{
                WorkspaceFiles.EnsurePlain(p);
                return p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)&&WorkspaceFiles.Exists(p,kind);
            }).Take(12).ToArray();
        }
    }
    void Drop()
    {
        ++revision;scan?.Cancel();scan=null;
        watcher?.Dispose();watcher=null;index.Clear();root=null;ready=false;
    }
    internal void Pause(bool forget=false)
    {
        lock(gate)
        {
            Drop();
            if(forget)File.Delete(Paths.Data(Bookmark));
            Status=Remembered?"Папка отключена · индекс очищен":"Папка не подключена";
        }
        Changed?.Invoke();
    }
    public void Dispose(){lock(gate){disposed=true;Drop();}}
}
