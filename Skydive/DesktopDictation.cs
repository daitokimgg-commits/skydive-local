using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Skydive.Paint;
namespace Skydive;

// A dictation is attached to one specific, focused, non-sensitive text control.
// Never activate a different window, submit a message or press Enter.
internal sealed record DesktopTextTarget(Hit Hit, int[] RuntimeId)
{
    internal static DesktopTextTarget? Capture()
    {
        try
        {
            if(Win.Inspect(Win.GetForegroundWindow()) is not {Sensitive:false,Console:false} w)return null;
            var el=AutomationElement.FocusedElement;
            var c=el.Current;
            if(c.ProcessId!=w.Pid||!c.IsEnabled||!c.HasKeyboardFocus||c.IsPassword||c.IsOffscreen||
               Controls.Secure(c.Name+" "+c.AutomationId)||
               (c.ControlType!=ControlType.Edit&&c.ControlType!=ControlType.Document))return null;
            if(c.BoundingRectangle.IsEmpty||!w.Bounds.Contains(Win.Center(c.BoundingRectangle)))return null;
            if(el.TryGetCurrentPattern(ValuePattern.Pattern,out var p)&&((ValuePattern)p).Current.IsReadOnly)return null;
            var runtime=el.GetRuntimeId();
            if(runtime.Length==0)return null;
            var hit=new Hit(w,el,c.Name.Trim(),c.AutomationId,c.ControlType,c.BoundingRectangle,c.NativeWindowHandle){Runtime=runtime};
            return new(hit,runtime);
        }
        catch{return null;}
    }
    internal bool StillFocused()
    {
        try
        {
            if(Win.GetForegroundWindow()!=Hit.Window.Hwnd||!Hit.Window.Alive)return false;
            var now=Capture();
            return now!=null&&now.Hit.Window.Hwnd==Hit.Window.Hwnd&&now.Hit.Window.Pid==Hit.Window.Pid&&
                now.Hit.Window.Title==Hit.Window.Title&&now.Hit.Id==Hit.Id&&now.Hit.Name==Hit.Name&&now.RuntimeId.SequenceEqual(RuntimeId)&&Hit.Element.Current.HasKeyboardFocus;
        }
        catch{return false;}
    }
    internal static string Clean(string value)=>Regex.Replace(value,@"[\p{Cc}]+"," ").Trim();
    internal static bool Valid(string value)=>value.Length is >0 and <=2500&&!value.Any(char.IsControl);
}

internal sealed class DictationDraft:Window
{
    internal readonly TextBox Entry;
    internal readonly TextBlock StatusText;
    internal Action? CopyText,DiscardText;
    internal DictationDraft(string target,string words,string shortcut)
    {
        Title="Skydive · Диктовка";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;ShowActivated=false;
        Width=430;SizeToContent=SizeToContent.Height;FontFamily=new FontFamily("Segoe UI");
        var panel=new StackPanel{Margin=new Thickness(18,15,18,14)};
        panel.Children.Add(new TextBlock{Text="ДИКТОВКА  ·  "+target,FontSize=12,FontWeight=FontWeights.SemiBold,
            Foreground=Ink("93D9FF"),TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=target,Margin=new Thickness(0,0,0,8)});
        Entry=new TextBox{Text=words,MaxLength=2500,TextWrapping=TextWrapping.Wrap,AcceptsReturn=false,
            MinHeight=48,MaxHeight=156,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(9),
            FontSize=15,Foreground=Brushes.White,Background=Ink("182841"),BorderBrush=Ink("42658C")};
        System.Windows.Automation.AutomationProperties.SetName(Entry,"Предпросмотр диктовки");
        panel.Children.Add(Entry);
        StatusText=new TextBlock{Text=shortcut+" — вставить в исходное поле. Esc — отменить.",
            Foreground=Ink("B9D2EA"),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,8,0,10)};
        panel.Children.Add(StatusText);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        Button Btn(string label,Action run){var b=new Button{Content=label,Padding=new Thickness(12,5,12,5),Margin=new Thickness(6,0,0,0)};b.Click+=(_,_)=>run();return b;}
        buttons.Children.Add(Btn("Копировать",()=>CopyText?.Invoke()));buttons.Children.Add(Btn("Отмена",()=>DiscardText?.Invoke()));panel.Children.Add(buttons);
        Content=new Border{CornerRadius=new CornerRadius(24),BorderThickness=new Thickness(1),BorderBrush=Ink("6189AC"),
            Background=Ink("101B2D"),Child=panel};
    }
}

internal sealed partial class Controller
{
    DesktopTextTarget? desktopCapture,desktopDraftTarget;
    DictationDraft? desktopDraft;
    bool insertQueued;
    CancellationTokenSource? dictationWorker;
    long insertBy;
    string dictationShortcut="Win + Alt + F";

    void RegisterDictation()
    {
        replyRegistered=Win.RegisterHotKey(hwnd,53,0x4009,0x46);
        if(!replyRegistered){dictationShortcut="Ctrl + Alt + F";replyRegistered=Win.RegisterHotKey(hwnd,53,0x4003,0x46);}
        Studio.Hotkeys.Text+="\n"+(replyRegistered?dictationShortcut+" — удерживай для диктовки в активное поле. Второе нажатие — вставить предпросмотр.":"Горячая клавиша диктовки занята.");
    }
    async void DesktopHotkey()
    {
        if(dictationWorker!=null)return;
        if(!Settings.AllowDesktopCommands){Island.Toast("Доступ к окнам выключен");return;}
        if(desktopDraft!=null)
        {
            if(desktopDraftTarget==null)
            {desktopDraft.StatusText.Text="Вернись в исходное поле и нажми "+dictationShortcut+" или скопируй текст.";return;}
            insertQueued=true;insertBy=Environment.TickCount64+2500;return;
        }
        if(Island.ReplyPossible){holdKey=0x46;Island.BeginDictation(true);return;}
        if(desktopCapture!=null||Busy||voice.Mode==ListenMode.Enroll||Island.InDictation||Island.IsEditing)return;
        var expected=Win.GetForegroundWindow();
        using var cts=new CancellationTokenSource(2500);dictationWorker=cts;
        DesktopTextTarget? target;
        try{target=await Task.Run(DesktopTextTarget.Capture,cts.Token).WaitAsync(cts.Token);}
        catch(OperationCanceledException){return;}
        finally{if(dictationWorker==cts)dictationWorker=null;}
        if(disposed||cts.IsCancellationRequested||Busy||!Settings.AllowDesktopCommands||
            expected!=Win.GetForegroundWindow()||!Win.Down(0x46))return;
        if(target==null){Island.Toast("Выбери обычное текстовое поле");Studio.Live.Text="Для диктовки выбери текстовое поле.";return;}
        Resume();desktopCapture=target;
        if(!Island.IsVisible)Collapse();
        if(Island.VisibleNotice!=null)Island.HideNotice();
        replies.Cancel();voice.Follow(0);StartMix();
        Status(Mood.Listen,"Диктовка в "+target.Hit.Window.Exe);
        Island.Recording(true);holdKey=0x46;releaseBy=Environment.TickCount64+61000;
        voice.Change(ListenMode.DictateHold,Settings.Microphone);
    }
    bool HearDesktop(SpeechEvent e)
    {
        if(desktopCapture==null)return false;
        if(e.Kind is "dictated" or "timeout" or "error" or "unknown")
        {
            var target=desktopCapture;desktopCapture=null;holdKey=0;
            Resume();MoodOf(Mood.Idle);
            string words=DesktopTextTarget.Clean(e.Kind=="dictated"?e.Text:"");
            if(words.Length==0){Island.Toast(e.Kind=="dictated"?"Не расслышал текст":e.Text);return true;}
            desktopDraftTarget=target;
            voice.Change(ListenMode.Off,Settings.Microphone); // do not treat preview speech as commands
            var draft=new DictationDraft(target.Hit.Window.Exe+" · "+target.Hit.Window.Title,words,dictationShortcut);
            desktopDraft=draft;
            draft.Closed+=(_,_)=>{if(desktopDraft==draft){dictationWorker?.Cancel();desktopDraft=null;desktopDraftTarget=null;insertQueued=false;if(!disposed)Resume();}};
            draft.CopyText=()=>{try{Clipboard.SetText(draft.Entry.Text);CloseDesktopDraft();Island.Toast("Текст скопирован");}catch{draft.StatusText.Text="Буфер обмена занят. Повтори копирование.";}};
            draft.DiscardText=()=>CloseDesktopDraft();
            draft.PreviewKeyDown+=(_,key)=>{if(key.Key==System.Windows.Input.Key.Escape){key.Handled=true;CloseDesktopDraft();}};
            var area=SystemParameters.WorkArea;draft.Width=Math.Min(draft.Width,area.Width-12);
            draft.Left=Math.Clamp(Island.Left+(Island.Width-draft.Width)/2,area.Left,Math.Max(area.Left,area.Right-draft.Width));
            draft.Top=Math.Clamp(Island.Top+Island.Height+4,area.Top,Math.Max(area.Top,area.Bottom-280));
            draft.Show();
            if(words.Length>2500)draft.StatusText.Text="Слишком длинный текст. Сократи до 2500 символов или скопируй.";
        }
        else if(e.Kind=="ready")Studio.MicName.Text=e.Text;
        else if(e.Kind=="partial")Studio.Live.Text=e.Text;
        return true;
    }
    async void DesktopDraftTick(long now)
    {
        if(!insertQueued||dictationWorker!=null)return;
        if(desktopDraft==null||desktopDraftTarget==null){insertQueued=false;return;}
        if(now>insertBy){insertQueued=false;return;}
        if(Win.Down(0x46)||Win.Down(0x12)||Win.Down(0x11)||Win.Down(0x5B)||Win.Down(0x5C))return;
        insertQueued=false;
        var draft=desktopDraft;var target=desktopDraftTarget;
        if(!Settings.AllowDesktopCommands||Win.GetForegroundWindow()!=target.Hit.Window.Hwnd){draft.StatusText.Text="Фокус изменился. Текст сохранён в предпросмотре.";return;}
        string text=DesktopTextTarget.Clean(draft.Entry.Text);
        if(!DesktopTextTarget.Valid(text)){draft.StatusText.Text="Нужен непустой текст до 2500 символов.";return;}
        using var cts=new CancellationTokenSource(7000);
        dictationWorker=cts;draft.Entry.IsReadOnly=true;
        var token=cts.Token;
        try
        {
            var pending=Task.Run(()=>{
                if(!target.StillFocused()||!Settings.AllowDesktopCommands)return false;
                token.ThrowIfCancellationRequested();
                Controls.Type(target.Hit,text,true,token,focusedOnly:true);
                return true;
            },token);
            _=pending.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
            bool inserted=await pending.WaitAsync(token);
            if(desktopDraft!=draft||disposed)return;
            if(!inserted){draft.StatusText.Text="Фокус изменился. Текст остался в предпросмотре.";return;}
            CloseDesktopDraft();Island.Toast("Передал текст · без отправки");
        }
        catch(Exception ex)
        {
            // Some characters may have reached the original field. No retry.
            if(desktopDraft!=draft||disposed)return;
            Paths.Log("desktop-dictate",ex);desktopDraftTarget=null;
            draft.StatusText.Text="Ввод прерван. Проверь исходное поле; остаток можно скопировать.";
        }
        finally
        {
            if(desktopDraft==draft)draft.Entry.IsReadOnly=false;
            if(dictationWorker==cts)dictationWorker=null;
        }
    }
    void CloseDesktopDraft(bool resume=true)
    {
        dictationWorker?.Cancel();
        var draft=desktopDraft;
        desktopDraft=null;desktopDraftTarget=null;insertQueued=false;
        if(draft!=null){draft.Entry.Clear();draft.Close();if(resume&&!disposed)Resume();}
    }
}
