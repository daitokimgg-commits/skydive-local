using System.Windows.Automation;
namespace Skydive;
internal sealed partial class Agent
{
    string authored="";long authoredUntil;
    static string GenerationTopic(string s)
    {
        s=Regex.Replace(s,@"\b(?:и |а потом |потом |затем )?(?:запиши|записать|вставь|напиши|набери|впиши|добавь|перенеси|помести|закинь|сохрани|скопируй|напечатай|создай|открой|сделай|пиши|положи)?\s*(?:этот текст|это|вс[её] это|из этого|его|с ним|с этим|мне)?\s*(?:в |в новом |в новый |в этот |в этом |внутри |новый |пустой )?(?:блокнот[аеи]?|notepad|текстов\w* документ\w*|текстов\w* файл\w*)\b"," ",RI);
        return Regex.Replace(s,@"[\s,]*(?:и |потом )?(?:вставь|скопируй|запиши|сохрани|набери|напечатай|впиши|напиши)(?: это| его| этот текст)?(?: сюда| тут| в поле| в чат| в него| в нем| в нём| там)?[.!]*$","",RI).Trim(' ',',','.');
    }
    async Task<string?> Writing(string raw,CancellationToken ct)
    {
        string s=Language.Strip(raw);
        if(Regex.IsMatch(s,@"\b(?:не (?:пиши|делай|надо)|телеграм\w*|телегу|телеге|дискорд\w*|дс|тг|на почту|в сообщении|отправь)\b",RI))return null;
        bool pad=Regex.IsMatch(s,@"\b(?:блокнот\w*|notepad|текстов\w* (?:документ\w*|файл\w*))\b",RI);
        bool insert=Regex.IsMatch(s,@"\b(?:вставь|впиши|напечатай|перенеси|набери|заполни|вставить|помести|вставляем)\b",RI);
        bool gen=Regex.IsMatch(s,@"\b(?:составь|сформируй|придумай|сгенерируй|разработай|сочини|подготовь|напиши|распиши|накинь|создай|сделай|нужен|нужно|дай)\b",RI)
            &&Regex.IsMatch(s,@"\b(?:промп?т\w*|расписани\w*|план(?:\s|$|а\b)|график\w*|эссе|рассказ\w*|сказк\w*|стих\w*|список дел|сочинени\w*|реферат\w*|тренировк\w*|историю|доклад\w*|резюме|меню на|конспект|сценарий|идеи|письмо для)\b",RI);
        bool again=Environment.TickCount64<authoredUntil&&Regex.IsMatch(s,@"^(?:а |давай |теперь )?(?:перенеси|сохрани|вставь|запиши|впиши|скопируй|закинь|напечатай|создай блокнот с)(?: его| это| этот текст| туда| с этим| полученный| ответ| вс[её]| последний| в| мне| блокнот| сюда| текстом| этим| ним| план| расписание| промп?т)*[.!]*$",RI);
        if(!pad&&!gen&&!again)return null;
        if(!gen&&!again&&(!pad||!Regex.IsMatch(s,@"\b(?:создай|сделай|создать|напиши|запиши|набери|напечатай|введи|вставь|вставить|напиши|написать|впиши|пиши|напиши|вбей|забей|помести|заполни)\b",RI)))return null;
        string text=again?authored:"";
        if(gen&&!again)
        {
            string topic=GenerationTopic(s);
            if(Regex.IsMatch(topic,@"\bпромп?т\w*\b",RI)&&!Regex.IsMatch(topic,@"\b(?:про|для|на тему|чтобы|под|о|с|как|об|по)\s+\S+|промп?т\w*[\s:]+[\p{L}]{4,}",RI))
                return AskNext("Для чего нужен промпт?",(n,c)=>WriteAnswer(topic+" для "+n,pad,insert,c));
            return await WriteAnswer(topic,pad,insert,ct);
        }
        if(!again)
        {
            var literal=Regex.Match(s,"[«“\"](.+)[»”\"]",RI);
            if(literal.Success)text=literal.Groups[1].Value;
            else{
                var m=Regex.Match(s,@"(?:напиши|напиши-ка|запиши|введи|вставь|впиши|забей|вбей|набери|пиши|написать|напечатай|помести|заполни|блокнот с текстом|блокнот со словами|блокнот и туда)\b[,: ]*(?:(?:в блокнот|в новый блокнот|в него|в н[её]м|туда|там|слова|следующий текст|текст|фразу|мне|вот что)[,:\s]+)*(.*)",RI);
                if(m.Success)text=Regex.Replace(m.Groups[1].Value,@"\s+в (?:новый )?блокнот[.!]*$","",RI).Trim();
            }
            if(Regex.IsMatch(text,@"^(?:в )?(?:новый )?блокнот[.!]*$",RI))text="";
        }
        if(!pad&&text=="")return null;
        if(preview||guide)return pad?"Создать документ Блокнота и записать "+text:"Вставить подготовленный текст.";
        if(pad)return await Notepad(text,ct);
        return await InsertGenerated(text,ct);
    }
    async Task<string> WriteAnswer(string topic,bool pad,bool insert,CancellationToken ct)
    {
        if(preview||guide)return "Составить текст"+(pad?" и записать в Блокнот.":insert?" и вставить.":".");
        State(Mood.Think,"Составляю текст");
        var text=await Model.Ask((prefs.EditWriting?Editorial.Guide+" ":"")+"Ты Скай. Создай запрошенный текст на русском, если не указан другой язык. Выдай только содержимое для вставки без вводной реплики, markdown-разметки, предложений продолжить или сообщений о действиях. Для расписания используй интервалы времени, короткие строки и перерывы. Для промпта пиши готовую четкую инструкцию. Сегодня "+DateTime.Now.ToString("dd.MM.yyyy HH:mm")+". Не выдумывай личные данные.",topic,ct,Stream,limit:840);
        if(!text.Contains("```"))text=prefs.EditWriting?await Editorial.Edit(Model,text,false,ct):Editorial.Punctuation(text);
        authored=text;authoredUntil=Environment.TickCount64+600000;
        if(pad)return await Notepad(text,ct);
        if(insert)return await InsertGenerated(text,ct);
        return text;
    }
    async Task<string> InsertGenerated(string text,CancellationToken ct)
    {
        BeforeDesktop();var w=Window();
        if(w.Console||w.Sensitive||Controls.Secure(text))return "Поле ввода защищено. Текст готов в диалоге.";
        await Foreground(w,ct);
        var field=await Ui(()=>Controls.Find(w,"",true),ct);
        if(AppOf(w)!="")return await ContinueDraft(new Draft(AppOf(w),"",Regex.Replace(text,@"\s+"," "),"",Current:true),ct);
        await Travel(w,field.Spot,false,ct);
        await Ui(()=>{
            Controls.Validate(field);ct.ThrowIfCancellationRequested();CheckFront(w);
            if(field.Element.TryGetCurrentPattern(ValuePattern.Pattern,out var value)&&!((ValuePattern)value).Current.IsReadOnly)
            {
                var v=(ValuePattern)value;v.SetValue(v.Current.Value+text);
            }else Controls.Type(field,Regex.Replace(text,@"\s+"," "),drive,ct);
            return true;
        },ct);
        return "Вставил подготовленный текст в "+DisplayApp(w)+".";
    }
    internal async Task<string> Notepad(string text,CancellationToken ct)
    {
        BeforeDesktop();ct.ThrowIfCancellationRequested();
        string id=DateTime.Now.ToString("HHmmss")+"-"+Guid.NewGuid().ToString("N")[..4];
        string path=Path.Combine(NewFolder(),"Скай "+id+".txt");
        text=text.Replace("\r\n","\n").Replace('\r','\n').Replace("\n","\r\n");
        await File.WriteAllTextAsync(path,"",new UTF8Encoding(true),ct);lastFile=path;
        void OpenEditor(){using var proc=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){UseShellExecute=true,ArgumentList={path}});}
        OpenEditor();
        Target? w=null;
        await WaitUntil(()=>{w=Win.Windows().FirstOrDefault(t=>t.Exe.Equals("notepad",StringComparison.OrdinalIgnoreCase)&&t.Title.Contains(id));return w!=null;},ct,6200);
        if(text=="")return w==null?"Создал пустой текстовый файл.\n"+path:"Открыл новый Блокнот.\n"+path;
        bool touched=false;
        if(w!=null)
        {
            try{
                await Foreground(w,ct);await Task.Delay(180,ct);
                var h=await Ui(()=>Controls.List(w).Where(t=>t.IsEdit&&!t.Risk).OrderByDescending(t=>t.Area.Height).FirstOrDefault(),ct);
                if(h!=null&&h.Handle!=0&&Win.GetAncestor(h.Handle,2)==w.Hwnd&&Regex.IsMatch(Win.Class(h.Handle),@"^(?:edit$|richedit)",RI)&&string.IsNullOrEmpty(await Ui(()=>ReadField(h),ct)))
                {
                    await Travel(w,h.Spot,false,ct);
                    var ptr=(nint)h.Handle;await Ui(()=>{h.Element.SetFocus();return true;},ct);
                    int pos=0,chunk=Math.Clamp(text.Length/38,4,125);
                    while(pos<text.Length)
                    {
                        ct.ThrowIfCancellationRequested();CheckFront(w);
                        if(!Win.Title(w.Hwnd).Contains(id)||!h.Element.Current.HasKeyboardFocus||Win.GetAncestor(ptr,2)!=w.Hwnd)throw new OperationCanceledException();
                        int end=Math.Min(pos+chunk,text.Length);if(end<text.Length&&(char.IsLowSurrogate(text[end])||text[end]=='\n'))end++;
                        if(Win.SendMessageTimeoutW(ptr,0xC2,1,text[pos..end],2,1200,out _)==0)break;
                        touched=true;pos=end;await Task.Delay(35,ct);
                    }
                    if(touched&&Win.Title(w.Hwnd).Contains(id)){
                        Hotkey(w,17,83);
                        await WaitUntil(()=>{try{return File.ReadAllText(path).Replace("\r","")==text.Replace("\r","");}catch(IOException){return false;}},ct,2500);
                    }
                }
            }catch(Exception e)when(e is not OperationCanceledException){Paths.Log("notepad",e);}
        }
        ct.ThrowIfCancellationRequested();
        if(File.ReadAllText(path).Replace("\r","")!=text.Replace("\r",""))
        {
            if(touched||new FileInfo(path).Length>3)path=Path.Combine(Path.GetDirectoryName(path)!,"Готовый текст "+id+".txt");
            else if(w!=null&&Win.Title(w.Hwnd).Contains(id)&&!Win.Title(w.Hwnd).StartsWith("*")&&Win.GetForegroundWindow()==w.Hwnd)
            {Hotkey(w,17,87);await Task.Delay(240,ct);}
            await File.WriteAllTextAsync(path,text,new UTF8Encoding(true),ct);lastFile=path;OpenEditor();
        }
        pointer.Finish(true,"Записал");
        return "Записал в Блокнот.\n"+path;
    }
}
