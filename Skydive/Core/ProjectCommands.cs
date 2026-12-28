using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Skydive;

internal sealed partial class Agent
{
    // One session-only receipt. Undo never accepts a path from speech or a model.
    sealed record CopyReceipt(long Grant,string Path,FileIdentity Identity,string Digest,long Until);
    volatile CopyReceipt? lastCopy;
    internal Func<string,CancellationToken,Action,bool>? TestRecycle;
    [StructLayout(LayoutKind.Sequential)]
    struct NativeFile
    {
        public uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,Volume,LengthHigh,LengthLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h,out NativeFile file);
    readonly record struct FileIdentity(uint Device,ulong Id,ulong Created,ulong Modified,long Length)
    {
        internal static FileIdentity Read(FileStream input)
        {
            if(!GetFileInformationByHandle(input.SafeFileHandle,out var f)||f.Links!=1||
                ((FileAttributes)f.Attributes&(FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                throw new InvalidOperationException("Не удалось проверить обычный локальный файл.");
            static ulong Join(uint high,uint low)=>((ulong)high<<32)|low;
            return new(f.Volume,Join(f.IndexHigh,f.IndexLow),Join(f.CreatedHigh,f.CreatedLow),Join(f.WriteHigh,f.WriteLow),input.Length);
        }
    }
    static FileStream OpenLocal(string path)
    {
        WorkspaceFiles.EnsurePlain(path);
        var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        if(stream.Length<=134217728)return stream;
        stream.Dispose();throw new InvalidOperationException("Для копии с проверкой выбери файл до 128 МБ.");
    }
    internal bool CopyUndoAvailable=>lastCopy is {} r&&Project.Grant==r.Grant&&Environment.TickCount64<r.Until;
    async Task<ActionResult?> ProjectCommand(string line,CancellationToken ct)
    {
        var normalized=line.Trim().TrimEnd('.','!');
        var copying=Regex.Match(normalized,@"^(?:сделай|создай) копию в проекте(?: файла)? (.+)$",RI);
        var open=ProjectReference.Open(normalized);
        var choose=Regex.Match(normalized,@"^выбери проект (.{1,128})$",RI);
        bool undo=normalized.Equals("отмени копирование в проекте",StringComparison.OrdinalIgnoreCase);
        bool list=Regex.IsMatch(normalized,@"^(?:мои проекты|список проектов|покажи проекты|какой проект выбран)$",RI);
        if(!copying.Success&&!undo&&!open.Success&&!list&&!choose.Success)return null;
        if(!prefs.AllowFileSearch||insidePlan||prefs.SessionPaused)return ActionResult.Block("Доступ к рабочим папкам выключен.");
        var items=Project.Items;
        if(items.Length==0)return ActionResult.Block("Добавь рабочую папку в настройках.");
        string Options()=>string.Join("\n",items.Select((b,i)=>$"{i+1}. {b}"+
            (items.Count(x=>ProjectReference.Same(x.Name,b.Name))>1?" · "+b.ParentFolder:"")+(b.Id==Project.Selected?" · выбран":"")));
        if(list)return ActionResult.Verified(Options(),"project-list");
        if(open.Success&&!open.Groups[1].Success&&items.Count(b=>b.Enabled)>1)
            return ActionResult.Block("Какой проект открыть? Скажи «открой проект номер 2».\n"+Options());
        var number=choose.Success?choose.Groups[1]:open.Groups[1];
        if(number.Success)
        {
            if(!PolicyEngine.Direct(normalized))return ActionResult.Block("Скажи название проекта отдельной командой.");
            int index=ProjectReference.Resolve(items,number.Value);
            if(index==-2)return ActionResult.Block("Несколько проектов с таким названием. Назови номер.\n"+Options());
            if(index<0)return ActionResult.Block("Не нашёл проект. Скажи точное название или номер.\n"+Options());
            if(index>=items.Length||!items[index].Enabled)return ActionResult.Block("Выбери подключённую папку.\n"+Options());
            if(preview||guide)return ActionResult.Verified((choose.Success?"Выбрать ":"Открыть ")+items[index],"preview");
            if(open.Success&&!prefs.AllowDesktopCommands)return ActionResult.Block("Управление окнами выключено.");
            ct.ThrowIfCancellationRequested();
            Project.Select(items[index].Id);
            if(Project.Selected!=items[index].Id||Project.Root!=items[index].Path)
                return ActionResult.Block("Проект изменился. Выбери папку ещё раз.");
            if(choose.Success)return ActionResult.Verified("Выбран проект «"+items[index]+"».","project-choice");
        }
        if(Project.Root is not {} root||!Project.Connected)return ActionResult.Block("Выбери подключённую папку в настройках.");
        if(preview||guide)return ActionResult.Verified(undo?"В Корзину только последнюю проверенную копию.":copying.Success?
            "Создать копию рядом с исходным файлом.":"Открыть папку "+root,"preview");
        var grant=Project.Grant;
        bool Authorized()=>CanUse("project")&&Project.Grant==grant&&Project.Root==root&&(!open.Success||prefs.AllowDesktopCommands);
        Task<ActionResult> Execute(SkyOperation op,string argument,string resource,Func<ActionRuntime.StepContext,ActionTarget,Task<ActionResult>> handler)
        {
            var target=new ActionTarget("project",Project.Selected.ToString("N"),Revision:grant,Element:resource);
            var request=ActionRequest.Create(taskId,op,RiskClass.LocalWrite,target,normalized,argument,15000);
            return Actions.Execute(request,Authorized,s=>handler(s,target),ct);
        }
        if(open.Success)
        {
            if(!prefs.AllowDesktopCommands)return ActionResult.Block("Команды для окон выключены.");
            BeforeDesktop();
            return await Execute(SkyOperation.OpenProject,normalized,root,async (step,key)=>{
                async Task<Target[]> Existing()=>await Win.Sta(()=>Win.Windows().Where(w=>w.Exe.Equals("explorer",StringComparison.OrdinalIgnoreCase))
                    .Where(w=>string.Equals(WorkspaceFiles.ExplorerFolder(w),root,StringComparison.OrdinalIgnoreCase)).ToArray());
                var existing=await Existing();
                if(existing.Length>1)return ActionResult.Block("Уже открыто несколько окон этой папки. Выбери одно из них.");
                ProjectIndex.ValidateRoot(root);
                step.Dispatch(key);
                if(existing.Length==1)Win.Activate(existing[0]);
                else using(Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"))
                    {UseShellExecute=false,ArgumentList={root}})){}
                for(int i=0;i<16;i++)
                {
                    await Task.Delay(150,step.Token);
                    if((await Existing()).Any(w=>w.Alive&&w.Hwnd==Win.GetForegroundWindow()))
                        return ActionResult.Verified("Открыт проект «"+Path.GetFileName(root)+"».","explorer-path");
                }
                return ActionResult.Uncertain("Windows не подтвердила открытие папки. Проверь Проводник.");
            });
        }
        if(undo)
        {
            if(lastCopy is not {} receipt||!CopyUndoAvailable)return ActionResult.Block("Нет доступной копии для отмены. Отмена действует 10 минут в том же проекте.");
            return await Execute(SkyOperation.UndoProjectCopy,normalized,receipt.Path,async (step,key)=>{
                if(ProjectEntry.Inspect(root,receipt.Path) is not {Folder:false})return ActionResult.Block("Не нашёл копию в исходной папке.");
                await using(var input=OpenLocal(receipt.Path))
                {
                    if(FileIdentity.Read(input)!=receipt.Identity||Convert.ToHexString(await SHA256.HashDataAsync(input,step.Token))!=receipt.Digest)
                        return ActionResult.Block("Копия изменилась. Оставил её на месте.");
                }
                void Commit()
                {
                    if(!CopyUndoAvailable||lastCopy!=receipt)throw new InvalidOperationException("Истёк срок отмены.");
                    using var file=OpenLocal(receipt.Path);
                    if(FileIdentity.Read(file)!=receipt.Identity)throw new InvalidOperationException("Копия изменилась.");
                    step.Dispatch(key);lastCopy=null;
                }
                bool removed=await Win.Sta(()=>TestRecycle!=null?TestRecycle(receipt.Path,step.Token,Commit):
                    WorkspaceFiles.Change(receipt.Path,"delete","",step.Token,Commit));
                return removed&&!File.Exists(receipt.Path)?ActionResult.Verified("Переместил копию в Корзину.","copy-recycled"):
                    ActionResult.Uncertain("Не удалось проверить отмену копирования.");
            });
        }
        if(!Project.Ready)return ActionResult.Block(Project.Status);
        var name=copying.Groups[1].Value.Trim();
        if(name.Length>160||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            return ActionResult.Block("Назови точное имя файла с расширением.");
        long revision=Project.Revision;
        var found=await Task.Run(()=>Project.Find(name,"file",revision),ct);
        if(found.Length!=1||!Path.GetFileName(found[0]).Equals(name,StringComparison.OrdinalIgnoreCase))
            return ActionResult.Block("Нужно одно совпадение. Укажи полное имя с расширением.");
        string src=found[0];
        if(!Regex.IsMatch(name,@"\.(?:docx|xlsx|pptx|odt|ods|odp|pdf|txt|md|csv|png|jpe?g|webp|bmp|mp4|wav|mp3|mov)$",RI))
            return ActionResult.Block("Для копирования выбери документ, изображение, аудио или видео.");
        string directory=Path.GetDirectoryName(src)!;
        string dest=WorkspaceFiles.Child(directory,Path.GetFileNameWithoutExtension(name)+" — копия"+Path.GetExtension(name));
        return await Execute(SkyOperation.CopyProject,name,src,async (step,key)=>{
            if(WorkspaceFiles.Exists(dest))return ActionResult.Block("Копия уже существует. Ничего не перезаписывал.");
            if(ProjectEntry.Inspect(root,src) is not {Folder:false})return ActionResult.Block("Файл перемещён.");
            string temp=WorkspaceFiles.Child(directory,".sky-"+Guid.NewGuid().ToString("N")+".tmp");
            bool ours=false;
            try
            {
                await using var input=OpenLocal(src);
                var identity=FileIdentity.Read(input);
                step.Check(key);
                // Preserve Windows alternate data streams, including zone information.
                File.Copy(src,temp,false);ours=true;
                step.Check(key);
                input.Position=0;
                var hash=Convert.ToHexString(await SHA256.HashDataAsync(input,step.Token));
                await using(var check=OpenLocal(temp))
                    if(Convert.ToHexString(await SHA256.HashDataAsync(check,step.Token))!=hash||FileIdentity.Read(input)!=identity)
                        return ActionResult.Block("Копия не прошла проверку.");
                WorkspaceFiles.EnsurePlain(dest);step.Dispatch(key);
                File.Move(temp,dest,false);ours=false;
                await using var verify=OpenLocal(dest);
                if(Convert.ToHexString(await SHA256.HashDataAsync(verify,step.Token))!=hash)
                    return ActionResult.Uncertain("Копия появилась, но её содержимое изменилось.");
                lastCopy=new(grant,dest,FileIdentity.Read(verify),hash,Environment.TickCount64+600000);
                return ActionResult.Verified("Проверил копию. Для отмены в течение 10 минут скажи «отмени копирование в проекте».\n"+dest,"copy-verified");
            }
            finally{if(ours){WorkspaceFiles.EnsurePlain(temp);File.Delete(temp);}}
        });
    }
}
