using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using static Skydive.Paint;
namespace Skydive;

// A lightweight, on-demand project desk. It is not a VM or a Windows security boundary.
internal sealed partial class SkyDesk:Window
{
    readonly Agent agent;
    internal readonly LiquidGlass Optic=new(){Corner=12,IsHitTestVisible=false};
    readonly DockPanel root=new(){Margin=new Thickness(22)};
    readonly StackPanel tabs=new(){Orientation=Orientation.Horizontal};
    readonly Grid stage=new();
    readonly TextBox url=new(){Foreground=Brushes.White,Background=Ink("50122142"),BorderBrush=Ink("45FFFFFF"),Padding=new Thickness(14,9,10,9),CaretBrush=Brushes.White,FontSize=15};
    readonly TextBlock project=new(){TextWrapping=TextWrapping.Wrap,FontSize=15,Foreground=Ink("C9EBF6FF"),Margin=new Thickness(2,20,2,16),MaxHeight=156};
    readonly TextBlock status=new(){FontSize=13,Foreground=Ink("C9E1EDFF"),Margin=new Thickness(3,14,0,0),TextTrimming=TextTrimming.CharacterEllipsis};
    readonly List<(WebView2 web,Button btn)> pages=new();
    public bool Dead {get;private set;}
    internal string? FixtureDirectory;
    internal WebView2? Active {get;private set;}
    internal int Count=>pages.Count;
    internal Action<string>? RunRequest;
    static Button KeyButton(string title,Action cmd,bool accent=false){
        var b=GlassSheet.Button(title,accent);b.Margin=new Thickness(3,3,3,3);b.Click+=(_,_)=>cmd();return b;
    }
    static TextBlock Label(string text,double size)=>new(){Text=text,Foreground=Brushes.White,FontSize=size,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,8,2,10)};
    static Border Tile(UIElement content)=>new(){Background=Crystal.Pane(),CornerRadius=new CornerRadius(27),BorderBrush=Crystal.Rim(),BorderThickness=new Thickness(1.25),Padding=new Thickness(23),Margin=new Thickness(5),Child=content};
    internal SkyDesk(Agent a){
        agent=a;Title="Мини-ПК Ская";Width=Math.Min(1060,SystemParameters.WorkArea.Width-40);Height=Math.Min(720,SystemParameters.WorkArea.Height-48);MinWidth=720;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=new FontFamily("Segoe UI Variable, Segoe UI");FontSize=14;
        Background=Ink("122441");Optic.ActiveGlass=a.LiveGlass;
        var shell=new Grid();shell.Children.Add(Optic);shell.Children.Add(root);Content=shell;
        LocationChanged+=(_,_)=>Optic.Schedule();StateChanged+=(_,_)=>Optic.Schedule();
        var bar=new DockPanel{Margin=new Thickness(0,0,0,8)};
        bar.Children.Add(KeyButton("Подборки",ShowBoard,true));bar.Children.Add(KeyButton("Студия",()=>Choose(null)));bar.Children.Add(KeyButton("+ Вкладка",()=>_ = Browse("https://www.google.com/",true)));
        var close=KeyButton("Закрыть вкладку",ClosePage);DockPanel.SetDock(close,Dock.Right);bar.Children.Add(close);
        bar.Children.Add(new ScrollViewer{Content=tabs,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden});
        DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
        var nav=new DockPanel{Margin=new Thickness(0,0,0,10)};
        nav.Children.Add(KeyButton("‹",()=>{if(Active?.CanGoBack==true)Active.GoBack();}));
        nav.Children.Add(KeyButton("↻",()=>Active?.Reload()));
        var go=KeyButton("Открыть",()=>_ = Browse(url.Text),true);DockPanel.SetDock(go,Dock.Right);nav.Children.Add(go);
        nav.Children.Add(Crystal.InputBox(url));url.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;_=Browse(url.Text);}};
        DockPanel.SetDock(nav,Dock.Top);root.Children.Add(nav);
        DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);root.Children.Add(stage);
        var home=new Grid();home.ColumnDefinitions.Add(new ColumnDefinition());home.ColumnDefinitions.Add(new ColumnDefinition());
        var left=new StackPanel();var top=new StackPanel{Orientation=Orientation.Horizontal};top.Children.Add(new Companion{Width=78,Height=78});top.Children.Add(Label("Проект Ская",25));left.Children.Add(top);
        left.Children.Add(project);
        left.Children.Add(KeyButton("Добавить фото, музыку или видео",Pick,true));
        left.Children.Add(KeyButton("Открыть результаты",()=>{var dir=Paths.Data("Creations");Directory.CreateDirectory(dir);Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});}));
        left.Children.Add(KeyButton("Очистить список",()=>{agent.ProjectFiles=[];Refresh();}));
        var right=new StackPanel();right.Children.Add(Label("Монтаж и обработка",22));
        var input=new TextBox{Height=100,Foreground=Brushes.White,Background=Ink("48111C36"),BorderBrush=Ink("45DEFAFF"),CaretBrush=Brushes.White,Padding=new Thickness(13),TextWrapping=TextWrapping.Wrap,FontSize=15};
        right.Children.Add(Crystal.InputBox(input));right.Children.Add(KeyButton("Обработать копию",()=>{if(input.Text.Trim().Length>0)RunRequest?.Invoke("Обработай файлы проекта. "+input.Text);},true));
        right.Children.Add(Label("Быстрые действия",16));
        foreach(string preset in new[]{"Склей видео","Сделай фото чёрно-белым","Видео 9:16 без звука"})
            right.Children.Add(KeyButton(preset,()=>{input.Text=preset;input.Focus();}));
        var r=Tile(new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden});Grid.SetColumn(r,1);home.Children.Add(Tile(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden}));home.Children.Add(r);stage.Children.Add(home);
        BuildBoard();Motion.Attach(this);Refresh();ShowBoard();
        Closed+=(_,_)=>{EndMovie();Dead=true;foreach(var p in pages)p.web.Dispose();pages.Clear();Active=null;};
    }
    internal void Refresh(){
        project.Text=agent.ProjectFiles.Length==0?"Выбери исходники для обработки. Скай сохранит результат отдельно.":string.Join("\n",agent.ProjectFiles.Select((f,i)=>$"{i+1}   {Path.GetFileName(f)}"));
        if(Active==null)status.Text=agent.LastRender??"Браузер загружается только при открытии вкладки. Закрытие окна освобождает его ресурсы.";
    }
    void Pick(){
        var dialog=new OpenFileDialog{Title="Медиа проекта",Multiselect=true,Filter="Фото, видео и музыка|*.jpg;*.png;*.jpeg;*.bmp;*.webp;*.mp4;*.mov;*.avi;*.mkv;*.webm;*.mp3;*.m4a;*.ogg;*.wav;*.flac"};
        if(dialog.ShowDialog(this)==true){agent.ProjectFiles=agent.ProjectFiles.Concat(dialog.FileNames).Distinct(StringComparer.OrdinalIgnoreCase).Take(15).ToArray();Refresh();}
    }
    void ClosePage(){
        if(Active==null)return;
        var p=pages.Find(t=>t.web==Active);Choose(null);stage.Children.Remove(p.web);tabs.Children.Remove(p.btn);pages.Remove(p);p.web.Dispose();
    }
    internal void Choose(WebView2? next){
        board.Visibility=Visibility.Collapsed;Active=next;stage.Children[0].Visibility=next==null?Visibility.Visible:Visibility.Collapsed;
        foreach(var p in pages){
            bool selected=p.web==next;
            p.web.Visibility=selected?Visibility.Visible:Visibility.Collapsed;p.btn.Opacity=selected?1:.64;
            if(p.web.CoreWebView2 is {} core){
                if(selected){core.Resume();core.IsMuted=false;}
                else{core.IsMuted=true;_=core.TrySuspendAsync();}
            }
        }
        url.Text=next?.CoreWebView2?.Source??"";Refresh();
    }
    internal static bool Allowed(string address)=>Uri.TryCreate(address,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.UserInfo==""&&!u.IsLoopback&&u.IsDefaultPort&&u.IdnHost.Contains('.')&&!System.Net.IPAddress.TryParse(u.IdnHost,out _)&&!Regex.IsMatch(u.IdnHost,@"\.(?:localhost|local|internal)$",RegexOptions.IgnoreCase);
    internal async Task<string> Browse(string text,bool newPage=false,CancellationToken ct=default,Action<WebView2>? created=null){
        try{
            ct.ThrowIfCancellationRequested();text=text.Trim();if(text=="")return "Что открыть?";
            if(!text.Contains("://"))text=Regex.IsMatch(text,@"^[\w.-]+\.[\p{L}]{2,}(?:/[^ ]*)?$")?"https://"+text:"https://www.google.com/search?q="+Uri.EscapeDataString(text);
            if(!Allowed(text))return status.Text="Для встроенной вкладки нужна HTTPS-ссылка.";
            if(newPage||Active==null){
                if(pages.Count>=5)return status.Text="Открыто пять вкладок. Закрой ненужную вкладку.";
                var view=new WebView2();var b=KeyButton("Загрузка…",()=>Choose(view));b.MaxWidth=143;
                pages.Add((view,b));stage.Children.Add(view);tabs.Children.Add(b);Choose(view);created?.Invoke(view);
                var env=await CoreWebView2Environment.CreateAsync(userDataFolder:Paths.Data("DeskWeb"));
                if(Dead||pages.All(p=>p.web!=view))return "Вкладка закрыта.";
                await view.EnsureCoreWebView2Async(env);
                var core=view.CoreWebView2;
                if(FixtureDirectory!=null&&text.StartsWith("https://sky-page.test/"))core.SetVirtualHostNameToFolderMapping("sky-page.test",FixtureDirectory,CoreWebView2HostResourceAccessKind.DenyCors);
                core.Settings.IsReputationCheckingRequired=true;core.Settings.IsPasswordAutosaveEnabled=true;
                core.Settings.IsGeneralAutofillEnabled=false;core.Settings.AreHostObjectsAllowed=false;core.Settings.IsWebMessageEnabled=false;
                core.DownloadStarting+=(_,e)=>e.Cancel=true;
                core.NavigationStarting+=(_,e)=>{if(!Allowed(e.Uri))e.Cancel=true;};
                core.ServerCertificateErrorDetected+=(_,e)=>{e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;status.Text="Не удалось проверить сертификат.";};
                core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
                core.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.IsUserInitiated&&Allowed(e.Uri))_=Browse(e.Uri,true);};
                core.SourceChanged+=(_,_)=>{if(Active==view)url.Text=core.Source;};
                core.DocumentTitleChanged+=(_,_)=>{var t=core.DocumentTitle;b.Content=t[..Math.Min(t.Length,17)];b.ToolTip=t;};
                ct.ThrowIfCancellationRequested();if(Active!=view)return "Вкладка сменилась.";
            }
            var browser=Active!.CoreWebView2;if(browser==null)return "Вкладка ещё загружается.";
            var tcs=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void LoadedPage(object? s,CoreWebView2NavigationCompletedEventArgs e)=>tcs.TrySetResult(e.IsSuccess);
            browser.NavigationCompleted+=LoadedPage;
            try{
                browser.Navigate(text);status.Text="Загружаю страницу…";
                bool loaded=await tcs.Task.WaitAsync(TimeSpan.FromSeconds(19),ct);
                return status.Text=loaded?"Открыто · "+browser.DocumentTitle:"Не удалось загрузить страницу.";
            }finally{if(!Dead&&Active?.CoreWebView2==browser)browser.NavigationCompleted-=LoadedPage;}
        }catch(OperationCanceledException){throw;}catch(Exception e){Paths.Log("desk-web",e);return status.Text="Страница не загрузилась.";}
    }
}

internal sealed partial class Agent
{
    internal bool LiveGlass=>prefs.Glass;
    internal SkyDesk? Desk;
    internal Action<string>? DeskRequest;
    internal Action<bool>? DeskChanged;
    internal void CloseDesk(){Desk?.Close();Desk=null;}
    internal void OpenDesk()
    {
        if(!prefs.DeskEnabled)return;
        if(Desk==null||Desk.Dead)Desk=new SkyDesk(this){RunRequest=DeskRequest};
        Desk.Refresh();Desk.Show();if(Desk.WindowState==WindowState.Minimized)Desk.WindowState=WindowState.Normal;Desk.Activate();
    }
    async Task<string?> DeskJob(string s,CancellationToken ct){
        if(Regex.IsMatch(s,@"^(?:покажи|открой|верни|где) (?:мои |последние |твои )?(?:подборки|подборку|варианты покупок|сравнение цен|сравнение товаров|результаты поиска)[.!?]*$",RI)){
            if(preview||guide)return "Подборки в мини-ПК";
            if(!prefs.DeskEnabled)return "Мини-ПК отключён.";
            OpenDesk();Desk!.ShowBoard();return "Показываю подборки в мини-ПК.";
        }
        const string desk=@"(?:мини[ -]?(?:пк|комп(?:ьютер)?)|тво[её] (?:окно|пространство)|рабочее пространство|стол ская|свой браузер|браузер ская)";
        if(Regex.Match(s,@"^(открой|покажи|включи|выключи|вруби|включить|закрой|отключи|запусти|скрой|убери) (?:свой )?"+desk+@"(?: ская)?[.!?]*$",RI) is {Success:true} m){
            if(preview||guide)return "Мини-ПК · "+s;
            if(Regex.IsMatch(m.Groups[1].Value,"выключи|отключи|включи|вруби",RI)){
                prefs.DeskEnabled=!Regex.IsMatch(m.Groups[1].Value,"выключи|отключи",RI);prefs.Save();DeskChanged?.Invoke(prefs.DeskEnabled);
            }
            if(!prefs.DeskEnabled||Regex.IsMatch(s,"^закрой|^скрой|^убери",RI)){CloseDesk();return prefs.DeskEnabled?"Закрыл мини-ПК.":"Мини-ПК отключён. Работаю в обычных приложениях.";}
            BeforeDesktop();OpenDesk();return "Мини-ПК открыт.";
        }
        var query=Regex.Match(s,@"^(?:открой|найди|поищи|покажи|загрузи)\s+(?:в |через |на )?(?:сво[её]м браузере|тво[её]м браузере|браузер[е]? ская|мини[ -]?пк|свой браузер|встроенн\w+ браузер\w*)[, :]+(.+)$",RI);
        if(!query.Success)return null;
        var text=query.Groups[1].Value;
        if(preview||guide)return "Вкладка Ская · "+text;
        BeforeDesktop();
        if(!prefs.DeskEnabled){
            string target=Uri.TryCreate(text,UriKind.Absolute,out var u)&&u.Scheme=="https"?u.AbsoluteUri:"https://www.google.com/search?q="+Uri.EscapeDataString(text);
            Process.Start(new ProcessStartInfo(target){UseShellExecute=true});return "Открыл в основном браузере.";
        }
        OpenDesk();return await Desk!.Browse(text,true,ct);
    }
}
