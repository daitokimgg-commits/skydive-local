namespace Skydive;

internal sealed partial class Agent
{
    string? reportRequest;
    long reportUntil;
    static string ResultPath(string stem,string extension){
        string root=Paths.Trial?Paths.Data("Результаты"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Skydive");
        Directory.CreateDirectory(root);
        return Path.Combine(root,$"{stem} {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}{extension}");
    }
    static void RevealResult(string path){
        if(Paths.Trial)return;
        try{
            using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
                UseShellExecute=false,Arguments="/select,\""+path+"\""});
        }catch(Exception e){Paths.Log("show-result",e);}
    }
    internal static bool ReportGoal(string line)=>Regex.IsMatch(line,@"\b(?:отч[её]т\w*|выгруз\w*|ведомост\w*|из (?:таблиц|файлов)|из папки|из excel|из csv)\b",RI)
        &&Regex.IsMatch(line,@"свод\w*|таблиц\w*|суммир\w*|сгруппируй|объедини|собери данные",RI)
        &&Regex.IsMatch(line,@"^(?:найди|сделай|нужна|подготовь|составь|помоги|создай|собери|из |по |проанализируй|сгруппируй|объедини|возьми|посмотри|открой|сведи)",RI);
    async Task<string?> Deliverable(string command,CancellationToken ct){
        var line=Clean(command);
        if(Regex.IsMatch(line,@"^(?:не |как |если |расскажи|объясни|переведи)|\bне (?:ищи|создавай|делай|открывай|сохраняй)\b",RI))return null;
        if(reportRequest!=null&&reportUntil>Environment.TickCount64&&Regex.IsMatch(line,
           @"^(?:а |теперь |а теперь )?(?:сгруппируй|группируй|разбей|пересчитай|сведи|покажи по|сделай по|по (?:город|менеджер|отдел|категори|товар|месяц|регио))",RI))
            line=Regex.Replace(reportRequest,@"\s+по (?:город|менеджер|отдел|категори|товар|месяц|регио)\w*.*$","",RI)+" "+line;
        if(ReportGoal(line)){
            if(!prefs.AllowFileSearch||prefs.SessionPaused)return FinishStep(ActionResult.Block("Поиск файлов выключен."));
            if(preview||guide)return "Найти отчёты, сверить столбцы и подготовить книгу Excel с исходными строками.";
            State(Mood.Work,"Ищу отчёты");
            long grant=Project.Grant;
            string[] roots=Project.Root is {} folder?[folder]:[Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")];
            var inputs=await Task.Run(()=>ReportSource.Find(roots,line,ct).ToArray(),ct);
            if(inputs.Length==0)return FinishStep(ActionResult.Block("Не нашёл отчётов в "+(Project.Connected?"рабочей папке":"документах, загрузках и на рабочем столе")+". Подключи папку с XLSX, CSV, TSV или DOCX в разделе «Данные»."));
            Progress("Читаю отчёты · "+inputs.Length);
            var file=ResultPath("Сводка Sky",".xlsx");
            var result=await Task.Run(()=>{
                int ignored=0;var tables=new List<SourceTable>();int count=0;
                foreach(var path in inputs){
                    ct.ThrowIfCancellationRequested();
                    if(!prefs.AllowFileSearch||Project.Grant!=grant||prefs.SessionPaused)throw new OperationCanceledException();
                    try{
                        var t=ReportSource.Tables(path,ct).ToList();
                        if(t.Count==0){ignored++;continue;}
                        count+=t.Sum(a=>a.Rows.Sum(r=>r.Length));
                        if(count>850000)throw new InvalidOperationException("Слишком много данных. Выбери папку с нужными отчётами.");
                        tables.AddRange(t);
                    }catch(Exception ex)when(ex is IOException or InvalidDataException or System.Xml.XmlException or
                       UnauthorizedAccessException or DecoderFallbackException or Microsoft.VisualBasic.FileIO.MalformedLineException){ignored++;}
                }
                var (summary,data,skipped)=ReportBook.Summarize(tables,line,ct);
                if(summary.Count<2)return "Не нашёл числовых строк с заголовками. Проверь формат отчётов.";
                if(!prefs.AllowFileSearch||Project.Grant!=grant||prefs.SessionPaused)throw new OperationCanceledException();
                ReportBook.Save(file,summary,data,ct);
                return $"Сводка по {tables.Count-skipped} табл. · {data.Count-1} значений. "+
                    (ignored+skipped>0?$"Пропущено файлов или таблиц · {ignored+skipped}. ":"")+
                    (inputs.Length==40?"Взял до 40 последних файлов. ":"")+"\n"+
                    string.Join("\n",summary.Skip(1).Take(3).Select(a=>$"{a[0]} · {a[1]} · {a[2]:N2}"))+"\n"+file;
            },ct);
            if(!File.Exists(file))return FinishStep(ActionResult.Block(result));
            reportRequest=line;reportUntil=Environment.TickCount64+300000;
            RevealResult(file);return FinishStep(ActionResult.Verified(result,"workbook reopened, both sheets and row counts verified"));
        }
        var code=Regex.Match(line,@"^(?:создай|напиши|подготовь|сделай|сгенерируй|помоги написать)\s+(?:мне )?(?:код|пример кода|скрипт|программу|страницу|сайт|мини-игру|приложение)\b",RI);
        if(!code.Success||Controls.Secure(line)||Regex.IsMatch(line,@"\bкод (?:доступа|из|подтверждения|безопасности)\b",RI))return null;
        if(preview||guide)return "Подготовить исходный файл и проверить синтаксис без запуска.";
        string ext=Regex.IsMatch(line,@"\b(?:python\d?|питон\w*|пайтон\w*|py)\b",RI)?".py":
            Regex.IsMatch(line,@"\b(?:javascript|js|node\.?js)\b",RI)?".js":
            Regex.IsMatch(line,@"\b(?:страницу|html|сайт|браузер\w*|мини-игру)\b",RI)?".html":
            Regex.IsMatch(line,@"c#|си шарп",RI)?".cs":Regex.IsMatch(line,@"gdscript|godot",RI)?".gd":".py";
        string output=ResultPath("Sky Code",ext);
        string error="",source="";
        for(int i=0;i<2;i++){
            State(Mood.Think,i==0?"Пишу код":"Исправляю синтаксис");
            string prompt="Create a single complete "+ext+" source file. Only source code, no markdown. Use Russian UI. Keep it compact and self-contained. No external dependencies. Never put secrets into files.";
            var answer=await Model.Ask(prompt,line+(i==0?"":"\nCorrect this syntax error: "+error+"\n"+source),ct,limit:1600);
            source=Regex.Replace(answer.Trim(),@"^```[^\n]*\n|\s*```$","").Trim();
            if(source.Length<10||source.StartsWith("```"))return FinishStep(ActionResult.Block("Не получил полный исходник."));
            string stage=output+".part";
            try{
                await File.WriteAllTextAsync(stage,source,new UTF8Encoding(false),ct);
                (bool ok,string status)=await CheckSource(ext,stage,source,ct);
                if(!ok){error=status;continue;}
                ct.ThrowIfCancellationRequested();
                File.Move(stage,output);RevealResult(output);
                return FinishStep(ActionResult.Verified($"Подготовил файл. {status} Программу не запускал.\n"+output,"source file saved"));
            }finally{if(File.Exists(stage))File.Delete(stage);}
        }
        return FinishStep(ActionResult.Block("Не получилось исправить синтаксис за две попытки. "+error));
    }
    internal static async Task<(bool ok,string note)> CheckSource(string ext,string stage,string content,CancellationToken ct){
        if(ext==".html")return content.Contains("</html>",StringComparison.OrdinalIgnoreCase)&&content.Contains("<body",StringComparison.OrdinalIgnoreCase)?
            (true,"Проверил структуру HTML."):(false,"Нет полной структуры HTML.");
        if(ext is not (".js" or ".py"))return (true,"Синтаксис не проверял.");
        string name=ext==".py"?"python.exe":"node.exe";
        string? exe=(Environment.GetEnvironmentVariable("PATH")??"").Split(';')
            .Where(s=>Path.IsPathFullyQualified(s)&&!s.StartsWith(@"\\")&&!s.Contains("WindowsApps",StringComparison.OrdinalIgnoreCase))
            .Select(s=>Path.Combine(s,name)).FirstOrDefault(File.Exists);
        if(exe==null)return (true,"В системе нет средства проверки синтаксиса.");
        var psi=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardError=true,RedirectStandardOutput=true,StandardInputEncoding=new UTF8Encoding(false)};
        psi.Environment.Remove("NODE_OPTIONS");
        if(ext==".py"){
            psi.ArgumentList.Add("-I");psi.ArgumentList.Add("-S");psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("import sys,ast; ast.parse(sys.stdin.buffer.read().decode('utf-8'))");
        }else{psi.ArgumentList.Add("--check");psi.ArgumentList.Add("-");}
        using var p=Process.Start(psi)!;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);limit.CancelAfter(TimeSpan.FromSeconds(8));
        using var stop=limit.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}});
        var err=p.StandardError.ReadToEndAsync(limit.Token);
        var stdout=p.StandardOutput.ReadToEndAsync(limit.Token);
        await p.StandardInput.WriteAsync(content.AsMemory(),limit.Token);p.StandardInput.Close();
        await p.WaitForExitAsync(limit.Token);await stdout;
        string why=(await err).Trim();
        return p.ExitCode==0?(true,"Синтаксис проверен."):(false,why[..Math.Min(360,why.Length)]);
    }
}
