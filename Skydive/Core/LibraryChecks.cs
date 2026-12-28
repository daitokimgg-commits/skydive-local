using System.Security.Cryptography;

namespace Skydive;

internal static partial class Diagnostics
{
    static async Task LibraryChecks()
    {
        var p=new SkyPointer();
        string one=Directory.CreateDirectory(Paths.Data("Проект одной папки")).FullName;
        string two=Directory.CreateDirectory(Paths.Data("Новая работа '34")).FullName;
        string old=Path.Combine(one,"Отчёт весна-2025.docx");
        string recent=Path.Combine(two,"Отчет лето.pdf");
        File.WriteAllText(old,"Synthetic only");File.SetLastWriteTime(old,DateTime.Today.AddHours(-12));
        File.WriteAllText(recent,"Not file contents to search");
        File.WriteAllText(Path.Combine(two,"Копия.pdf"),"demo");
        File.WriteAllText(Path.Combine(two,".private.pdf"),"excluded");
        Paths.SaveBytes("project-root.sky",ProtectedData.Protect(Encoding.UTF8.GetBytes(one),null,DataProtectionScope.CurrentUser));
        var settings=new Settings{ProjectConnected=true};
        var a=new Agent(settings,p);
        var library=a.Project;
        async Task Ready(ProjectLibrary system)
        {
            for(int i=0;i<200&&!system.Ready;i++)await Task.Delay(25);
            Require(system.Ready,"active project indexed");
            Require(system.HasFts,"in-memory SQLite FTS5 index");
        }
        try
        {
            library.Restore();await Ready(library);
            Require(library.Root==one&&!File.Exists(Paths.Data("project-root.sky")),"migrated selected 3.3 folder");
            var first=library.Selected;
            library.Connect(two);await Ready(library);
            var second=library.Selected;
            Require(library.Items.Length==2&&first!=second&&library.Root==two,"two distinct permissions");
            var reply=await a.Request("найди во всех проектах отчёт, который я менял вчера",default);
            Require(reply.Contains(old)&&!reply.Contains(recent),"date range across two selected folders");
            reply=await a.Request("найди в проекте отчёт за сегодня",default);
            Require(reply.Contains(recent)&&!reply.Contains(old),"active project and Russian spelling");
            reply=await a.Request("найди во всех проектах файлы PDF",default);
            Require(reply.Contains(recent)&&reply.Contains("Копия.pdf")&&!reply.Contains(".private"),"format, explicit scope, hidden files omitted");
            reply=await a.Request("найди в проекте файл contents",default);
            Require(!reply.Contains(recent),"no document text indexed");
            settings.Mode=WorkMode.Preview;
            reply=await a.Request("продолжи мой проект",default);
            Require(reply.Contains("Какой проект"),"multiple project prompt, no accidental open");
            reply=await a.Request("открой проект номер 1",default);
            Require(reply.Contains(Path.GetFileName(one))&&library.Selected==second,"preview cannot change project");
            reply=await a.Request("открой проект Проект одной папки",default);
            Require(reply.Contains(Path.GetFileName(one))&&library.Selected==second,"named project preview without launch");
            Require(ProjectReference.Permitted("открой проект Проект одной папки",one)&&!ProjectReference.Permitted("открой проект Проект одной папки",two),"named grant bound to folder");
            var duplicate=new ProjectLibrary.Bookmark(Guid.NewGuid(),Path.Combine(two,Path.GetFileName(one)),true);
            Require(ProjectReference.Resolve([library.Items[0],duplicate],"проект одной папки")==-2,"identical names require a number");
            settings.Mode=WorkMode.Background;
            await a.Request("выбери проект проект одной папки",default);
            Require(library.Selected==first,"exact project name");
            await a.Request("выбери проект НОВАЯ",default);
            Require(library.Selected==first,"substring cannot select project");
            await a.Request("выбери проект номер два",default);
            Require(library.Selected==second,"spoken project number");
            await a.Request("выбери проект 1",default);
            Require(library.Selected==first,"select numbered project");
            await a.Request("выбери проект 2",default);
            Require(library.Selected==second,"switch back to second project");
            var query=ProjectQuery.Parse("отчёт","file");
            Require(WindowsMetadata.FilterFor(query)=="System.FileName:~\"отчет\""&&!WindowsMetadata.FilterFor(query).Contains(two),"scoped Windows Search word tokens only");
            bool connected=false;
            await Task.Run(()=>WindowsMetadata.Find(two,query,()=>true,default,()=>connected=true));
            Note("INFO Windows Search "+(connected?"scoped query completed":"unavailable; local fallback"));
            bool revoked=false;
            try{WindowsMetadata.Find(two,query,()=>false,default);}catch(OperationCanceledException){revoked=true;}
            Require(revoked,"revocation checked before Search connection");
            library.Pause();
            Require(!library.Connected&&library.AnyConnected&&library.Root==null,"disconnect one of two roots");
            reply=await a.Request("найди во всех проектах отчёт",default);
            Require(reply.Contains(old)&&!reply.Contains(recent),"disconnected root cannot leak into cross-project query");
            using(var restart=new ProjectLibrary()){
                restart.Restore();
                Require(!restart.Connected&&restart.AnyConnected&&restart.Selected==second,"disabled root stays disabled across restart");
                restart.Select(first);await Ready(restart);
                Require(restart.Find("Отчёт весна-2025","file",restart.Revision).Single()==old,"full name on resumed index");
            }
            var binary=File.ReadAllBytes(Paths.Data(LocalCatalog.Bookmarks));
            Require(!Encoding.UTF8.GetString(binary).Contains(one)&&!Encoding.UTF8.GetString(binary).Contains("Копия.pdf"),"no plaintext project metadata on disk");
            library.Select(first);
            Require(library.Root==one,"switch without duplicating connection");
            string scratch=Path.Combine(one,"Проба.txt");
            string copy=Path.Combine(one,"Проба — копия.txt");
            File.WriteAllText(scratch,"Local test text");
            File.WriteAllText(scratch+":Zone.Identifier","[ZoneTransfer]\\r\\nZoneId=3\\r\\n");
            async Task Refresh(){library.Refresh();await Task.Delay(750);await Ready(library);}
            await Refresh();
            int undos=0;
            a.TestRecycle=(path,token,commit)=>{
                token.ThrowIfCancellationRequested();commit();undos++;
                File.Move(path,Path.Combine(Paths.Home,"recycled-by-test.txt"));
                return true;
            };
            await a.Request("сделай копию в проекте файла Проба.txt",default);
            Require(a.LastStep?.Success==true&&File.ReadAllText(copy)=="Local test text"&&a.CopyUndoAvailable,"verified project copy");
            Require(File.ReadAllText(copy+":Zone.Identifier").Contains("ZoneId=3"),"copy retains internet zone");
            await Refresh();
            await a.Request("сделай копию в проекте файла Проба.txt",default);
            Require(a.LastStep?.Success==false&&File.ReadAllText(copy)=="Local test text","no overwrite");
            await a.Request("отмени копирование в проекте",default);
            Require(a.LastStep?.Success==true&&!File.Exists(copy)&&File.Exists(scratch)&&undos==1,"undo only current copy via isolated sink");
            await a.Request("отмени копирование в проекте",default);
            Require(undos==1&&a.LastStep?.Success==false,"undo cannot replay");
            await Refresh();
            await a.Request("сделай копию в проекте файла Проба.txt",default);
            File.AppendAllText(copy," edits");
            await a.Request("отмени копирование в проекте",default);
            Require(undos==1&&File.ReadAllText(copy).EndsWith(" edits")&&a.LastStep?.Success==false,"modified copy cannot be undone");
            library.Pause(true,true);
            Require(!a.CopyUndoAvailable,"grant change invalidates undo receipt");
            using var reset=new ProjectLibrary();reset.Restore();
            Require(!reset.Remembered&&!reset.AnyConnected,"forget all durable grants");
        }
        finally{library.Dispose();a.Media.Dispose();p.Close();}
    }
}
