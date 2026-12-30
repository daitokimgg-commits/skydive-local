using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
namespace Skydive;
internal sealed partial class Agent
{
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ILink
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int count,nint data,uint flags);
        void GetIDList();void SetIDList();void GetDescription();void SetDescription();
        void GetWorkingDirectory();void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string directory);
        void GetArguments();void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string args);void GetHotkey();void SetHotkey();void GetShowCmd();void SetShowCmd();
        void GetIconLocation();void SetIconLocation();void SetRelativePath();void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }
    internal static object NewShellLink()=>Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!)!;
    static string? KnownDirectory(string text)
    {
        string k=Catalog.Key(text);
        if(k.StartsWith("папку"))k=k[5..];
        var special=k switch{
            "загрузки" or "загрузках" or "скачанныефайлы" or "даунлоадс" or "downloads"=>"Downloads",
            "доки" or "документы" or "документах" or "моидокументы" or "documents"=>"Documents",
            "изображения" or "рисунки" or "фотки" or "картинки" or "pictures"=>"Pictures",
            "моямузыка" or "папкамузыка" or "музыкасдиска"=>"Music",
            "видосыспк" or "видеозаписи" or "моивидео"=>"Videos",
            "домашнююпапку" or "папкупользователя" or "профильпользователя"=>"Home",
            "рабочийстол" or "рабочемстоле" or "рабочегостола" or "десктоп" or "desktop"=>"Desktop",
            _=>""
        };
        return special switch{
            "Downloads"=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),
            "Documents"=>Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Pictures"=>Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "Music"=>Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            "Videos"=>Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "Home"=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Desktop"=>WorkspaceFiles.Desktop,
            _=>null
        };
    }
    static string HumanSize(long bytes)=>bytes>=1073741824?$"{bytes/1073741824d:0.#} ГБ":bytes>=1048576?$"{bytes/1048576d:0.#} МБ":bytes>=1024?$"{bytes/1024d:0.#} КБ":bytes+" Б";
    static string ListDirectory(string dir,string query,CancellationToken ct)
    {
        var opt=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.System|FileAttributes.Hidden};
        var entries=new DirectoryInfo(dir).EnumerateFileSystemInfos("*",opt).Take(10000).Where(f=>{ct.ThrowIfCancellationRequested();return true;});
        if(Regex.IsMatch(query,@"только папки|какие папки|список папок",RI))entries=entries.OfType<DirectoryInfo>();
        if(Regex.IsMatch(query,@"только файлы|какие файлы|список файлов|большие|последние",RI))entries=entries.OfType<FileInfo>();
        if(Regex.IsMatch(query,@"скриншот|изображени|фотограф",RI))entries=entries.Where(f=>Regex.IsMatch(f.Extension,@"^\.(?:jpe?g|png|bmp|heic|gif|webp)$",RI));
        if(Regex.Match(query,@"\.(png|jpe?g|txt|docx|xlsx|pdf|zip|mp4|mp3|exe)\b",RI) is {Success:true} ext)entries=entries.Where(f=>f.Extension.Equals(ext.Value,StringComparison.OrdinalIgnoreCase));
        var order=Regex.IsMatch(query,@"по размеру|большие|тяж[её]лые",RI)?entries.OrderByDescending(f=>f is FileInfo file?file.Length:-1):Regex.IsMatch(query,@"новые|свежие|последние|дате",RI)?entries.OrderByDescending(f=>f.LastWriteTimeUtc):entries.OrderBy(f=>f is DirectoryInfo?0:1).ThenBy(f=>f.Name);
        var found=order.Take(16).ToArray();
        if(found.Length==0)return "В "+dir+" ничего подходящего.";
        return dir+"\n"+string.Join("\n",found.Take(15).Select(f=>f is FileInfo fi?fi.Name+" · "+HumanSize(fi.Length):"▸ "+f.Name))+(found.Length>15?"\nЕсть ещё.":"");
    }
    static void Archive(string src,string zip,CancellationToken ct)
    {
        WorkspaceFiles.CanChange(src);
        string temporary=zip+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=ZipFile.Open(temporary,ZipArchiveMode.Create)){
                string parent=Path.GetDirectoryName(src)!;
                void Add(string path){
                    ct.ThrowIfCancellationRequested();
                    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
                    string relative=Path.GetRelativePath(parent,path).Replace('\\','/');
                    if(Directory.Exists(path)){
                        output.CreateEntry(relative+"/");
                        foreach(string child in Directory.EnumerateFileSystemEntries(path))Add(child);
                    }else{
                        var entry=output.CreateEntry(relative,CompressionLevel.Fastest);
                        using var data=entry.Open();using var input=File.OpenRead(path);
                        input.CopyToAsync(data,ct).GetAwaiter().GetResult();
                    }
                }
                Add(src);
            }
            ct.ThrowIfCancellationRequested();File.Move(temporary,zip);
        }finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    async Task<string?> ExplorerTask(string raw,CancellationToken ct)
    {
        var s=Language.Strip(raw).Trim(' ','?','!','.');
        if(Regex.IsMatch(s,@"^(?:не |напиши|пришли|передай|отправь|погугли|загугли|объясни|нарисуй|запиши|как )",RI))return null;
        var k=Catalog.Key(s);bool dry=preview||guide;
        if(!prefs.AllowFileSearch&&!dry&&Regex.IsMatch(s,@"\b(?:папк\w*|файл\w*|ярлык\w*|документ\w*|архив\w*)\b",RI))return null;
        bool explorer=working is {Alive:true} box&&box.Exe.Equals("explorer",StringComparison.OrdinalIgnoreCase);
        bool showDesktop=k is "свернивсе" or "свернивсеокна" or "покажирабочийстол" or "надесктоп" or "вернисьнарабочийстол" or "скройвсеокна";
        if(showDesktop||k is "вернивсеокна" or "развернивсеокна" or "верниокнаобратно"){
            if(dry)return showDesktop?"Показать рабочий стол":"Восстановить окна";
            BeforeDesktop();
            await Win.Sta(()=>{dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;if(showDesktop)shell.MinimizeAll();else shell.UndoMinimizeALL();return true;});
            return showDesktop?"Показал рабочий стол.":"Восстановил окна.";
        }
        var dirRequest=Regex.Match(s,@"^(?:открой|раскрой|зайди в|перейди (?:в|на)|отобрази|покажи|открой в проводнике|в проводнике открой) (.+)$",RI);
        string? known=dirRequest.Success?KnownDirectory(dirRequest.Groups[1].Value):null;
        if(known!=null&&FileSandbox==null)return await FileJob(new("open","folder",known),ct);
        if(Regex.IsMatch(s,@"^(?:открой|перейди в|покажи) (?:мне )?(?:корзину|этот компьютер|мой компьютер|панель управления)$",RI)){
            string target=k.EndsWith("корзину")?"shell:RecycleBinFolder":k.EndsWith("управления")?"shell:ControlPanelFolder":"shell:MyComputerFolder";
            if(!dry){BeforeDesktop();Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=false,ArgumentList={target}});}
            return dry?"Открыть в Проводнике":"Открываю в Проводнике.";
        }
        if(explorer&&working!=null){
            ushort[] hotkey=k switch{
                "назад" or "вернисьназад" or "предыдущаяпапка" or "назадвпроводнике"=>[18,37],
                "вперед" or "впередвпроводнике"=>[18,39],
                "напапкувыше" or "науровеньвыше" or "вверхнапапку" or "поднимисьнауровеньвыше" or "откройродительскуюпапку"=>[18,38],
                "выделивсе" or "выделивсефайлы" or "выберивсе"=>[17,65],
                "свойства" or "покажисвойства" or "свойствафайла"=>[18,13],
                "обновипапку" or "обновипроводник"=>[116],
                "скопируйвыделенное" or "скопируйвыбранное"=>[17,67],
                "вставьсюда" or "вставьвэтупапку"=>[17,86],
                "новаяпапка" or "создайновуюпапкуздесь"=>[17,16,78],
                "переименуйвыделенное"=>[113],
                "поисквпапке" or "откройпоисквпроводнике"=>[17,70],
                _=>[]
            };
            if(hotkey.Length>0){
                if(dry)return "Проводник · "+s;
                await Foreground(working,ct);Hotkey(working,hotkey);return "Выполнил в Проводнике.";
            }
        }
        var list=Regex.Match(s,@"^(?:покажи |перечисли |посмотри |скажи )?(?:что (?:у меня |лежит |есть |находится )*(?:в|на|здесь|тут)|(?:список|содержимое|содержимое папки|какие|самые|последние|новые|большие) (?:файл\w*|папок|папки|скриншот\w*|тут|здесь|фото\w*|тяжелые|большие))\b",RI);
        var operation=Regex.Match(s,@"^(заархивируй|упакуй|сожми в zip|создай архив из|создай ярлык(?: на рабочем столе)?(?: для| на)?|вынеси ярлык|выдели|покажи расположение|покажи в проводнике|скопируй путь(?: к)?|покажи путь(?: к)?)\s+(.+)$",RI);
        if(!operation.Success&&!list.Success)return null;
        if(list.Success&&(!Regex.IsMatch(s,@"папк|папоч|рабоч\w* стол|загрузк|документ|файл|скриншот|проводник|десктоп|тут$|здесь$",RI)||Regex.IsMatch(s,@"чате|сообщени|браузере|на экране|погод|новост|корзине|видео|ютуб",RI)))return null;
        if(dry)return "Проводник · "+s;
        var here=FileSandbox??await Win.Sta(()=>WorkspaceFiles.ExplorerFolder(working));
        if(list.Success){
            string? place=WorkspaceFiles.Known(s,here,FileSandbox)??here;
            var query=Regex.Match(s,@"(?:в папке|содержимое папки)\s+(.+?)(?: на рабочем столе| в загрузках| по размеру| по дате)?$",RI);
            if(query.Success){
                var dirs=await Task.Run(()=>WorkspaceFiles.Find(WorkspaceFiles.Name(query.Groups[1].Value),"folder",null,FileSandbox,here,ct),ct);
                if(dirs.Length!=1)return "Нужен более точный путь к папке.";place=dirs[0];
            }
            if(place==null||!Directory.Exists(place))return "Какую папку посмотреть?";
            return await Task.Run(()=>ListDirectory(place,s,ct),ct);
        }
        string verb=operation.Groups[1].Value.ToLowerInvariant();
        string name=Regex.Replace(operation.Groups[2].Value,@"^(?:папк[уаие]|файл[ау]?|документ[ау]?)\s+|\s+(?:на рабочий стол|в архив|в zip)$","",RI).Trim();
        if(k.Contains("ярлык")&&!Regex.IsMatch(operation.Groups[2].Value,@"папк|файл|\\",RI)){
            var app=Apps.Search(name,3).FirstOrDefault(t=>t.Key==Catalog.Alias(name)&&File.Exists(t.Launch));
            if(app!=null)name=app.Launch;
        }
        string? selected=Regex.IsMatch(name,@"^(?:этот|эту|его|ее|выделенное|выбранное|выбранный файл|это)$",RI)?await Win.Sta(()=>WorkspaceFiles.ExplorerFolder(working,true)):null;
        var kind=Regex.IsMatch(operation.Groups[2].Value,@"^папк",RI)?"folder":Regex.IsMatch(operation.Groups[2].Value,@"^файл",RI)?"file":"either";
        string[] paths=selected!=null?[selected]:await Task.Run(()=>WorkspaceFiles.Find(WorkspaceFiles.Name(name),kind,null,FileSandbox,here,ct),ct);
        if(paths.Length!=1)return "Не вижу одного совпадения. Уточни имя или путь.";
        var src=paths[0];CheckSandbox(src);
        if(verb.Contains("путь")){
            if(verb.StartsWith("скопируй"))System.Windows.Clipboard.SetText(src);
            return src;
        }
        if(verb.Contains("ярлык")){
            string dest=WorkspaceFiles.Child(FileSandbox??WorkspaceFiles.Desktop,Path.GetFileNameWithoutExtension(src)+".lnk");
            CheckSandbox(dest);if(WorkspaceFiles.Exists(dest))return "Такой ярлык уже есть.";
            await Win.Sta(()=>{
                var shell=NewShellLink();
                try{
                    ((ILink)shell).SetPath(src);((ILink)shell).SetWorkingDirectory(Path.GetDirectoryName(src)!);
                    ((IPersistFile)shell).Save(dest,true);
                }finally{Marshal.FinalReleaseComObject(shell);}
                return true;
            });
            return File.Exists(dest)?"Создал ярлык.\n"+dest:"Windows не создала ярлык.";
        }
        if(Regex.IsMatch(verb,@"архив|упакуй|сожми")){
            var dest=src+".zip";CheckSandbox(dest);if(WorkspaceFiles.Exists(dest))return "Такой архив уже есть.";
            await Task.Run(()=>Archive(src,dest,ct),ct);return "Собрал архив.\n"+dest;
        }
        BeforeDesktop();Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=false,ArgumentList={"/select,",src}});
        return "Показываю в Проводнике.\n"+src;
    }
}
