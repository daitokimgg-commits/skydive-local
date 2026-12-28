using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Skydive.Paint;
namespace Skydive;

internal sealed record ReplyResult(bool Sent,string Info,bool Attempted=false);
public partial class Island
{
    ChatNotice? notice;
    long untilNotice;
    bool composing,dictating,sending,finalNotice,masked;
    internal bool MaskNotices;
    internal Action<bool>? NoticeVisibility;
    internal Action<bool>? DictateReply;
    internal Action? StopDictating;
    internal Func<ChatNotice,string,Task<ReplyResult>>? PostReply;
    internal ChatNotice? VisibleNotice=>notice;
    internal bool IsEditing=>composing;
    internal bool CanReceive=>IsVisible&&notice==null&&!moving&&!recording&&!Busy&&!replying&&transientUntil==0;
    internal bool ReplyPossible=>notice is {CanReply:true}&&!sending&&!finalNotice&&!masked;
    internal bool InDictation=>dictating;
    const string Arrow="M 19,16 Q 18,9 8,9 L 8,14 L 1,7 L 8,0 L 8,5 Q 20,5 19,16 Z";
    const string SendArrow="M 0,7.5 L 20,0 L 13,20 L 9,11 L 15,5 L 8,10 Z";
    void InitNotices()
    {
        NoticePane.MouseLeftButtonUp+=(_,e)=>{if(masked&&!e.Handled){e.Handled=true;Unmask();}};
        DismissButton.Click+=(_,_)=>{if(sending)CancelJob?.Invoke();else HideNotice();};
        AnswerButton.Click+=async(_,_)=>{if(masked)Unmask();else if(!composing)Compose();else await SubmitReply();};
        ReplyMic.Click+=(_,_)=>{if(dictating)StopDictating?.Invoke();else BeginDictation(false);};
        ReplyEntry.TextChanged+=(_,_)=>UpdateComposer();
        ReplyEntry.PreviewKeyDown+=async(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;await SubmitReply();}
            else if(e.Key==Key.Escape){e.Handled=true;HideNotice();}
        };
        DataObject.AddPastingHandler(ReplyEntry,(_,e)=>{
            if(e.DataObject.GetData(DataFormats.UnicodeText) is string s){
                string line=Regex.Replace(s,@"\s*[\p{Cc}]+\s*"," ").Trim();
                if(line!=s){var data=new DataObject();data.SetText(line);e.DataObject=data;}
            }
        });
    }
    void UpdateComposer()
    {
        ComposeHint.Visibility=string.IsNullOrEmpty(ReplyEntry.Text)&&!dictating?Visibility.Visible:Visibility.Collapsed;
        AnswerButton.IsEnabled=masked||ReplyPossible&&!dictating&&(!composing||!string.IsNullOrWhiteSpace(ReplyEntry.Text));
        AnswerButton.Opacity=AnswerButton.IsEnabled?1:.52;
        ReplyEntry.IsReadOnly=sending||dictating;
        ReplyMic.IsEnabled=!sending;
    }
    internal bool Display(ChatNotice item)
    {
        if(notice!=null||recording||moving||Busy)return false;
        if(showingTrack)DismissTrack();
        if(replying)Compact(mini);
        transientUntil=0;anchorX=Left;anchorY=Top;
        notice=item;untilNotice=Environment.TickCount64+12900;
        Body.Visibility=Pet.Visibility=Visibility.Collapsed;
        NoticePane.Visibility=Visibility.Visible;
        bool tg=item.App=="Telegram";
        AvatarFill.Fill=tg?Mix(60,(0,"FF5BDAED"),(.5,"FF468AF5"),(1,"FF5641BF")):Mix(60,(0,"FFDA9CED"),(.52,"FF896AF1"),(1,"FF4251C5"));
        ServiceMark.Background=Ink(tg?"249FE1":"5865F2");
        ServiceLogo.Data=Geometry.Parse(tg?"M0,8 L19,0 L15,18 L8,12 L15,5 L6,11 Z":"M1,6 Q2,2 6,1 L7,3 Q10,2 13,3 L14,1 Q18,2 19,6 L20,13 Q18,16 14,16 L13,14 H7 L6,16 Q3,16 0,13 Z M5,9 A1.6,2 0 1 0 8.2,9 A1.6,2 0 1 0 5,9 M12,9 A1.6,2 0 1 0 15.2,9 A1.6,2 0 1 0 12,9");
        masked=MaskNotices;Monogram.Text=masked?"•":StringInfo.GetNextTextElement(item.Title).ToUpperInvariant();
        Monogram.FontSize=21;
        ServiceLabel.Text=item.App+(item.Demo?" · Проба":"");
        ServiceLabel.Foreground=Ink(tg?"8CD9FF":"BDB4FF");
        ContactName.Text=masked?"Новое сообщение":item.Title;
        Snippet.Text=masked?"Нажми, чтобы прочитать":item.Body;Snippet.ToolTip=masked?null:item.Body;Snippet.Foreground=Ink("E3ECF6FF");
        if(!masked&&!item.CanReply)Snippet.ToolTip=item.Body+"\nWindows не указала однозначный чат.";
        AnswerButton.Visibility=masked||item.CanReply?Visibility.Visible:Visibility.Collapsed;
        DismissButton.Content="\uE73E";AnswerButton.ToolTip="Ответить · Win + Alt + F";
        AnswerIcon.Data=Geometry.Parse(Arrow);
        if(masked){
            AnswerButton.ToolTip="Раскрыть сообщение";
            System.Windows.Automation.AutomationProperties.SetName(AnswerButton,"Раскрыть сообщение");
            AnswerIcon.Data=Geometry.Parse("M0,8 Q10,-6 20,8 Q10,22 0,8 Z M5,8 A5,5 0 1 1 15,8 A5,5 0 1 1 5,8 M8,8 A2,2 0 1 1 12,8 A2,2 0 1 1 8,8");
        }
        Expanded(492,95,anchorX,anchorY);
        UpdateComposer();Motion.Reveal(Root,new Point(.5,.4));NoticeVisibility?.Invoke(true);
        return true;
    }
    internal void Unmask(){
        if(!masked||notice==null)return;
        var item=notice;masked=false;untilNotice=Environment.TickCount64+12900;
        ContactName.Text=item.Title;Snippet.Text=item.Body;Snippet.ToolTip=item.Body;
        Monogram.Text=StringInfo.GetNextTextElement(item.Title).ToUpperInvariant();
        AnswerButton.Visibility=item.CanReply?Visibility.Visible:Visibility.Collapsed;
        AnswerButton.ToolTip="Ответить · Win + Alt + F";
        System.Windows.Automation.AutomationProperties.SetName(AnswerButton,"Ответить");
        AnswerIcon.Data=Geometry.Parse(Arrow);
        UpdateComposer();Motion.Appear(NoticePane);NoticeVisibility?.Invoke(true);
    }
    internal void Compose(bool activate=true)
    {
        if(!ReplyPossible)return;
        if(!composing){
            composing=true;ComposeBox.Visibility=Visibility.Visible;untilNotice=0;
            DismissButton.Content="\uE711";AnswerIcon.Data=Geometry.Parse(SendArrow);
            AnswerButton.ToolTip="Отправить · Enter";
            System.Windows.Automation.AutomationProperties.SetName(AnswerButton,"Отправить ответ");
            Expanded(574,146,anchorX,anchorY);
            UpdateComposer();Motion.Appear(ComposeBox);
        }
        if(activate){Activate();ReplyEntry.Focus();Keyboard.Focus(ReplyEntry);ReplyEntry.CaretIndex=ReplyEntry.Text.Length;}
    }
    internal void BeginDictation(bool hold,bool focus=true)
    {
        if(!ReplyPossible||dictating)return;
        Compose(focus);dictating=true;startedSpeaking=Environment.TickCount64;
        VoiceStripe.Visibility=Visibility.Visible;ReplyEntry.Visibility=Visibility.Collapsed;
        ReplyMic.Content="\uE71A";ReplyMic.Background=Ink("326EB6");
        Snippet.Text=hold?"Говори, затем отпусти клавиши":"Говори, затем сделай паузу";
        UpdateComposer();DictateReply?.Invoke(hold);
    }
    internal void EndDictation(string words,string? error=null,bool focus=true)
    {
        if(!dictating||notice==null)return;
        dictating=false;
        ReplyEntry.Visibility=Visibility.Visible;VoiceStripe.Visibility=Visibility.Collapsed;
        ReplyMic.Content="\uE720";ReplyMic.Background=Ink("224A8DEF");
        var text=(ReplyEntry.Text.TrimEnd()+" "+Regex.Replace(words,@"[\p{Cc}]+"," ")).Trim();
        if(text.Length<=ReplyEntry.MaxLength)ReplyEntry.Text=text;
        else error="Ответ длиннее 2000 знаков. Сократи его.";
        Snippet.Text=error??notice.Body;
        UpdateComposer();if(focus)Compose();
    }
    internal async Task SubmitReply()
    {
        if(!composing||!ReplyPossible||dictating||PostReply==null||notice==null)return;
        string text=ReplyEntry.Text.Trim();
        if(text.Length==0||text.Any(char.IsControl))return;
        var target=notice;
        sending=true;UpdateComposer();Snippet.Text="Проверяю переписку…";
        ReplyResult result;
        try{result=await PostReply(target,text);}
        catch(Exception){result=new(false,"Проверь чат. Результат неизвестен.",true);}
        if(notice!=target)return;
        sending=false;
        if(!result.Sent&&!result.Attempted){
            Snippet.Text=result.Info;Snippet.ToolTip=result.Info;Snippet.Foreground=Ink("FFDAA6");
            UpdateComposer();return;
        }
        composing=false;finalNotice=true;ReplyEntry.Clear();ComposeBox.Visibility=Visibility.Collapsed;
        AnswerButton.Visibility=Visibility.Collapsed;DismissButton.Content="\uE73E";
        Monogram.Text=result.Sent?"✓":"!";AvatarFill.Fill=Ink(result.Sent?"198E74":"B5783E");
        ContactName.Text=result.Sent?target.Demo?"Пробный ответ готов":"Отправлено":"Проверь отправку";
        Snippet.Text=result.Info;Snippet.ToolTip=result.Info;Snippet.Foreground=Ink("F5FFFFFF");
        Expanded(443,93,anchorX,anchorY);Motion.Appear(NoticePane);
        untilNotice=Environment.TickCount64+(result.Sent?2350:7000);
    }
    internal void HideNotice()
    {
        if(notice==null||sending)return;
        if(dictating)StopDictating?.Invoke();
        notice=null;masked=composing=dictating=finalNotice=false;
        NoticePane.Visibility=ComposeBox.Visibility=VoiceStripe.Visibility=Visibility.Collapsed;
        ReplyEntry.Visibility=Visibility.Visible;ReplyEntry.Clear();
        ContactName.Text=Snippet.Text=Monogram.Text=ServiceLabel.Text="";
        Snippet.ToolTip=null;
        System.Windows.Automation.AutomationProperties.SetName(AnswerButton,"Ответить");
        NoticeVisibility?.Invoke(false);RestoreDock();
    }
    internal void ReadingNotice()
    {
        if(notice!=null&&!sending&&!finalNotice&&!composing)
            untilNotice=Math.Max(untilNotice,Environment.TickCount64+6600);
    }
    void NoticeTick(long now)
    {
        if(notice==null||composing||sending||Busy)return;
        if(!finalNotice&&IsMouseOver)untilNotice=Math.Max(untilNotice,now+4200);
        if(untilNotice>0&&now>=untilNotice)HideNotice();
    }
}
