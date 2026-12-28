using System.Security.Cryptography;

namespace Skydive;

internal sealed class ProjectLibrary:IDisposable
{
    internal sealed record Bookmark(Guid Id,string Path,bool Enabled)
    {
        public string Name=>System.IO.Path.GetFileName(Path);
public string? ParentFolder=>System.IO.Path.GetDirectoryName(Path);
public string State=>Enabled?"Включено":"Пауза";
public override string ToString()=>Name+(Enabled?"":" · отключено");
    }
    sealed record Saved(Guid Selected,Bookmark[] Items);
    const string Legacy="project-root.sky";
    readonly object gate=new();
    readonly Dictionary<Guid,ProjectIndex> active=new();
    List<Bookmark> bookmarks=[];
    Guid selected;
    long revision,grant=1;
    internal long Grant=>Interlocked.Read(ref grant);
    bool disposed,loaded,broken;
    internal event Action? Changed;
    internal ProjectLibrary()
    {
        try
        {
            var stored=LocalCatalog.LoadBookmarks<Saved>();
            if(stored!=null)
            {
                if(stored.Items.Length>6||stored.Items.Any(x=>x.Id==Guid.Empty||!Path.IsPathFullyQualified(x.Path)))throw new IOException();
                bookmarks=stored.Items.ToList();selected=stored.Selected;
                if(bookmarks.Count>0&&bookmarks.All(x=>x.Id!=selected))selected=bookmarks[0].Id;
            }
            else if(File.Exists(Paths.Data(Legacy)))
            {
                if(new FileInfo(Paths.Data(Legacy)).Length>32768)throw new IOException();
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(Legacy)),null,DataProtectionScope.CurrentUser);
                try{selected=Guid.NewGuid();bookmarks.Add(new(selected,Encoding.UTF8.GetString(bytes),true));}
                finally{CryptographicOperations.ZeroMemory(bytes);}
                Save();
            }
            if(File.Exists(Paths.Data(Legacy)))File.Delete(Paths.Data(Legacy));
        }
        catch(Exception ex){broken=true;Paths.Log("project-library",ex);}
    }
    internal Bookmark[] Items{get{lock(gate)return bookmarks.ToArray();}}
    internal Guid Selected{get{lock(gate)return selected;}}
    internal string? Root{get{lock(gate)return Chosen?.Root;}}
    internal bool Remembered{get{lock(gate)return bookmarks.Count>0;}}
    internal bool Connected{get{lock(gate)return Chosen!=null;}}
    internal bool AnyConnected{get{lock(gate)return active.Count>0;}}
    internal bool Ready{get{lock(gate)return Chosen?.Ready==true;}}
    internal bool HasFts{get{lock(gate)return Chosen?.HasFts==true;}}
    internal long Revision=>Interlocked.Read(ref revision);
    internal string Status
    {
        get{lock(gate)return broken?"Не удалось прочитать список папок. Закладки сохранены без изменений.":
            Chosen?.Status??(bookmarks.Count==0?"Папки не подключены":"Папка отключена · индекс очищен");}
    }
    ProjectIndex? Chosen=>active.GetValueOrDefault(selected);
    void Save()
    {
        if(broken)throw new InvalidOperationException("Список папок недоступен.");
        LocalCatalog.SaveBookmarks(new Saved(selected,bookmarks.ToArray()),bookmarks.Count==0);
    }
    void Updated(){Interlocked.Increment(ref revision);Changed?.Invoke();}
    void Start(Bookmark item)
    {
        if(active.ContainsKey(item.Id))return;
        var index=new ProjectIndex(item.Path);
        active.Add(item.Id,index);
        index.Changed+=Updated;index.Refresh();
    }
    internal void Connect(string input)
    {
        string path=ProjectIndex.ValidateRoot(input);
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            var prior=bookmarks.Find(x=>x.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
            if(prior==null&&bookmarks.Count>=6)throw new InvalidOperationException("Уже выбрано шесть проектов. Отключи и забудь ненужный.");
            var next=new Bookmark(prior?.Id??Guid.NewGuid(),path,true);
            var previous=selected;
            if(prior==null)bookmarks.Add(next);else bookmarks[bookmarks.IndexOf(prior)]=next;
            selected=next.Id;
            try{Save();}
            catch{
                selected=previous;
                if(prior==null)bookmarks.Remove(next);else bookmarks[bookmarks.IndexOf(next)]=prior;
                throw;
            }
            Interlocked.Increment(ref grant);Start(next);
        }
        Updated();
    }
    internal void Select(Guid id)
    {
        lock(gate)
        {
            if(disposed||id==selected||!bookmarks.Any(x=>x.Id==id))return;
            Interlocked.Increment(ref grant);var old=selected;selected=id;
            try{Save();}catch{selected=old;throw;}
        }
        Updated();
    }
    internal void Restore()
    {
        lock(gate)
        {
            if(disposed||loaded||broken)return;
            Interlocked.Increment(ref grant);
            loaded=true;
            foreach(var item in bookmarks.Where(x=>x.Enabled).ToArray())
            {
                try{Start(item);}
                catch(Exception e){Paths.Log("project-restore",e);bookmarks[bookmarks.IndexOf(item)]=item with{Enabled=false};}
            }
        }
        Updated();
    }
    internal void Resume()
    {
        var item=Items.FirstOrDefault(x=>x.Id==Selected);
        if(item!=null)Connect(item.Path);
    }
    internal void Pause(bool forget=false,bool all=false)
    {
        lock(gate)
        {
            if(disposed)return;
            Interlocked.Increment(ref grant);
            foreach(var item in bookmarks.Where(x=>all||x.Id==selected).ToArray())
            {
                if(active.Remove(item.Id,out var prior)){prior.Changed-=Updated;prior.Dispose();}
                if(forget)bookmarks.Remove(item);
                else bookmarks[bookmarks.IndexOf(item)]=item with{Enabled=false};
            }
            if(forget)selected=bookmarks.FirstOrDefault()?.Id??Guid.Empty;
            Updated();Save();
        }
    }
    internal void Refresh(int delay=0){lock(gate)Chosen?.Refresh(delay);}
    internal ProjectEntry[] Search(ProjectQuery query,bool all,long expected,CancellationToken cancel)
    {
        ProjectIndex[] list;
        lock(gate)
        {
            if(disposed||expected!=Revision)throw new InvalidOperationException("Подключения изменились. Повтори поиск.");
            list=all?active.Values.ToArray():Chosen is {} one?[one]:[];
        }
        if(list.Length==0)throw new InvalidOperationException("Выбери подключённую папку.");
        var result=list.SelectMany(x=>x.Search(query,true,cancel)).DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(query.Exact).ThenByDescending(x=>x.Modified).Take(12).ToArray();
        if(expected!=Revision)throw new InvalidOperationException("Список файлов изменился. Повтори поиск.");
        return result;
    }
    internal string[] Find(string name,string kind,long expected)=>Search(ProjectQuery.Parse(name,kind),false,expected,default)
        .Where(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)||!x.Folder&&Path.GetFileNameWithoutExtension(x.Name).Equals(name,StringComparison.OrdinalIgnoreCase))
        .Select(x=>x.Path).ToArray();
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;
            disposed=true;Interlocked.Increment(ref grant);
            foreach(var item in active.Values){item.Changed-=Updated;item.Dispose();}
            active.Clear();bookmarks.Clear();Interlocked.Increment(ref revision);
        }
    }
}
