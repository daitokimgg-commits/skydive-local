using System.Runtime.InteropServices;
namespace Skydive;
internal static class WorkspaceFiles
{
    internal sealed record TaskSpec(string Action,string Kind,string Name,string Other="",string Place="");
    internal static string Desktop=>Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    static string Docs=>Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    const RegexOptions I=Language.I;
    const string Item=@"(?:папк[ауеиой]+|папочк[ауеи]|директори[яию]|каталог[ае]?|файл(?:ик|а)?|документ(?:а)?|текстов(?:ый|ого) (?:файл|документ))";
    const string Location=@"(?:на рабоч(?:ем|ий) стол[е]?|с рабочего стола|в (?:моих )?документ(?:ы|ах)|из документов|в загрузк(?:и|ах)|из загрузок|на десктопе?|здесь|тут|сюда|в этой папке|в текущей папке)";
    internal static string Name(string input)=>Regex.Replace(input.Trim(),@"^(?:(?:под названием|с (?:названием|именем)|по имени|назови (?:е[её]|его)|название|которая называется|который называется|с именем|мне|новую|новый|ещ[её] одну|эту|вот|там|мою|мой|саму|ту самую|назови|называется)\s+)+","",I).Trim(' ','«','»','"','“','”','?','!','.',',');
    internal static TaskSpec? Parse(string raw)
    {
        string s=Language.Strip(raw);
        if(Regex.IsMatch(s,@"^(?:как|не|подскажи|расскажи|что|отмен|почему|объясни)\b",I)||Regex.IsMatch(s,@"\b(?:навсегда|без корзины|все файлы|все папки)\b",I))return null;
        var back=Regex.Match(s,@"^("+Item+@"\s+.+?)\s+(открой|удали|создай|покажи|найди)$",I);
        if(back.Success)s=back.Groups[2].Value+" "+back.Groups[1].Value;
        var m=Regex.Match(s,@"^(?:а |ты |давай |попробуй )*(откро(?:й|ешь|ем)|открыть|открывай|зай(?:ди|ти) в|найди(?: и открой)?|покажи|созда(?:й|ть|дим)|сдела(?:й|ть)|заведи|добавь|перенеси|перемести|перетащи|скопируй|скопировать|продублируй|переименуй|переименовать|назови|удали(?:ть)?|выкинь|убери в корзину|отправь в корзину|сотри|очисти|переложи|снеси|поменяй название)\b\s*(.*)$",I);
        if(!m.Success)return null;
        string verb=m.Groups[1].Value.ToLowerInvariant();
        string action=Regex.IsMatch(verb,"^(переимен|назови|поменяй)")?"rename":Regex.IsMatch(verb,"^(скоп|продубли)")?"copy":
            Regex.IsMatch(verb,"^(перенес|перемес|перетащ|перело)")?"move":
            Regex.IsMatch(verb,"^(созда|сдела|заведи|добав)")?"create":Regex.IsMatch(verb,"^(удал|выкинь|убери|отправь|сотр|снес)")?"delete":"open";
        string body=m.Groups[2].Value.Trim();
        if(verb=="очисти")return null;
        if(!Regex.IsMatch(body,@"\b"+Item+@"\b|[a-z]:\\|\.(?:txt|png|jpe?g|pdf|zip|docx|xlsx|mp3|mp4)$",I)&&!(action is "delete" or "copy" or "move" or "rename"&&Regex.IsMatch(body,@"^(?:его|е[её]|это|эту|выбранн\w*|выделенн\w*)\b",I)))return null;
        if(Regex.IsMatch(body,@"\b(?:память|дискорд\w*|телеграм\w*|сообщени\w*|чат\w*|вкладк\w*)\b",I)&&!Regex.IsMatch(body,@"^"+Item,I))return null;
        if(Regex.IsMatch(body,@"^(?:блокнот|youtube|дискорд|телеграм|поиск в интернете)\b",I))return null;
        string kind=Regex.IsMatch(body,@"\b(?:папк|папочк|директор|каталог)",I)?"folder":Regex.IsMatch(body,@"\b(?:файл|документ)",I)?"file":"either";
        string other="",place="";
        if(action is "rename" or "move" or "copy")
        {
            var sep=Regex.Match(body,action=="rename"?@"\s+(?:в|на|под именем|назови|чтобы называлась)\s+":@"\s+(?=(?:в|на)\s+(?:папк\w*|каталог\w*|документ\w*|рабоч\w*|загрузк\w*|[A-Za-z]:\\)|сюда\b)|\s+в\s+",I);
            if(sep.Success){other=body[(sep.Index+sep.Length)..].Trim();body=body[..sep.Index];}
        }
        if(Regex.IsMatch(body,@"\b(?:файл|документ)",I))kind="file";
        else if(Regex.IsMatch(body,@"\b(?:папк|папочк|директор|каталог)",I))kind="folder";
        else kind="either";
        var where=Regex.Match(body,@"\b"+Location+@"\b",I);
        if(where.Success){place=where.Value;body=body.Remove(where.Index,where.Length);}
        if(action=="create")
        {
            var parent=Regex.Match(body,@"(?:^|\s)в папк[еу] (.+)$",I);
            if(parent.Success&&parent.Index>0){place=parent.Groups[1].Value;body=body[..parent.Index];}
        }
        string name=Name(Regex.Replace(body,@"^\s*(?:(?:мне|новую|новый|выбранн\w*|эту|этот|мою|пустую|пустой|просто|нашу|свою)\s+)*"+Item+@"\b[,:\s]*","",I));
        if(Regex.IsMatch(name,@"^(?:его|е[её]|это|эту|этот|выбранн\w*|выделенн\w*)$",I))name="@current";
        if(name.Length==0&&Regex.IsMatch(body,@"^(?:эту|этот|выбранн\w*|выделенн\w*)\s+",I))name="@current";
        return new(action,kind,name,Name(other),place);
    }
    internal static string? Known(string input,string? here,string? fixture)
    {
        string k=Catalog.Key(input);
        if(fixture!=null&&k!="")return k switch{"сюда" or "тут" or "здесь"=>here,"нарабочемстоле" or "нарабочийстол"=>fixture,_=>null};
        if(k.Contains("рабоч")&&k.Contains("стол")||k.Contains("десктоп"))return Desktop;
        if(k.Contains("загрузк")||k=="иззагрузок")return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
        if(k.Contains("документ"))return Docs;
        if(k is "здесь" or "тут" or "сюда" or "вэтойпапке" or "втекущейпапке")return here;
        return null;
    }
    internal static string? ExplorerFolder(Target? w,bool selected=false)
    {
        if(w==null||w.Exe.ToLowerInvariant()!="explorer"||!w.Alive)return null;
        try{
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            foreach(dynamic browser in shell.Windows())
            {
                if((nint)(long)browser.HWND!=w.Hwnd)continue;
                if(selected){dynamic items=browser.Document.SelectedItems();if(items.Count==1)return (string)items.Item(0).Path;return null;}
                string path=browser.Document.Folder.Self.Path;
                if(Directory.Exists(path))return path;
            }
        }catch(Exception e)when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
        return null;
    }
    internal static bool Exists(string path,string kind="either")=>kind!="file"&&Directory.Exists(path)||kind!="folder"&&File.Exists(path);
    static bool IsLocal(string s)=>Path.IsPathFullyQualified(s)&&Regex.IsMatch(s,@"^[A-Za-z]:[\\/]");
    internal static string Full(string path)
    {
        if(!IsLocal(path)||path.IndexOf(':',2)>=0||path.Contains('*')||path.Contains('?')||path.Split('\\','/').Any(p=>p is ".." or "."))throw new InvalidOperationException("Укажи обычный локальный путь к одному объекту.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    internal static string Child(string dir,string name)
    {
        if(name.Length==0||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name is "." or ".."||Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",I))throw new InvalidOperationException("Windows не принимает такое имя.");
        return Full(Path.Combine(dir,name));
    }
    static string MatchKey(string s)=>Regex.Replace(s.Trim().ToLowerInvariant().Replace('ё','е'),@"\s+"," ");
    internal static string[] Find(string name,string kind,string? within,string? fixture,string? here,CancellationToken ct)
    {
        if(IsLocal(name)){var path=Full(name);EnsurePlain(path);return Exists(path,kind)?[path]:[];}
        if(name.Length==0||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return [];
        var places=new[]{here,Desktop,Docs,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),Environment.GetEnvironmentVariable("OneDrive"),Paths.Data("Creations")};
        var roots=(within!=null?new[]{within}:fixture!=null?new[]{fixture}:places).Where(p=>!string.IsNullOrEmpty(p)&&Directory.Exists(p)).Select(p=>p!).Distinct(StringComparer.OrdinalIgnoreCase);
        var todo=new Queue<(string folder,int depth)>();foreach(var folder in roots)todo.Enqueue((folder,0));
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matches=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var key=MatchKey(name);int best=100;
        var watch=Stopwatch.StartNew();
        var options=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Hidden};
        while(todo.Count>0&&visited.Count<20000&&watch.ElapsedMilliseconds<2500)
        {
            ct.ThrowIfCancellationRequested();var (folder,depth)=todo.Dequeue();
            if(depth>best+1||!visited.Add(folder))continue;
            if(depth==0){try{EnsurePlain(folder);}catch(Exception e)when(e is InvalidOperationException or UnauthorizedAccessException or IOException){continue;}}
            try{
                foreach(string file in Directory.EnumerateFileSystemEntries(folder,"*",options))
                {
                    if(!Path.IsPathFullyQualified(file))continue;
                    string leaf=Path.GetFileName(file);
                    if(MatchKey(leaf)==key||kind!="folder"&&MatchKey(Path.GetFileNameWithoutExtension(leaf))==key&&File.Exists(file))
                    {
                        if(Exists(file,kind)){matches.Add(file);best=Math.Min(best,depth);}
                    }
                    if(depth<7&&depth<=best&&!Regex.IsMatch(leaf,@"^(?:node_modules|bin|obj|AppData|__pycache__|\.venv|Library|venv|\.git|Cache|target|Program Files.*|Windows|ProgramData)$",I)&&Directory.Exists(file))todo.Enqueue((file,depth+1));
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }
        return matches.Take(24).ToArray();
    }
    internal static void EnsurePlain(string candidate)
    {
        string? part=Full(candidate);
        while(part!=null&&part.Length>3)
        {
            if(part.EndsWith(' ')||part.EndsWith('.')||Regex.IsMatch(Path.GetFileName(part),@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",I))
                throw new InvalidOperationException("Неоднозначное имя Windows.");
            try{
                if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidOperationException("В пути есть перенаправление. Выбери обычную локальную папку.");
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            part=Path.GetDirectoryName(part);
        }
    }
    internal static void CanChange(string source)
    {
        string path=Full(source);EnsurePlain(path);
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] protectedRoots=[home,Desktop,Docs,Path.Combine(home,"Downloads"),Path.Combine(home,"Pictures"),Path.Combine(home,"Music"),Path.Combine(home,"Videos"),Paths.Home,AppContext.BaseDirectory];
        if(path.Length<=3||protectedRoots.Any(x=>Path.TrimEndingDirectorySeparator(x).Equals(path,StringComparison.OrdinalIgnoreCase))||
           Regex.IsMatch(path,@"^[a-z]:\\(?:Windows|Program Files(?: \(x86\))?|ProgramData|Users|Recovery)(?:$|\\(?![^\\]+\\))",I)||
           new[]{Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}.Any(x=>path.StartsWith(x+"\\",StringComparison.OrdinalIgnoreCase))||
           (File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.System))!=0)
            throw new InvalidOperationException("Это системная, корневая или перенаправленная папка. Оставил её без изменений.");
    }
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFiles
    {
        void Advise(nint sink,out uint cookie);void Unadvise(uint cookie);void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string msg);void SetProgressDialog(nint dialog);void SetProperties(nint props);void SetOwnerWindow(nint hwnd);
        void ApplyPropertiesToItem(nint item);void ApplyPropertiesToItems(nint items);
        void RenameItem(nint item,[MarshalAs(UnmanagedType.LPWStr)]string name,nint sink);void RenameItems(nint items,nint name);
        void MoveItem(nint item,nint folder,nint name,nint sink);void MoveItems(nint items,nint folder);
        void CopyItem(nint item,nint folder,nint name,nint sink);void CopyItems(nint items,nint folder);
        void DeleteItem(nint item,nint sink);void DeleteItems(nint items);
        void NewItem(nint folder,uint attr,nint name,nint text,nint sink);void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,nint bind,in Guid id,out nint item);
    internal static bool Change(string source,string action,string destination,CancellationToken ct,Action? commit=null)
    {
        CanChange(source);if(action!="delete")EnsurePlain(destination);ct.ThrowIfCancellationRequested();
        if(action!="delete"&&Exists(destination))throw new InvalidOperationException("Целевое имя уже занято. Ничего не перезаписывал.");
        if(action=="delete"&&new DriveInfo(Path.GetPathRoot(source)!).DriveType!=DriveType.Fixed)throw new InvalidOperationException("На этом диске нельзя гарантировать перенос в Корзину.");
        var op=(IFiles)Activator.CreateInstance(Type.GetTypeFromCLSID(new("3AD05575-8857-4850-9277-11B85BDB8E09"))!)!;
        nint item=0,folder=0;Guid iid=new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        try{
            op.SetOperationFlags(0x0004|0x0010|0x0200|0x0400|0x100000|0x40000|(action=="delete"?0x80000u|0x40u:0));
            SHCreateItemFromParsingName(source,0,iid,out item);
            if(action=="delete")op.DeleteItem(item,0);
            else if(action=="rename")op.RenameItem(item,Path.GetFileName(destination),0);
            else{
                SHCreateItemFromParsingName(Path.GetDirectoryName(destination)!,0,iid,out folder);
                if(action=="copy")op.CopyItem(item,folder,0,0);
                else if(action=="move")op.MoveItem(item,folder,0,0);
                else throw new InvalidOperationException("Неизвестная операция с файлом.");
            }
            ct.ThrowIfCancellationRequested();
            commit?.Invoke();op.PerformOperations();op.GetAnyOperationsAborted(out var aborted);
            return !aborted&&(action=="copy"||!Exists(source))&&(action=="delete"||Exists(destination));
        }
        finally{if(item!=0)Marshal.Release(item);if(folder!=0)Marshal.Release(folder);Marshal.FinalReleaseComObject(op);}
    }
}
internal sealed partial class Agent
{
    internal string? FileSandbox {get;set;}
    string? lastFile;
    async Task<string> FileJob(WorkspaceFiles.TaskSpec t,CancellationToken ct)
    {
        if(!prefs.AllowFileSearch&&!preview)return "Файловые команды отключены.";
        string action=t.Action,kind=t.Kind;
        string what=kind=="folder"?"папку":kind=="file"?"файл":"объект";
        if(string.IsNullOrWhiteSpace(t.Name))return AskNext(action=="create"?"Как назвать "+what+"?":"Уточни имя или путь.",(n,c)=>FileJob(t with{Name=WorkspaceFiles.Name(n)},c));
        if(preview||guide)return (action switch{"create"=>"Создать","delete"=>"В Корзину","move"=>"Переместить","copy"=>"Скопировать","rename"=>"Переименовать",_=>"Открыть"})+" "+what+" «"+t.Name+"»"+(t.Other==""?"":" → "+t.Other);
        var here=await Win.Sta(()=>WorkspaceFiles.ExplorerFolder(working));
        if(FileSandbox!=null)here=FileSandbox;
        string? within=WorkspaceFiles.Known(t.Place,here,FileSandbox);
        if(t.Place!=""&&within==null)
        {
            var places=await Task.Run(()=>WorkspaceFiles.Find(t.Place,"folder",null,FileSandbox,here,ct),ct);
            if(places.Length!=1)return AskNext("В какой папке? Укажи полный путь.",(n,c)=>FileJob(t with{Place=WorkspaceFiles.Name(n)},c));
            within=places[0];
        }
        string name=t.Name;
        if(action=="create")
        {
            var dir=within??here??FileSandbox??WorkspaceFiles.Desktop;
            string dest=Path.IsPathFullyQualified(name)?WorkspaceFiles.Full(name):WorkspaceFiles.Child(dir,name);
            if(kind=="file"&&!Path.HasExtension(dest))dest+=".txt";
            CheckSandbox(dest);
            if(WorkspaceFiles.Exists(dest))return "Уже существует.\n"+dest;
            ct.ThrowIfCancellationRequested();
            if(kind=="folder")Directory.CreateDirectory(dest);
            else {using var file=File.Open(dest,FileMode.CreateNew,FileAccess.Write);}
            if(!WorkspaceFiles.Exists(dest,kind))throw new IOException("Объект не появился.");
            lastFile=dest;
            return "Создал "+what+".\n"+dest;
        }
        if(name=="@current")
        {
            var selected=await Win.Sta(()=>WorkspaceFiles.ExplorerFolder(working,true));
            if(string.IsNullOrEmpty(selected))selected=lastFile;
            if(string.IsNullOrEmpty(selected)||!WorkspaceFiles.Exists(selected,kind))return AskNext("Что именно выбрать?",(n,c)=>FileJob(t with{Name=WorkspaceFiles.Name(n)},c));
            name=selected;
        }
        var paths=await Task.Run(()=>WorkspaceFiles.Find(name,kind,within,FileSandbox,here,ct),ct);
        if(paths.Length==0)return AskNext("Не нашёл «"+name+"». В какой папке искать? Можно указать полный путь.",(n,c)=>
            Path.IsPathFullyQualified(WorkspaceFiles.Name(n))?FileJob(t with{Name=WorkspaceFiles.Name(n),Place=""},c):FileJob(t with{Place=n},c));
        if(paths.Length>1)return AskNext("Нашёл несколько вариантов. Какой выбрать?\n"+string.Join("\n",paths.Take(4).Select((p,i)=>$"{i+1}. {p}")),(n,c)=>{
            int index=OptionIndex(n);var selected=paths.Where(p=>p.Contains(n,StringComparison.OrdinalIgnoreCase)).ToArray();
            string? path=index>=0&&index<paths.Length?paths[index]:selected.Length==1?selected[0]:null;
            return path==null?Task.FromResult("Укажи полный путь, не смог выбрать однозначно."):FileJob(t with{Name=path,Place=""},c);
        });
        var src=paths[0];CheckSandbox(src);
        if(action=="open")
        {
            ct.ThrowIfCancellationRequested();BeforeDesktop();
            bool folder=Directory.Exists(src);
            if(!folder&&Regex.IsMatch(src,@"\.(?:exe|cmd|bat|reg|ps1|scr|lnk|vbs|js|com|hta|msi|url)$",RI))return "Это программа или ярлык. Назови приложение, которое хочешь запустить.";
            using var opened=Process.Start(folder?new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false,ArgumentList={src}}:new ProcessStartInfo(src){UseShellExecute=true});
            lastFile=src;
            if(folder)
            {
                for(int i=0;i<18;i++)
                {
                    await Task.Delay(130,ct);
                    var windows=Win.Windows().Where(w=>w.Exe.Equals("explorer",StringComparison.OrdinalIgnoreCase)).Take(12).ToArray();
                    var match=await Win.Sta(()=>windows.FirstOrDefault(w=>string.Equals(WorkspaceFiles.ExplorerFolder(w),src,StringComparison.OrdinalIgnoreCase)));
                    if(match!=null){working=LastWindow=match;Win.Activate(match);return "Открыл папку.\n"+src;}
                }
            }
            return "Передал Windows запрос на открытие.\n"+src;
        }
        string destination="";
        if(action!="delete")
        {
            if(t.Other.Length==0)return AskNext(action=="rename"?"Какое новое имя?":"Куда "+(action=="copy"?"скопировать":"переместить")+"?",(n,c)=>FileJob(t with{Name=src,Other=WorkspaceFiles.Name(n)},c));
            if(action=="rename")
            {
                string leaf=t.Other;
                if(File.Exists(src)&&!Path.HasExtension(leaf))leaf+=Path.GetExtension(src);
                destination=WorkspaceFiles.Child(Path.GetDirectoryName(src)!,leaf);
            }
            else
            {
                string to=Regex.Replace(t.Other,@"^(?:в |на )?(?:папк[уе] |каталог )?","",RI);
                string? dir=WorkspaceFiles.Known(t.Other,here,FileSandbox);
                if(dir==null)
                {
                    var found=await Task.Run(()=>WorkspaceFiles.Find(to,"folder",null,FileSandbox,here,ct),ct);
                    if(found.Length==1)dir=found[0];
                    else return AskNext("Укажи полный путь к папке назначения.",(n,c)=>FileJob(t with{Name=src,Other=WorkspaceFiles.Name(n)},c));
                }
                destination=WorkspaceFiles.Child(dir,Path.GetFileName(src));
                if(destination.StartsWith(src+"\\",StringComparison.OrdinalIgnoreCase))return "Папка назначения внутри исходной. Выбери другую.";
            }
            CheckSandbox(destination);
            if(WorkspaceFiles.Exists(destination))return "Такое имя уже занято. Ничего не перезаписывал.\n"+destination;
        }
        bool done=await Win.Sta(()=>WorkspaceFiles.Change(src,action,destination,ct));
        if(!done)return "Проводник не подтвердил завершение операции. Проверь "+src;
        lastFile=action=="delete"?null:destination;
        return (action switch{"move"=>"Переместил.","rename"=>"Переименовал.","copy"=>"Скопировал.",_=>"Переместил в Корзину."})+"\n"+(action=="delete"?src:destination);
    }
    void CheckSandbox(string path)
    {
        WorkspaceFiles.EnsurePlain(path);
        if(FileSandbox!=null&&!Path.GetFullPath(path).StartsWith(FileSandbox+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("test path outside fixture");
    }
}
