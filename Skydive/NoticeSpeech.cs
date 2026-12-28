namespace Skydive;
internal sealed partial class Controller
{
    string? voiceTarget;
    internal static (string Mode,string Body) NoticeSpeech(string input)
    {
        string clean=Language.Strip(input).Trim(' ','!','?','.');
        if(Regex.IsMatch(clean,@"^переведи(?: это| мне| сообщение| уведомление| его)*(?: на \w+)?$",Language.I))return ("translate",clean);
        if(Regex.IsMatch(clean,@"^(?:отметь|пометь|отметить|считай|сделай)(?: его| это| её| уведомление| сообщение| последнее| как)* (?:прочитанн(?:ое|ым|ыми|ая|ую)|прочт[её]нн(?:ое|ым|ую))$",Language.I))return ("read","");
        if(Regex.IsMatch(clean,@"^(?:отправь|пошли|отправляй|отсылай|отправить)(?: ответ| это| сообщение| ему| ей)?$",Language.I))return ("send","");
        if(Regex.IsMatch(clean,@"^(?:закрой уведомление|скрой уведомление|отмена ответа|отмени ответ|не отправляй)$",Language.I))return ("hide","");
        var m=Regex.Match(clean,@"^(?:ответь|ответить|ответим|напиши в ответ|напиши ему|напиши ей)(?: (?:ему|ей|на сообщение|на это|на уведомление))?(?:[, :—]+(?:что )?(.*))?$",Language.I);
        if(!m.Success)return ("","");
        string words=m.Groups[1].Value.Trim(' ','«','»','"');
        bool submit=Regex.IsMatch(words,@"\s+и отправь(?: сообщение)?$",Language.I);
        return (submit?"post":"draft",Regex.Replace(words,@"\s+и отправь(?: сообщение)?$","",Language.I).TrimEnd(',',' '));
    }
    bool HandleNoticeSpeech(string text)
    {
        if(Island.VisibleNotice is not {} item)return false;
        var (action,body)=NoticeSpeech(text);
        if(action=="")return false;
        if(Busy)return true;
        if(action is "draft" or "post"&&Island.IsEditing&&!string.IsNullOrWhiteSpace(Island.ReplyEntry.Text)){
            Island.Snippet.Text="Уже есть ответ. Можно дополнить микрофоном.";
            return true;
        }
        if(action=="translate"){_=TranslateNotice(item,body);return true;}
        if(action=="hide"){Island.HideNotice();return true;}
        if(action=="read"){
            if(!Island.IsEditing)_=MarkNotice(item);
            return true;
        }
        if(action=="send"){
            if(Island.IsEditing)_=Island.SubmitReply();
            return true;
        }
        Island.Unmask();
        if(!Island.ReplyPossible)return true;
        if(body=="")Island.BeginDictation(false);
        else if(body.Length<=2000){
            Island.Compose();Island.ReplyEntry.Text=body;Island.ReplyEntry.CaretIndex=body.Length;
            if(action=="post")_=Island.SubmitReply();
        }
        return true;
    }
    async Task MarkNotice(ChatNotice item)
    {
        using var c=new CancellationTokenSource(24000);
        job=c;Island.Busy=true;
        try{
            var result=item.Demo?new ReplyResult(true,"Проба · прочитано"):
                await Agent.SendNotice(item,"прочитано",c.Token,true);
            if(result.Sent)WindowsAlerts.RemoveIfSame(item);
            if(Island.VisibleNotice==item){
                if(result.Sent){Island.HideNotice();Island.Toast(result.Info,3400);}
                else Island.Snippet.Text="Не удалось проверить чат";
            }
        }catch(Exception){if(Island.VisibleNotice==item)Island.Snippet.Text="Не смог открыть чат";}
        finally{Island.Busy=false;job=null;Pointer.Dismiss();MoodOf(Mood.Idle);}
    }
}
