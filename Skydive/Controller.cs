using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Automation;
using System.Net.Http;
using Forms=System.Windows.Forms;
using System.Runtime.InteropServices;
using static Skydive.Paint;

namespace Skydive;

internal sealed partial class Controller:IDisposable
{
    internal readonly Settings Settings=Settings.Load();
    internal readonly Island Island=new();
    internal readonly SkyPointer Pointer=new();
    internal readonly Studio Studio;
    SkyDock? dock;
    bool dockHotkey;
    internal void OpenLinkSettings()
    {
        Open("settings");
        Studio.Dispatcher.InvokeAsync(()=>Studio.SkyLinkCard.BringIntoView(),DispatcherPriority.Loaded);
    }
    void RefreshDock()
    {
        if(testing||Paths.Recovery||disposed||hwnd==0)return;
        if(!Settings.DockEnabled){
            if(dockHotkey)Win.UnregisterHotKey(hwnd,54);
            dockHotkey=false;dock?.Dispose();dock=null;return;
        }
        try{
            if(dock==null){
                dock=new SkyDock(this);
                dockHotkey=Win.RegisterHotKey(hwnd,54,0x4003,0x44);
            }
            dock.Sync();
        }catch(Exception ex){
            Paths.Log("dock",ex);dock?.Dispose();dock=null;
            Studio.DockHint.Text="Не удалось показать панель. Попробуй включить её ещё раз.";
        }
    }
    internal readonly Agent Agent;
    private readonly VoiceEngine voice=new();
    private readonly Replies replies;
    private readonly DispatcherTimer timer=new(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(42)};
    private readonly Forms.NotifyIcon tray=new();
    private GlassMenu? menu;
    private readonly System.Drawing.Icon? icon;
    private readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
    private readonly bool testing;
    private nint hwnd,fore;
    DesktopEvents? desktopEvents;
    private bool disposed,held,escapeDown;
    private long lastEscape,lastMic,lastScan;
    private CancellationTokenSource? job;
    private string? interruption;
    private bool scanning,registered,talkRegistered;
    private string? lastAnswer;
    private string? recent;
    private long recentAt;
    internal bool Busy=>job!=null;
    internal VoiceEngine Voice=>voice;
    internal Controller(bool testing=false)
    {
        this.testing=testing;
        if(!Enum.IsDefined(Settings.Mode))Settings.Mode=WorkMode.Background;
        Agent=new Agent(Settings,Pointer);
        Studio=new Studio(Settings,Agent);
        replies=new Replies(voice);
        if(Win.Inspect(Win.GetForegroundWindow()) is {Sensitive:false} active)Agent.LastWindow=active;
        Agent.Origin=()=>Island.IsVisible?Island.Pet.PointToScreen(new Point(Island.Pet.ActualWidth/2,Island.Pet.ActualHeight/2)):
            Studio.Pet.PointToScreen(new Point(34,34));
        Pointer.Speed=Settings.PointerSpeed;
        Motion.Attach(Island);
        Agent.DeskRequest=s=>{if(!Busy)_=Run(s,false);};
        Agent.BeforeDesktop=()=>{if(Studio.IsVisible)Collapse();};
        Agent.Progress=s=>{Agent.StepName(s);if(Busy){Studio.Live.Text=s;if(s.StartsWith("Esc · "))Island.ShowReply(s+" — нажми Esc для отмены");else Island.Toast(s);}};
        Agent.Seeing=on=>{if(on){Studio.Live.Text="Смотрю на экран";Island.Toast("Вижу экран");Island.Led.Fill=Ink("73CEFF");}else Island.Led.Fill=Ink("7AFCDA");};
        Agent.Stream=t=>{if(Busy && !job!.IsCancellationRequested){Studio.Answer(t,false);if(!Studio.IsVisible)Island.ShowReply(t);}};
        Agent.ShowPage=Open;
        Agent.State=(m,s)=>{Agent.StepName(s);Status(m,s);};
        if(!testing)Island.Media=Agent.Media;
        Agent.RevealPlayer=()=>{if(Studio.IsVisible)Collapse();Island.BringPlayer();};
        Island.OpenPanel=()=>Open("home");
        Island.CancelJob=Stop;
        Island.Popup=()=>ShowMenu(true);
        Island.SpeakNow=StudioVoice;
        Island.Meter=()=>voice.Level;
        Island.Moved=SavePosition;
        BindWeather();BindAlerts();BindTools();
        Island.PickList=s=>Agent.Choices(s);
        Island.SavedMovie=Agent.SavedFilm;Island.SaveMovie=Agent.Bookmark;
        Island.PickMovie=s=>{if(!Busy){if(s=="")Agent.ForgetMovies();else _=Run(s,false);}};
        Studio.Back+=CloseStudio;
        Agent.LaunchTransition=async (app,token)=>{
            if(dock!=null&&dock.IsVisible)await dock.LaunchMotion(app,token);
        };
        Studio.Quit+=Quit;
        Studio.Command+=s=>_=Run(s,false);
        Studio.Launch+=a=>{if(!Busy){Collapse();_=Run("Открой "+a.Name,false,a);}};
        Studio.Scan+=()=>_=Scan();
        Studio.WakeChanged+=SetListening;
        Studio.MicChanged+=id=>{Settings.Microphone=id;Settings.Save();Resume();};
        Studio.StartVoice+=StudioVoice;
        Studio.BeginEnroll+=ToggleEnrollment;
        Studio.ClearProfile+=()=>
        {
            if(Busy)return;
            voice.RemoveOwner();
            Studio.Go("voice");
        };
        Studio.Abort+=Stop;
        Studio.Preferences+=Apply;
        voice.Event+=e=>Dispatch(()=>Hear(e));
        replies.Talking+=on=>Dispatch(()=>{if(!Busy)MoodOf(on?Mood.Speak:Mood.Idle);});
        replies.Error+=s=>Dispatch(()=>Studio.Foot.Text=s);
        timer.Tick+=(_,_)=>Tick();
        icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
    }
    void Dispatch(Action call){if(!disposed)ui.InvokeAsync(()=>{if(!disposed)call();});}

    internal void Boot(string? page=null)
    {
        if(!Paths.Recovery&&!File.Exists(Paths.Data("sky-settings.json")))
        {
            var legacy=Paths.Read("island-layout.json",new Dictionary<string,JsonElement>());
            if(legacy.TryGetValue("mini",out var mini))Settings.Compact=mini.ValueKind==JsonValueKind.True;
            if(legacy.TryGetValue("x",out var x)&&x.ValueKind==JsonValueKind.Number&&x.TryGetInt32(out int px))Settings.Left=px;
            if(legacy.TryGetValue("y",out var y)&&y.ValueKind==JsonValueKind.Number&&y.TryGetInt32(out int py))Settings.Top=py;
            Studio.Compact.IsChecked=Settings.Compact;
        }
        Apply();
        var area=SystemParameters.WorkArea;
        Island.Left=Settings.Left??(area.Left+(area.Width-Island.Width)/2);
        Island.Top=Settings.Top??area.Top+10;
        Fit(Island);
        Island.Activity(false,"Подключаю…");
        Island.Show();hwnd=new WindowInteropHelper(Island).Handle;
        Island.Pet.React(Mood.Watch,1700);
        if(!testing&&!Paths.Recovery)
        {
            HwndSource.FromHwnd(hwnd)?.AddHook(Hotkey);
            registered=Win.RegisterHotKey(hwnd,51,0x4006,0x20);
            talkRegistered=Win.RegisterHotKey(hwnd,52,0x4003,0x20);
            if(!registered||!talkRegistered)Studio.Hotkeys.Text=(registered?"Ctrl + Shift + Пробел — открыть. ":"Открывай через ярлык. ")+(talkRegistered?"Ctrl + Alt + Пробел — говорить.":"Комбинация речи занята. Используй кнопку микрофона.");
            StartupCheck.Optional("dictation",RegisterDictation);
            StartupCheck.Optional("desktop-events",()=>desktopEvents=new DesktopEvents());
            StartupCheck.Optional("session",BeginSessionEvents);
            StartupCheck.Optional("link",()=>{if(LinkHost.Registered){Agent.Link.Start();_=Task.Run(()=>StartupCheck.Optional("link-sync",LinkHost.SyncLegacy));}});
            if(Settings.ProjectConnected&&Settings.AllowFileSearch)StartupCheck.Optional("project",()=>Agent.Project.Restore());
            StartupCheck.Optional("tray",()=>{
                tray.Icon=icon;tray.Text="Skydive Local";
                tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Toggle();else if(e.Button==Forms.MouseButtons.Right)ShowMenu();};
                tray.Visible=true;
            });
            RefreshDock();
        }
        if(!Paths.Recovery){timer.Start();_=Scan();}
        Profile();
        Resume();
        if(!testing&&!Paths.Recovery){_=RefreshWeather();_=Task.Run(()=>LanguageNet.Read("открой блокнот"));_=Agent.Model.Warm(Settings.Warm);}
        if(Settings.Winter&&!testing&&!Paths.Recovery)SetWinter(true);
        if(page!=null)Open(page);
    }
    internal async Task Scan()
    {
        if(scanning)return;
        scanning=true;
        try{await Win.Sta(()=>{Agent.Apps.Refresh();return true;});Studio.ListApps();dock?.CatalogChanged();}
        catch(Exception e){Paths.Log("scan",e);Studio.Count.Text="Не удалось обновить каталог.";}
        finally{scanning=false;lastScan=Environment.TickCount64;}
    }
    nint Hotkey(nint h,int msg,nint w,nint lp,ref bool handled)
    {
        if(msg is 0x2b1 or 0x218)UpdateSession(msg,(int)w);
        if(msg!=0x0312||Settings.SessionPaused)return 0;
        handled=true;
        if(w==54){dock?.InvokeMenu();return 0;}
        if(w==53){DesktopHotkey();return 0;}
        if(w==51){if(Busy)Stop();else Toggle();}
        if(w==52&&!held)
        {
            if(desktopDraft!=null){CloseDesktopDraft();return 0;}
            if(Island.ReplyPossible){holdKey=0x20;Island.BeginDictation(true);return 0;}
            Stop();
            held=true;voice.Change(ListenMode.Hold,Settings.Microphone);Status(Mood.Listen,"Говори…");Island.Recording(true);
        }
        return 0;
    }
    void Tick()
    {
        if(Settings.SessionPaused)return;
        long now=Environment.TickCount64;
        CapsuleTick(now);
        DesktopDraftTick(now);
        if(held&&!Win.Down(0x20)){held=false;voice.Release();}
        bool esc=Win.Down(0x1B);
        if(esc&&!escapeDown)
        {
            if(desktopCapture!=null||desktopDraft!=null||dictationWorker!=null)Stop();
            if(Island.VisibleNotice!=null&&!Busy)Island.HideNotice();
            replies.Cancel();
            if(Agent.Badges)Agent.HideNumbers();
            if(now-lastEscape<1000||Busy)Stop();
            lastEscape=now;
        }
        escapeDown=esc;
        if(now-lastMic>100)
        {
            lastMic=now;
            if(!Busy&&desktopEvents!=null&&desktopEvents.Due(now,out bool changed))
            {
                nint active=Win.GetForegroundWindow();
                if(active!=fore||changed)
                {
                    if(active!=fore||Win.Pid(active)!=Environment.ProcessId)Agent.InvalidateSurface();
                    fore=active;
                    if(Win.Inspect(active) is {Sensitive:false,Console:false} win)
                    {Agent.LastWindow=win;Studio.RefreshTitle();}
                    else if(Win.Pid(active)!=Environment.ProcessId){Agent.LastWindow=null;Studio.RefreshTitle();}
                }
                bool monitor=Settings.AllowDesktopCommands&&(Settings.WatchButtons||Settings.IndexVisibleChats);
                desktopEvents.Track(active,monitor&&Settings.WatchButtons);
                if(monitor){Agent.IndexActive();Agent.UpdateSurface(active,now);}
            }
            if(Studio.IsVisible)
            {
                Studio.Pet.Level=voice.Level;
                Studio.Level.Width=2+voice.Level*328;
                if(Studio.Page=="settings")
            {
                Studio.ModelStatus.Text=Agent.Model.Status;
                string status=Settings.WatchButtons&&!Settings.SessionPaused&&desktopEvents!=null?desktopEvents.Status:"";
                if(status!=Studio.AutomationState.Text)Studio.AutomationState.Text=status;
            }
            }
            if(!scanning&&now-lastScan>600000)_=Scan();
        }
    }
    void Apply()
    {
        Island.Compact(Settings.Compact);Island.Optic.ActiveGlass=Settings.Glass;
        Island.Pet.Follow=Settings.Follow;Island.Pet.Reduced=Settings.ReducedMotion;
        if(!Settings.Speak)replies.Cancel();
        if(!Settings.AllowDesktopCommands&&(dictationWorker!=null||desktopDraft!=null||desktopCapture!=null))Stop();
        if(!Settings.WatchButtons||!Settings.AllowDesktopCommands)Agent.InvalidateSurface();
        desktopEvents?.Track(fore,!Settings.SessionPaused&&Settings.AllowDesktopCommands&&Settings.WatchButtons);
        desktopEvents?.Dirty();
        if(Island.IsLoaded)SavePosition();
        RefreshDock();
        if(!testing)Settings.Save();
    }
    static void Fit(Window w)
    {
        var a=SystemParameters.WorkArea;
        double l=SystemParameters.VirtualScreenLeft,t=SystemParameters.VirtualScreenTop;
        double r=l+SystemParameters.VirtualScreenWidth,b=t+SystemParameters.VirtualScreenHeight;
        if(w.Left+w.Width<l+20 || w.Left>r-20||w.Top+w.Height<t+16||w.Top>b-20){w.Left=(a.Width-w.Width)/2;w.Top=a.Top+12;}
        w.Left=Math.Clamp(w.Left,l,Math.Max(l,r-w.Width));
        w.Top=Math.Clamp(w.Top,t,Math.Max(t,b-w.Height-5));
    }
    void SavePosition()
    {
        Fit(Island);Settings.Left=(int)Math.Round(Island.RestLeft);Settings.Top=(int)Math.Round(Island.RestTop);
        if(!testing)Settings.Save();
    }
    internal GlassMenu BuildMenu(Point origin)
    {
        var result=new GlassMenu(origin,Settings.Glass,"Skydive",Busy?"Выполняю задачу":Settings.Listen?"Слушаю «Скай»":"Микрофон выключен");
        result.Row("\uE8A7","Открыть Skydive",()=>Open("home"),main:true);
        result.Row("\uE71D","Программы",()=>Open("apps"));
        result.Row("\uE7F4","Панель Sky",()=>{
            Settings.DockEnabled=!Settings.DockEnabled;
            Studio.DockSwitch.IsChecked=Settings.DockEnabled;
            Studio.DockHide.IsEnabled=Studio.DockZoom.IsEnabled=Settings.DockEnabled;
            Studio.ReplaceBar.IsEnabled=Settings.DockEnabled&&!Paths.Trial;
            Apply();
        },Settings.DockEnabled);
        if(Settings.DeskEnabled)result.Row("\uE7F4","Мини-ПК Ская",()=>Agent.OpenDesk());
        result.Row("\uE9CA","Новый год",()=>SetWinter(!Settings.Winter),Settings.Winter);
        result.Row("\uE9D9","Мой голос",()=>Open("voice"));
        result.Row("\uE77B","Мои данные",()=>Open("personal"));
        result.Row("\uE713","Настройки",()=>Open("settings"));
        result.Divider();
        result.Row("\uE720","Микрофон",()=>SetListening(!Settings.Listen),Settings.Listen);
        result.Row("\uE899","Мини-Скай",()=>{Settings.Compact=!Settings.Compact;Studio.Compact.IsChecked=Settings.Compact;Apply();},Settings.Compact);
        result.Row("\uE72E","Скрывать текст",()=>Privacy(!Settings.PrivateAlerts),Settings.PrivateAlerts);
        result.Row("\uE716","Работаем вместе",()=>{Settings.Mode=Settings.Mode==WorkMode.Shared?WorkMode.Background:WorkMode.Shared;Settings.Save();Studio.RefreshTitle();},Settings.Mode==WorkMode.Shared);
        result.Divider();
        result.Row("\uE81D","Вернуть в центр",()=>{var area=SystemParameters.WorkArea;Island.Left=area.Left+(area.Width-Island.Width)/2;Island.Top=area.Top+10;SavePosition();Collapse();});
        result.Row("\uE71A","Остановить действие",Stop);
        result.Row("\uE7E8","Выйти",Quit,warning:true);
        return result;
    }
    void ShowMenu(bool fromIsland=false)
    {
        if(menu?.IsVisible==true){menu.Close();return;}
        menu=BuildMenu(Win.Mouse);
        if(!fromIsland||!menu.DisplayJoined(Island))menu.Display();
    }
    bool folding;
    void Toggle(){if(Studio.IsVisible&&!folding)CloseStudio();else Open("home");}
    void CloseStudio(){
        if(folding)return;
        if(!Studio.IsVisible||Motion.CalmNow||testing){Collapse();return;}
        folding=true;
        Motion.Bloom(Studio.PanelRoot,new System.Windows.Point(.5,.04),()=>{
            if(folding&&!disposed)Collapse();
        });
    }
    internal void Open(string page)
    {
        if(disposed)return;
        if(folding){folding=false;Motion.StopBloom(Studio.PanelRoot);Motion.Reveal(Studio.PanelRoot);}
        if(!Studio.IsVisible)
        {
            Studio.Height=Math.Min(660,SystemParameters.WorkArea.Height-4);
            Studio.Left=Island.Left+(Island.Width-Studio.Width)/2;Studio.Top=Island.Top;
            Fit(Studio);
            Island.Hide();
            Studio.Show();
            Motion.Reveal(Studio.PanelRoot);
        }
        Studio.Go(page);Studio.Activate();
        if(page=="home")Studio.Entry.Focus();
        if(page=="apps"&&Environment.TickCount64-lastScan>15000)_=Scan();
        if(page=="voice")Profile();
    }
    internal void Collapse()
    {
        folding=false;Motion.StopBloom(Studio.PanelRoot);
        Studio.Hide();Island.Show();Island.Optic.Schedule();
        if(!Busy&&lastAnswer!=null){Island.ShowReply(lastAnswer);lastAnswer=null;}
    }
    private void MoodOf(Mood m)=>Studio.Pet.State=Island.Pet.State=m;
    void Status(Mood m,string s)
    {
        MoodOf(m);Studio.Live.Text=s;
        Island.Toast(s,3500);Studio.Live.ToolTip=s;
    }
    void AudioStatus(string text,bool active)
    {
        if(!Busy)Studio.Live.Text=text;
        Studio.Lamp.Fill=Ink(active?"7AFCDA":"FFBC82");
        Island.Activity(active,text);
        Studio.MicStatus.Text=text;
        if(!testing)tray.Text="Skydive · "+text[..Math.Min(text.Length,47)];
    }
    void SetListening(bool on)
    {
        Settings.Listen=on;Settings.Save();Studio.Listening.IsChecked=on;Resume();
    }
    void Resume()
    {
        desktopCapture=null;holdKey=0;
        mixDown.Dispose();restoreBy=0;held=false;Island.Recording(false);
        if(Island.InDictation)Island.EndDictation("","Диктовка прервана.",false);
        voice.Change(!Settings.SessionPaused&&Settings.Listen&&desktopDraft==null?ListenMode.Wake:ListenMode.Off,Settings.Microphone);
        if(!Settings.Listen){MoodOf(Mood.Idle);AudioStatus("Микрофон выключен",false);}
        else AudioStatus("Подключаю…",false);
    }
    internal void DockVoice(){if(!testing&&!Settings.SessionPaused&&!Busy)StudioVoice();}
    void StudioVoice()
    {
        if(Busy||desktopCapture!=null||desktopDraft!=null){Stop();return;}
        if(voice.Mode==ListenMode.Once){Resume();return;}
        replies.Cancel();voice.Change(ListenMode.Once,Settings.Microphone);
        Status(Mood.Listen,"Говори без «Скай»");if(Island.IsVisible)Island.Recording(true);
    }
    void ToggleEnrollment()
    {
        if(desktopDraft!=null||desktopCapture!=null)Stop();
        if(voice.Mode==ListenMode.Enroll){Resume();Profile();return;}
        replies.Cancel();voice.Change(ListenMode.Enroll,Settings.Microphone);
        Status(Mood.Listen,"Запись образцов");Profile();
    }
    void Profile()
    {
        bool setup=voice.Mode==ListenMode.Enroll;
        Studio.RemoveVoice.Visibility=(voice.Owner||voice.Corrupt)&&!setup?Visibility.Visible:Visibility.Collapsed;
        Studio.Enroll.Content=setup?"Отменить запись":voice.Owner?"Записать заново":"Запомнить мой голос";
        string[] phrases=["Скай, открой калькулятор и покажи, где находится кнопка сложения.","Я работаю за компьютером и хочу управлять приложениями голосом.","Сегодня хорошая погода, а вечером я буду заниматься своими проектами."];
        Studio.VoiceGuide.Text=setup?$"Фраза {voice.Samples+1} из 3. Прочитай и сделай паузу.\n«{phrases[Math.Min(voice.Samples,2)]}»":
            voice.Corrupt?"Не удалось открыть профиль. Запиши голос заново.":voice.Owner?"Узнаю твой голос. Скажи «Скай» один раз, дальше можно говорить без обращения.":"Пока принимаю команды после «Скай» от любого голоса. Для личного режима прочитай три короткие фразы.";
    }
    void Hear(SpeechEvent e)
    {
        if(disposed||Settings.SessionPaused)return;
        if(e.Revision>=0&&e.Revision!=voice.Revision)return;
        if(HearDesktop(e))return;
        if(e.Kind=="hearing"&&voice.Mode!=ListenMode.Enroll)StartMix();
        if(e.Kind is "command" or "stop" or "timeout" or "quiet" or "disarm" or "error" or "unknown" or "dictated"){mixDown.Dispose();restoreBy=0;}
        if(e.Kind=="dictated"||Island.InDictation){
            if(Island.InDictation&&e.Kind is "dictated" or "timeout" or "error" or "unknown"){
                Island.EndDictation(e.Kind=="dictated"?e.Text:"",e.Kind=="dictated"?null:e.Text);
                Resume();MoodOf(Mood.Idle);holdKey=0;
            }
            return;
        }
        switch(e.Kind)
        {
            case "loading": AudioStatus(e.Text,false);break;
            case "ready":
                Studio.MicName.Text=e.Text;
                AudioStatus(voice.Mode==ListenMode.Enroll?"Говори по образцу":voice.Mode==ListenMode.Wake?"Слушаю «Скай»":"Говори без «Скай»",true);
                break;
            case "hearing":
                if(Island.VisibleNotice!=null)Island.ReadingNotice();
                voiceTarget=Island.VisibleNotice?.Key;
                if(!Busy)MoodOf(Mood.Listen);
                break;
            case "quiet":case "disarm":
                if(!Busy)MoodOf(Mood.Idle);
                break;
            case "error": AudioStatus(e.Text,false);Island.Toast("Проверь микрофон");break;
            case "warning":case "retry":Studio.MicStatus.Text=e.Text;break;
            case "sample": Profile();Studio.MicStatus.Text="Образец принят. Дальше.";Studio.Pet.React(Mood.Joy);break;
            case "enrolled":case "profile":Resume();Profile();Studio.Foot.Text=e.Text;Studio.Pet.React(Mood.Joy);break;
            case "timeout":Resume();Profile();Status(Mood.Sad,e.Text);Studio.Foot.Text=e.Text;break;
            case "awake":if(!Busy)Status(Mood.Listen,"Слушаю тебя…");break;
            case "partial":
                if(Island.VisibleNotice!=null){Island.ReadingNotice();break;}
                if(!Busy&&voice.Mode!=ListenMode.Enroll)Studio.Live.Text=e.Text;break;
            case "unknown":if(!Busy)Status(Mood.Sad,"Повтори чуть длиннее");break;
            case "stop":if(Busy||Agent.Waiting)Stop();break;
            case "command":
                if(testing)return;
                if(voiceTarget!=Island.VisibleNotice?.Key&&NoticeSpeech(e.Text).Mode!=""){
                    if(voice.Mode!=ListenMode.Wake)Resume();
                    break;
                }
                if(HandleNoticeSpeech(e.Text)||Island.IsEditing){
                    if(!Island.InDictation&&voice.Mode!=ListenMode.Wake)Resume();
                    return;
                }
                if(Island.VisibleNotice!=null)Island.HideNotice();
                bool manual=voice.Mode!=ListenMode.Wake;
                if(manual)Resume();
                if(Agent.StopWord(e.Text)){Stop();return;}
                if(PolicyEngine.PaymentData(e.Text)){Island.Toast("Реквизиты вводятся на сайте банка");return;}
                if(recent==e.Text&&Environment.TickCount64-recentAt<1150)return;
                recent=e.Text;recentAt=Environment.TickCount64;
                if(Busy){interruption=e.Text;job?.Cancel();Pointer.Dismiss();return;}
                _=Run(e.Text,true);
                break;
        }
    }
    internal async Task Run(string text,bool spoken,AppEntry? app=null)
    {
        if(Agent.StopWord(text)){Stop();return;}
        if(job!=null||disposed||Settings.SessionPaused)return;
        if(desktopDraft!=null||desktopCapture!=null){Studio.Foot.Text="Сначала заверши диктовку.";return;}
        if(voice.Mode==ListenMode.Enroll){Studio.Foot.Text="Заверши запись голоса.";return;}
        replies.Cancel();
        using var c=new CancellationTokenSource(TimeSpan.FromSeconds(Regex.IsMatch(text,@"рис|иллюстрац|детал|наброс|изобраз|эскиз|пейзаж|пэйнт|пейнт|монтаж|обрежь",Language.I)?1500:300));job=c;
        var tm=Stopwatch.StartNew();
        if(PolicyEngine.PaymentData(text)){Studio.Start("Защищённые реквизиты");Studio.Answer("Введи реквизиты в форме банка или браузера.",true);job=null;return;}
        Studio.Start(text);Island.Busy=true;
        Status(Mood.Work,"Выполняю…");
        string result;Mood mood;
        try
        {
            if(scanning&&Agent.Apps.Entries.Length==0&&Agent.Instant(text)==null)
                for(int i=0;i<80&&scanning;i++)await Task.Delay(45,c.Token);
            if(app==null)result=await Agent.Request(text,c.Token);
            else result=await Agent.RunApp(app,c.Token);
            c.Token.ThrowIfCancellationRequested();
            mood=(app==null&&Agent.LastStep is {Success:false})||Regex.IsMatch(result,@"^(?:Не (?:в[иы]жу|наш[её]л|смог|получилось|удалось|вижу|получил|открыл|распознал)|Ошибка|Остановился|Изменил(?:ась|ся)|Нет доступа|Кнопка .*исчезла|Сайт долго)",Language.I)?Mood.Sad:Agent.Waiting?Mood.Listen:Mood.Joy;
        }
        catch(OperationCanceledException){Pointer.Dismiss();result="Остановлено.";mood=Mood.Stop;}
        catch(Exception ex)
        {
            Paths.Log("action",ex);Pointer.Finish(false,"Стоп");result=Explain(ex);mood=Mood.Sad;
        }
        finally{job=null;Island.Busy=false;}
        if(disposed)return;
        if(interruption is string next){interruption=null;await Run(next,true);return;}
        if(!testing&&Settings.Listen&&mood!=Mood.Stop&&(spoken||Agent.Waiting))voice.Follow(Agent.Waiting||Agent.Badges?24000:9500);
        Studio.Answer(result,true);
        Studio.Foot.Text=$"{(spoken?"Голос":"Текст")}   ·   {tm.ElapsedMilliseconds} мс   ·   Локально";
        Studio.Live.Text=voice.InConversation?"Можешь продолжить без «Скай»":Settings.Listen&&voice.Active?"Слушаю «Скай»":Settings.Listen?"Проверяю микрофон":"Микрофон выключен";
        MoodOf(Mood.Idle);Studio.Pet.React(mood,1650);Island.Pet.React(mood,1650);
        string shortText=result.Length<27?result:mood==Mood.Joy?"Готово":"Открой диалог";
        if(DrawDeferred())lastAnswer=null;else if(Island.IsVisible){Island.ShowReply(result);lastAnswer=null;}else lastAnswer=result;
        if(spoken && Settings.Speak && !testing && mood!=Mood.Stop)
        {
            string say=result.Split('\n')[0];
            if(result.Contains(@":\"))say="Готово. Файл сохранён.";
            replies.Say(say);
        }

    }
    internal string Explain(Exception e)=> e switch
    {
        InvalidOperationException=>e.Message,
        TimeoutException=>"Приложение не ответило вовремя. Повтори команду.",
        ElementNotAvailableException or COMException=>"Окно изменилось или не разрешает доступ. Повтори команду.",
        JsonException=>"Не получилось разобрать ответ модели. Попробуй другую формулировку.",
        HttpRequestException=>"Локальная модель недоступна. Проверь Ollama. Быстрые команды работают отдельно.",
        _=>"Не получилось завершить действие. "+e.GetBaseException().Message
    };
    internal void ReportError(Exception e){Stop();Studio.Foot.Text=Explain(e);}
    internal void Stop()
    {
        CloseDesktopDraft();
        interruption=null;voice.Follow(0);job?.Cancel();Agent.ForgetRequest();Agent.HideNumbers();Pointer.Dismiss();replies.Cancel();
        if(Island.InDictation||voice.Mode is ListenMode.Once or ListenMode.Hold or ListenMode.DictateHold or ListenMode.Dictate)Resume();
        Island.Recording(false);
        if(!Busy)MoodOf(Mood.Idle);
    }
    internal void Quit(){dock?.Dispose();dock=null;Studio.ClosingNow=true;Stop();Application.Current.Shutdown();}
    public void Dispose()
    {
        if(disposed)return;disposed=true;snow?.Stop();Agent.Link.Dispose();EndSessionEvents();desktopEvents?.Dispose();Agent.Project.Dispose();Agent.InvalidateSources();timer.Stop();job?.Cancel();
        if(dockHotkey)Win.UnregisterHotKey(hwnd,54);
        dock?.Dispose();dock=null;
        CloseDesktopDraft(false);
        CloseCapsule();
        if(registered)Win.UnregisterHotKey(hwnd,51);
        if(talkRegistered)Win.UnregisterHotKey(hwnd,52);
        tray.Visible=false;tray.Dispose();if(menu?.IsVisible==true)menu.Close();icon?.Dispose();
        Agent.HideNumbers();Agent.CloseDesk();Agent.CloseShop();Agent.Media.Dispose();replies.Dispose();voice.Dispose();
        Studio.ClosingNow=true;
    }
}
