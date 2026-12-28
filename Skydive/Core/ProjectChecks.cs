namespace Skydive;

internal static partial class Diagnostics
{
    static async Task CheckProject()
    {
        string basePath=Path.Combine(Paths.Home,Guid.NewGuid().ToString("N"));
        string root=Directory.CreateDirectory(Path.Combine(basePath,"project")).FullName;
        var folder=Directory.CreateDirectory(Path.Combine(root,"reports")).FullName;
        var path=Path.Combine(folder,"Отчёт.docx");
        File.WriteAllText(path,"TEST-CONTENT-DO-NOT-INDEX");
        File.WriteAllText(Path.Combine(folder,"ignore.key"),"TEST");
        Directory.CreateDirectory(Path.Combine(root,".git"));
        File.WriteAllText(Path.Combine(root,".git","ignored.txt"),"TEST");
        var p=new SkyPointer();
        var a=new Agent(new Settings(),p);
        var index=a.Project;
        async Task WaitIndex(long previous)
        {
            for(int i=0;i<160&&(!index.Ready||index.Revision==previous);i++)await Task.Delay(35);
            Require(index.Ready&&index.Revision!=previous,"index published after revision");
        }
        try
        {
            index.Connect(root);await WaitIndex(0);
            var old=index.Revision;
            string result=await a.Request("найди в проекте файл Отчёт.docx",default);
            Require(a.LastStep?.Success==true&&result.Contains(path)&&!result.Contains("TEST-CONTENT"),"metadata-only project lookup");
            Require(index.Find("ignore.key","file",old).Length==0&&index.Find("ignored.txt","file",old).Length==0,"metadata exclusions");
            File.Move(path,Path.Combine(folder,"new.docx"));await WaitIndex(old);
            Require(index.Find("Отчёт","file",index.Revision).Length==0&&index.Find("new","file",index.Revision).Length==1,"rename observed");
            bool denied=false;try{index.Find("new","file",old);}catch(InvalidOperationException){denied=true;}
            Require(denied,"stale revision refused");
            var link=Paths.Data("junction");
            if(Directory.Exists(link))
            {
                bool blocked=false;
                try{WorkspaceFiles.CanChange(Path.Combine(link,"item.txt"));}catch(InvalidOperationException){blocked=true;}
                Require(blocked&&File.Exists(Paths.Data("real/item.txt")),"redirected parent refused");
            }
            else Note("SKIP optional junction fixture not provisioned");
            index.Pause();
            Require(index.Remembered&&!index.Connected&&!index.Ready,"paused with no cached results");
            var paused=index.Revision;
            File.WriteAllText(Path.Combine(folder,"later.txt"),"only fixture data");await Task.Delay(800);
            Require(index.Revision==paused,"watcher stopped");
            Require(!(await a.Request("найди в проекте файл later.txt",default)).Contains(folder)&&a.LastStep?.Success==false,"no fallback on denied project");
            index.Resume();await WaitIndex(paused);
            Require(index.Find("later","file",index.Revision).Length==1,"encrypted bookmark restored");
            index.Refresh(120);index.Pause(true);await Task.Delay(180);
            Require(!index.Remembered&&!index.Ready&&index.Root==null,"forget drops bookmark and pending scan");
        }
        finally{index.Dispose();a.Media.Dispose();p.Close();}
    }
}
