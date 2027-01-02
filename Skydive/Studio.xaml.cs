using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using static Skydive.Paint;
using Microsoft.Win32;

namespace Skydive;
public partial class Studio:Window
{
    internal string Page {get;private set;}="home";
    internal bool IsBusy {get;private set;}
    internal event Action? Back, Quit, StartVoice, BeginEnroll, ClearProfile, Abort, Scan;
    internal event Action<string>? Command;
    internal event Action<AppEntry>? Launch;
    internal event Action<string>? MicChanged;
    internal event Action? Preferences;
    internal event Action<bool>? WakeChanged;
    private readonly Settings settings;
    private readonly Agent agent;
    private bool initializing=true;
    private TextBlock? response;
    private int searchRevision;
    private int limit=32;
    private readonly Dictionary<string,ImageSource?> icons=new();
    private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal bool ClosingNow;
    internal Studio(Settings prefs,Agent agent)
    {
        this.settings=prefs;this.agent=agent;
        InitializeComponent();Optic.InkTarget=this;
        var account=CinemaAccount.Read();
        CinemaHost.ItemsSource=CinemaAccount.Hosts;
        CinemaHost.SelectedItem=account.Host==""?CinemaAccount.Hosts[0]:account.Host;
        if(account.Host!="")CinemaStatus.Text="Контакт сохранён для "+account.Host;
        void Contact(bool forget){
            try{
                var contact=CinemaContact.Text.Trim();
                if(!forget&&contact=="")throw new ArgumentException();
                string host=(string)CinemaHost.SelectedItem;
                CinemaAccount.Save(host,forget?"":contact);
                CinemaContact.Clear();
                CinemaStatus.Text=forget?"Контакт удалён.":"Контакт сохранён для "+host;
            }catch(ArgumentException){CinemaStatus.Text="Укажи почту или номер с кодом страны без пробелов.";}
            catch(Exception){CinemaStatus.Text="Не удалось сохранить изменения.";}
        }
        SaveCinema.Click+=(_,_)=>Contact(false);
        ForgetCinema.Click+=(_,_)=>Contact(true);
        LiquidGlass.Calm=prefs.ReducedMotion;
        Optic.ActiveGlass=prefs.Glass;
        ButtonWatch.IsChecked=prefs.WatchButtons;
        DeskSwitch.IsChecked=prefs.DeskEnabled;OpenDesk.IsEnabled=prefs.DeskEnabled;
        OpenDesk.Click+=(_,_)=>{agent.BeforeDesktop();agent.OpenDesk();};
        agent.DeskChanged=on=>{DeskSwitch.IsChecked=on;OpenDesk.IsEnabled=on;};
        Clarity.Value=LiquidGlass.Clarity=Math.Clamp(prefs.Transparency,0,1);
        ClarityRead.Text=$"{Clarity.Value:0%}";
        Clarity.ValueChanged+=(_,_)=>{
            settings.Transparency=LiquidGlass.Clarity=Clarity.Value;ClarityRead.Text=$"{Clarity.Value:0%}";
            Optic.InvalidateVisual();Optic.Schedule();
        };
        Clarity.LostMouseCapture+=(_,_)=>settings.Save();
        Clarity.LostKeyboardFocus+=(_,_)=>settings.Save();
        Motion.Attach(this);
        SetUpChoices();
        Pet.Follow=prefs.Follow;Pet.Reduced=prefs.ReducedMotion;
        Talk.Click+=(_,_)=>Go("home");
        Personal.Click+=(_,_)=>Go("personal");
        LibraryTab.Click+=(_,_)=>Go("library");
        BindLibrary();
        DeliveryOpen.Click+=(_,_)=>GlassSheet.Address(settings.Glass,this);
        Signins.Click+=(_,_)=>Agent.Passwords();
        BindPrivacy();
        CardForget.Click+=(_,_)=>{
            try{CardStore.Forget();CardForget.Visibility=Visibility.Collapsed;CardNotice.Text="Данные карты прежней версии удалены.";}
            catch{CardNotice.Text="Не удалось удалить прежние данные.";}
        };
        Voice.Click+=(_,_)=>Go("voice");
        Programs.Click+=(_,_)=>Go("apps");
        Options.Click+=(_,_)=>Go("settings");
        MixerToggle.Click+=(_,_)=>{
            bool open=MixerSlot.Visibility!=Visibility.Visible;
            MixerSlot.Content=open?new MixerPane(settings):null;
            MixerSlot.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            MixerToggle.Content=open?"Скрыть микшер  ⌃":"Микшер приложений  ⌄";
            if(open)MixerSlot.BringIntoView();
        };
        Collapse.Click+=(_,_)=>Back?.Invoke();
        Exit.Click+=(_,_)=>Quit?.Invoke();
        Head.MouseLeftButtonDown+=(_,e)=>
        {
            if(e.Handled)return;
            if(Pet.IsMouseOver){ Pet.React(Mood.Love);return; }
            if(e.LeftButton==MouseButtonState.Pressed){DragMove();Optic.Schedule();}
        };
        LocationChanged+=(_,_)=>Optic.Schedule();
        Closing+=(_,e)=>{if(!ClosingNow){e.Cancel=true;Back?.Invoke();}};
        PreviewKeyDown+=(_,e)=>
        {
            if(e.Key!=Key.Escape)return;
            if(IsBusy)Abort?.Invoke();else Back?.Invoke();
            e.Handled=true;
        };
        Entry.TextChanged+=(_,_)=>Placeholder.Visibility=Entry.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        Entry.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(!IsBusy)Submit();}};
        Send.Click+=(_,_)=>{if(IsBusy)Abort?.Invoke();else Submit();};
        Mic.Click+=(_,_)=>StartVoice?.Invoke();
        Enroll.Click+=(_,_)=>BeginEnroll?.Invoke();
        RemoveVoice.Click+=(_,_)=>ClearProfile?.Invoke();
        Mode.Click+=(_,_)=>PickMode();
        WindowChoice.Click+=(_,_)=>PickWindow();
        Device.Click+=(_,_)=>PickMic();
        Search.TextChanged+=(_,_)=>{limit=32;ListApps();};
        Search.KeyDown+=(_,e)=>
        {
            if(e.Key==Key.Enter&&Search.Text.Trim().Length>0)
            {
                try{Launch?.Invoke(agent.Apps.Resolve(Search.Text));}catch(Exception ex){Count.Text=ex.Message;}
                e.Handled=true;
            }
        };
        RefreshApps.Click+=(_,_)=>{Count.Text="Проверяю приложения…";Scan?.Invoke();};
        Listening.IsChecked=prefs.Listen;TalkBack.IsChecked=prefs.Speak;
        Track.IsChecked=prefs.Follow;Glass.IsChecked=prefs.Glass;Calm.IsChecked=prefs.ReducedMotion;
        DockSwitch.IsChecked=prefs.DockEnabled;DockHide.IsChecked=prefs.DockAutoHide;DockZoom.IsChecked=prefs.DockMagnify;
        ReplaceBar.IsChecked=prefs.DockReplacesBar&&!Paths.Trial;
        DockHide.IsEnabled=DockZoom.IsEnabled=prefs.DockEnabled;ReplaceBar.IsEnabled=prefs.DockEnabled&&!Paths.Trial;
        if(Paths.Trial)DockHint.Text="В пробной версии панель Windows остаётся на месте.";
        BindTabDrag();
        TabRow.SizeChanged+=(_,_)=>PlaceLens(false);
        Preload.IsChecked=prefs.Warm;Compact.IsChecked=prefs.Compact;
        if(Paths.Trial){Title="Skydive 3.5 · отдельный профиль";Startup.IsChecked=false;Startup.IsEnabled=false;Startup.Content="Пробная версия · без автозапуска";}
        else using(var run=Registry.CurrentUser.OpenSubKey(RunKey))Startup.IsChecked=run?.GetValue("Skydive Local")!=null;
        Listening.Click+=(_,_)=>WakeChanged?.Invoke(Listening.IsChecked==true);
        Startup.Click+=(_,_)=>{
            if(Paths.Trial)return;
            try
            {
                using var key=Registry.CurrentUser.CreateSubKey(RunKey);
                if(Startup.IsChecked==true)key.SetValue("Skydive Local","\""+Environment.ProcessPath+"\" --startup");
                else key.DeleteValue("Skydive Local",false);
            }
            catch(Exception e){Paths.Log("startup",e);Foot.Text="Не удалось изменить автозапуск.";Startup.IsChecked=Startup.IsChecked!=true;}
        };
        foreach(var box in new[]{Track,Compact,Glass,TalkBack,Calm,Preload,DeskSwitch,DockSwitch,DockHide,DockZoom,ReplaceBar})
            box.Click+=(_,_)=>SaveSettings();
        AddressBook.Click+=(_,_)=>GlassSheet.Address(settings.Glass,this);
        SavedFiles.Click+=(_,_)=>{
            var dir=Paths.Data("Creations");Directory.CreateDirectory(dir);Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
        };
        BoardButton.Click+=(_,_)=>DeskHome();
        QuickTile("\uE7B3","Поручение","В текущем окне","9DECD0",()=>Seed("В этом окне "));
        QuickTile("\uE9F9","Сводка","Собрать отчёты","9FC5FF",()=>Seed("Найди в отчётах данные и составь сводную таблицу "));
        QuickTile("\uE7F4","Мини-ПК","Поиск и студия","81E7FF",DeskHome);
        QuickTile("\uE7C9","На экране","Показать кнопки","A8F5DA",()=>Command?.Invoke("Покажи кнопки с номерами"));
        QuickTile("\uE7BF","Игры","Найти плейс","D6B6FF",()=>Seed("Найди в Роблоксе "));
        QuickTile("\uE7BF","Покупки","Сравнить цены","FFDFAD",()=>Seed("Сравни цены на "),true);
        initializing=false;Go("home");RefreshTitle();
    }
    void DeskHome(){
        if(!settings.DeskEnabled){Go("settings");DeskSwitch.BringIntoView();return;}
        agent.BeforeDesktop();agent.OpenDesk();agent.Desk?.ShowBoard();
    }
    void Seed(string words){Entry.Text=words;Entry.CaretIndex=words.Length;Entry.Focus();}
    void QuickTile(string glyph,string title,string hint,string color,Action click,bool cart=false)
    {
        if(cart)glyph="\uE7BF";else if(title=="Игры")glyph="\uE7FC";
        var b=new Button{HorizontalContentAlignment=HorizontalAlignment.Stretch,Height=76,Margin=new Thickness(4),Padding=new Thickness(12,6,12,6),
            Background=Crystal.Pane(),BorderBrush=Crystal.Rim(),ToolTip=hint};
        var stack=new StackPanel();
        var top=new DockPanel();
        var arrow=new TextBlock{Text="\uE8A7",FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),Opacity=.77,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(arrow,Dock.Right);top.Children.Add(arrow);
        top.Children.Add(new Border{CornerRadius=new CornerRadius(10),Width=31,Height=31,Background=Mix(50,(0,"BE343840"),(1,"B01F222A")),BorderBrush=Ink("6A"+color),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,8,0),
            Child=new TextBlock{Text=glyph,Foreground=Ink(color),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,FontSize=16,FontFamily=arrow.FontFamily}});
        top.Children.Add(new TextBlock{Text=title,FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        stack.Children.Add(top);stack.Children.Add(new TextBlock{Text=hint,Opacity=.83,FontSize=12.8,Margin=new Thickness(2,7,0,0)});
        b.Content=stack;b.Click+=(_,_)=>click();
        System.Windows.Automation.AutomationProperties.SetName(b,title+" · "+hint);
        Examples.Children.Add(b);
    }
    internal Action ClearFeed=()=>{};
    void SetUpChoices()
    {
        SkySculpture.Choice=settings.SkyVariant=Math.Clamp(settings.SkyVariant,0,4);
        void PaintChoice(){
            int i=0;
            foreach(Button b in PetChoices.Children){
                bool selected=i++==settings.SkyVariant;
                b.BorderBrush=new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(selected?208:46),171,231,255));
                b.Background=new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(selected?88:13),125,196,255));
            }
        }
        for(int i=0;i<5;i++){
            int index=i;
            var avatar=new SkySculpture(104){Variant=index};
            var tile=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
            tile.Children.Add(new Image{Width=49,Height=49,Source=avatar.Frame(Mood.Idle,1.4f,0,0,0)});
            string name=SkySculpture.Names[i];
            tile.Children.Add(new TextBlock{Text=name,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,3)});
            var b=new Button{Content=tile,Margin=new Thickness(2),Padding=new Thickness(0,2,0,3),HorizontalContentAlignment=HorizontalAlignment.Center,ToolTip=name};
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            b.Click+=(_,_)=>{SkySculpture.Choice=settings.SkyVariant=index;PaintChoice();Pet.React(Mood.Love);settings.Save();Preferences?.Invoke();};
            PetChoices.Children.Add(b);
        }
        PaintChoice();SyncFocus();NaturalWriting.IsChecked=settings.EditWriting;
        ClearRecent.Click+=(_,_)=>{ClearFeed();NoticeStatus.Text="Лента очищена.";};
        foreach(var c in new[]{DoNotDisturb,CinemaQuiet,VoiceFocus,NaturalWriting})c.Click+=(_,_)=>{
            settings.Quiet=DoNotDisturb.IsChecked==true;settings.AutoQuiet=CinemaQuiet.IsChecked==true;
            settings.Duck=VoiceFocus.IsChecked==true;settings.EditWriting=NaturalWriting.IsChecked==true;
            settings.Save();Preferences?.Invoke();
        };
        void UpdateLook()=>TemplateName.Text=settings.SampleLook?.Caption??"Фирменное оформление Ская";
        UpdateLook();
        ChooseSample.Click+=async (_,_)=>{
            var d=new OpenFileDialog{Title="Образец оформления",Filter="Документы Office|*.docx;*.pptx;*.xlsx"};
            if(d.ShowDialog(this)!=true)return;
            try{settings.SampleLook=await Task.Run(()=>OfficeLook.FromSample(d.FileName));settings.Save();UpdateLook();}
            catch{TemplateName.Text="Не удалось прочитать оформление файла.";}
        };
        ClearSample.Click+=(_,_)=>{settings.SampleLook=null;settings.Save();UpdateLook();};
    }
    internal void SyncFocus(){DoNotDisturb.IsChecked=settings.Quiet;CinemaQuiet.IsChecked=settings.AutoQuiet;VoiceFocus.IsChecked=settings.Duck;}
    void SaveSettings()
    {
        settings.DockEnabled=DockSwitch.IsChecked==true;settings.DockAutoHide=DockHide.IsChecked==true;settings.DockMagnify=DockZoom.IsChecked==true;
        settings.DockReplacesBar=ReplaceBar.IsChecked==true&&!Paths.Trial;
        DockHide.IsEnabled=DockZoom.IsEnabled=settings.DockEnabled;ReplaceBar.IsEnabled=settings.DockEnabled&&!Paths.Trial;
        if(initializing)return;
        settings.Compact=Compact.IsChecked==true;settings.Glass=Glass.IsChecked==true;settings.Follow=Track.IsChecked==true;
        settings.Warm=Preload.IsChecked==true;settings.ReducedMotion=Calm.IsChecked==true;settings.Speak=TalkBack.IsChecked==true;
        settings.DeskEnabled=DeskSwitch.IsChecked==true;
        OpenDesk.IsEnabled=settings.DeskEnabled;
        if(!settings.DeskEnabled)agent.CloseDesk();
        settings.WatchButtons=ButtonWatch.IsChecked==true;LiquidGlass.Calm=settings.ReducedMotion;
        Pet.Follow=settings.Follow;Pet.Reduced=settings.ReducedMotion;
        Optic.ActiveGlass=settings.Glass;
        if(agent.Desk is {Dead:false} desk)desk.Optic.ActiveGlass=settings.Glass;
        if(agent.Store is {Dead:false} store)store.Optic.ActiveGlass=store.GlassEnabled=settings.Glass;
        Preferences?.Invoke();settings.Save();
    }
    internal void Go(string page)
    {
        Page=page;
        foreach(var (id,btn,pane) in new (string,Button,FrameworkElement)[]{("home",Talk,HomePane),("apps",Programs,AppPane),("voice",Voice,VoicePane),("library",LibraryTab,LibraryPane),("personal",Personal,PersonalPane),("settings",Options,SettingsPane)})
        {
            bool yes=page==id;
            if(yes&&pane.Visibility!=Visibility.Visible)Motion.Appear(pane);
            btn.Background=yes&&id=="settings"?Ink("4DFFFFFF"):Ink("00FFFFFF");
            btn.BorderBrush=yes&&id=="settings"?Ink("60FFFFFF"):Ink("00FFFFFF");
            pane.Visibility=yes?Visibility.Visible:Visibility.Collapsed;
        }
        PlaceLens(IsVisible);
        if(page=="library")RenderLibrary();
        if(page=="apps"){ListApps();Search.Focus();}
        if(page=="home"){RefreshTitle();Entry.Focus();}
        if(page=="settings")ModelStatus.Text=agent.Model.Status;
        if(page=="personal")CardForget.Visibility=CardStore.LegacyExists?Visibility.Visible:Visibility.Collapsed;
        if(page=="voice")Listening.IsChecked=settings.Listen;
    }

    void PlaceLens(bool animate)
    {
        int index=Array.IndexOf(TabPages,Page);
        TabLens.Visibility=index<0?Visibility.Collapsed:Visibility.Visible;
        if(index>=0&&TabRow.ActualWidth>0)Motion.MoveLens(TabLens,index,TabRow.ActualWidth/5,animate);
    }

    internal void Submit()
    {
        string str=Entry.Text.Trim();
        if(str.Length==0||IsBusy)return;
        Entry.Clear();Command?.Invoke(str);
    }

    void PickMode()
    {
        var menu=MenuAt(Mode);
        foreach(var (id,label) in new[]{(WorkMode.Shared,"Совместная работа · уступаю тебе"),(WorkMode.Background,"Фоновый · свой курсор"),(WorkMode.Drive,"Мышь · системный указатель"),(WorkMode.Guide,"Подсказка · только показать"),(WorkMode.Preview,"План · без действий")})
            Choice(menu,label,id==settings.Mode,()=>{settings.Mode=id;settings.Save();RefreshTitle();});
        menu.Display();
    }
    void PickWindow()
    {
        var menu=MenuAt(WindowChoice);
        Choice(menu,"Последнее активное окно",agent.Selected==null,()=>{agent.Selected=null;RefreshTitle();});
        foreach(var w in Win.Windows().Take(32))
        {
            string label=w.Exe+"   ·   "+w.Title[..Math.Min(w.Title.Length,45)];
            Choice(menu,label,agent.Selected?.Hwnd==w.Hwnd,()=>{agent.Selected=w;RefreshTitle();});
        }
        menu.Display();
    }
    void PickMic()
    {
        try
        {
            var menu=MenuAt(Device);
            Choice(menu,"Системный микрофон",settings.Microphone=="",()=>MicChanged?.Invoke(""));
            foreach(var mic in Microphone.All())Choice(menu,mic.Name,mic.Id==settings.Microphone||settings.Microphone=="fifine"&&mic.Name.Contains("fifine",StringComparison.OrdinalIgnoreCase),()=>MicChanged?.Invoke(mic.Id));
            menu.Display();
        }
        catch{MicStatus.Text="Не получилось открыть список микрофонов.";}
    }
    GlassMenu MenuAt(FrameworkElement b)
    {
        string title=b==Device?"Микрофон":b==Mode?"Как будем работать?":"Выбери окно";
        return new GlassMenu(b.PointToScreen(new Point(3,b.ActualHeight+15)),settings.Glass,title,large:true);
    }
    static void Choice(GlassMenu menu,string label,bool active,Action act)=>menu.Row(active?"\uE73E":"",label,act,main:active);
    internal void RefreshTitle()
    {
        var w=agent.Selected??agent.LastWindow;
        TargetText.Text=w==null?"Последнее окно":(agent.Selected==null?"Окно · ":"Закреплено · ")+w.Exe;
        if(w!=null&&agent.Surface is {} map&&map.Window.Hwnd==w.Hwnd&&map.Buttons.Length>0)TargetText.ToolTip=$"Вижу кнопок и ссылок · {map.Buttons.Length}";
        else TargetText.ToolTip="Выбрать окно";
        Mode.Content=settings.Mode switch{WorkMode.Shared=>"Вместе  ⌄",WorkMode.Background=>"Фоновый  ⌄",WorkMode.Guide=>"Подсказка  ⌄",WorkMode.Preview=>"Только план  ⌄",_=>"Мышь  ⌄"};
    }
    internal void ListApps()
    {
        if(Page!="apps")return;
        int rev=++searchRevision;
        SearchHint.Visibility=string.IsNullOrEmpty(Search.Text)?Visibility.Visible:Visibility.Collapsed;
        var rows=DockSearch.Find(agent.Apps.Entries,Search.Text,2000).ToList();
        AppList.Children.Clear();Count.Text=$"Найдено {rows.Count}   ·   Доступно {rows.Count(a=>a.CanRun)}";
        var iconsToFetch=new List<(AppEntry,Image)>();
        foreach(var a in rows.Take(limit))
        {
            var b=new Button{HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(9,6,13,6),Margin=new Thickness(0,0,5,4),ToolTip=a.Name+"\n"+a.Detail,IsEnabled=a.CanRun};
            var panel=new DockPanel{LastChildFill=true};
            var type=new TextBlock{Text=a.CanRun?"\uE8A7":"\uE946",FontFamily=new FontFamily("Segoe Fluent Icons"),Opacity=.82,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(type,Dock.Right);panel.Children.Add(type);
            var icon=new Image{Width=25,Height=25};
            var tile=new Grid{Width=34,Height=34,Margin=new Thickness(0,0,11,0)};
            tile.Children.Add(new Border{Background=Ink("33101E39"),CornerRadius=new CornerRadius(10),Child=new TextBlock{Text=a.Name[..1],HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
            tile.Children.Add(icon);panel.Children.Add(tile);
            var col=new StackPanel();
            col.Children.Add(new TextBlock{Text=a.Name,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=282,HorizontalAlignment=HorizontalAlignment.Left});
            col.Children.Add(new TextBlock{Text=a.Detail,Opacity=.8,FontSize=11});
            panel.Children.Add(col);b.Content=panel;b.Click+=(_,_)=>Launch?.Invoke(a);
            AppList.Children.Add(b);
            if(icons.TryGetValue(a.Key,out var img))icon.Source=img;
            else iconsToFetch.Add((a,icon));
        }
        if(rows.Count>limit){var next=new Button{Content="Показать ещё"};next.Click+=(_,_)=>{limit+=36;ListApps();};AppList.Children.Add(next);}
        if(limit==32)AppScroll.ScrollToHome();
        _=FetchIcons();
        async Task FetchIcons()
        {
            foreach(var (item,view) in iconsToFetch)
            {
                if(rev!=searchRevision||Page!="apps")return;
                var icon=await Task.Run(()=>Catalog.IconOf(item));
                icons[item.Key]=icon;
                if(icon!=null)view.Source=icon;
            }
        }
    }

    internal void Bubble(string text,bool user=false)
    {
        Welcome.Visibility=Visibility.Collapsed;
        var body=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14.5,LineHeight=21,Foreground=Ink("F5FAFF")};
        var border=new Border{Child=body,MaxWidth=349,HorizontalAlignment=user?HorizontalAlignment.Right:HorizontalAlignment.Left,
            CornerRadius=user?new CornerRadius(18,18,5,18):new CornerRadius(18,18,18,5),
            BorderThickness=new Thickness(.8),BorderBrush=Ink(user?"49BDDCFF":"2CFFFFFF"),
            Background=user?Mix(23,(0,"E92C73C6"),(1,"EB28599A")):Mix(40,(0,"CF222328"),(1,"BF15151A")),Padding=new Thickness(14,10,14,10),Margin=new Thickness(2,2,6,7)};
        var copy=new MenuItem{Header="Копировать"};
        copy.Click+=(_,_)=>{try{Clipboard.SetText(body.Text);}catch{Foot.Text="Буфер обмена занят.";}};
        border.ContextMenu=new ContextMenu();border.ContextMenu.Items.Add(copy);
        ChatLog.Children.Add(border);Motion.Appear(border);
        if(ChatLog.Children.Count>60)ChatLog.Children.RemoveAt(0);
        if(!user)response=body;
        Conversation.ScrollToEnd();
    }
    internal void Start(string command)
    {
        IsBusy=true;Send.Content="\uE71A";Send.ToolTip="Стоп";Mic.IsEnabled=false;
        Bubble(command,true);response=null;
    }
    internal void Answer(string value,bool final)
    {
        if(response==null)Bubble(value);else response.Text=value;
        Conversation.ScrollToEnd();
        if(final){response=null;IsBusy=false;Send.Content="\uE74A";Mic.IsEnabled=true;Send.ToolTip="Выполнить (Enter)";RefreshTitle();}
    }
}
