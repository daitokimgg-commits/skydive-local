using System.Windows;
using System.Windows.Controls;

namespace Skydive;

public partial class Studio
{
    bool updatingProjects;
    internal void DisplayBookmarks(ProjectLibrary.Bookmark[] items,Guid selected)
    {
        updatingProjects=true;
        try{
            ProjectCount.Text=items.Length+" из 6";
            ProjectList.Visibility=ProjectAccess.Visibility=items.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(ProjectList.ItemsSource is not ProjectLibrary.Bookmark[] previous||!previous.SequenceEqual(items))
                ProjectList.ItemsSource=items;
            var picked=items.FirstOrDefault(x=>x.Id==selected);
            if(!Equals(picked,ProjectList.SelectedItem))
            {
                ProjectList.SelectedItem=picked;
                if(picked!=null)ProjectList.ScrollIntoView(picked);
            }
            ProjectList.IsEnabled=items.Length>0;
        }finally{updatingProjects=false;}
    }
    void BindPrivacy()
    {
        void LinkState(){
            bool enabled=agent.Link.Enabled;
            string status=agent.Link.Status;
            LinkStatus.Text=status;
            LinkQuickStatus.Text=status;
            LinkToggle.Content=enabled?"Отключить":"Подключить";
            LinkQuickToggle.IsChecked=enabled;
            LinkPing.IsEnabled=enabled;
        }
        agent.Link.Changed+=()=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(LinkState);};
        void ToggleLink(){
            try{
                if(agent.Link.Enabled){
                    if(IsBusy)Abort?.Invoke();
                    agent.Link.Stop();LinkHost.Unregister();
                }else{LinkHost.Register();agent.Link.Start();}
                LinkState();
            }catch(Exception ex){
                string message=ex is InvalidOperationException?ex.Message:"Не смог обновить доступ. Проверь регистрацию Sky Link.";
                LinkStatus.Text=LinkQuickStatus.Text=message;
                LinkQuickToggle.IsChecked=agent.Link.Enabled;
            }
        }
        LinkToggle.Click+=(_,_)=>ToggleLink();
        LinkQuickToggle.Click+=(_,_)=>ToggleLink();
        LinkFolder.Click+=(_,_)=>{
            try{Process.Start(new ProcessStartInfo(LinkHost.Extension){UseShellExecute=true});}
            catch{LinkStatus.Text="Папка Sky Link не найдена. Проверь установку.";}
        };
        LinkPing.Click+=async(_,_)=>{
            var result=await agent.Link.Ask(new{op="ping"},default,3200);
            LinkStatus.Text=result.Check=="pong"?"Связь проверена · "+agent.Link.Status:"Нажми значок Sky Link в браузере и проверь связь.";
        };
        LinkState();
        WindowCommands.IsChecked=settings.AllowDesktopCommands;
        FileCommands.IsChecked=settings.AllowFileSearch;
        AudioCommands.IsChecked=settings.AllowAudioCommands;
        VisualSearch.IsChecked=settings.AllowVisualFallback;
        VisibleChats.IsChecked=settings.IndexVisibleChats;
        ChatImages.IsChecked=settings.ChatOcr;
        var project=agent.Project;
        void RenderProject()
        {
            DisplayBookmarks(project.Items,project.Selected);
            ProjectStatus.Text=project.Status;
            PickProject.IsEnabled=settings.AllowFileSearch;
            ScanProject.IsEnabled=project.Connected;
            PauseProject.IsEnabled=settings.AllowFileSearch&&(project.Connected||project.Remembered);
            PauseProject.Content=project.Connected?"Отключить":"Подключить";
            ForgetProject.IsEnabled=project.Remembered;
        }
        ProjectList.SelectionChanged+=(_,_)=>{
            if(updatingProjects||ProjectList.SelectedItem is not ProjectLibrary.Bookmark b)return;
            try{project.Select(b.Id);RenderProject();}
            catch(Exception e){Paths.Log("project-choice",e);ProjectStatus.Text="Не удалось выбрать проект.";}
        };
        void Disconnect(bool forget,bool all=false)
        {
            if(IsBusy)Abort?.Invoke();
            settings.ProjectConnected=false;settings.Save();
            try{project.Pause(forget,all);settings.ProjectConnected=project.AnyConnected;settings.Save();RenderProject();}
            catch{ProjectStatus.Text="Не удалось удалить путь. Папка отключена.";}
        }
        project.Changed+=()=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(RenderProject);};
        PickProject.Click+=(_,_)=>{
            var dialog=new Microsoft.Win32.OpenFolderDialog{Title="Рабочая папка для поиска",Multiselect=false};
            if(dialog.ShowDialog(this)!=true)return;
            try{project.Connect(dialog.FolderName);settings.ProjectConnected=true;settings.Save();RenderProject();}
            catch(Exception e){ProjectStatus.Text=e is InvalidOperationException?e.Message:"Не удалось подключить папку.";}
        };
        PauseProject.Click+=(_,_)=>{
            if(project.Connected)Disconnect(false);
            else{
                try{project.Resume();settings.ProjectConnected=project.AnyConnected;settings.Save();RenderProject();}
                catch(Exception e){Paths.Log("project-resume",e);ProjectStatus.Text="Папка недоступна. Выбери её заново.";}
            }
        };
        ScanProject.Click+=(_,_)=>project.Refresh();
        ForgetProject.Click+=(_,_)=>Disconnect(true);
        RenderProject();
        void Status()
        {
            bool desktop=settings.AllowDesktopCommands;
            ButtonWatch.IsEnabled=VisibleChats.IsEnabled=VisualSearch.IsEnabled=desktop;
            ChatImages.IsEnabled=desktop&&settings.IndexVisibleChats;
            int n=(settings.WatchButtons?1:0)+(settings.IndexVisibleChats?1:0)+(settings.ChatOcr?1:0);
            SourceState.Text=!desktop?"Доступ к окнам приостановлен":n==0?"Фоновое чтение окон выключено":"Источников в фоне · "+n;
        }
        foreach(var box in new[]{WindowCommands,FileCommands,AudioCommands,VisualSearch,ButtonWatch,VisibleChats,ChatImages})
        {
            box.Click+=(_,_)=>{
                if(box.IsChecked!=true&&IsBusy)Abort?.Invoke();
                bool desktop=settings.AllowDesktopCommands=WindowCommands.IsChecked==true;
                settings.AllowFileSearch=FileCommands.IsChecked==true;
                settings.AllowAudioCommands=AudioCommands.IsChecked==true;
                if(!settings.AllowFileSearch&&project.AnyConnected)Disconnect(false,true);
                RenderProject();
                if(!desktop){VisualSearch.IsChecked=ButtonWatch.IsChecked=VisibleChats.IsChecked=false;agent.Selected=null;agent.CloseFeed();}
                if(VisibleChats.IsChecked!=true)ChatImages.IsChecked=false;
                settings.AllowVisualFallback=VisualSearch.IsChecked==true;
                settings.IndexVisibleChats=VisibleChats.IsChecked==true;
                settings.ChatOcr=ChatImages.IsChecked==true;
                settings.WatchButtons=ButtonWatch.IsChecked==true;
                settings.ConsentVersion=1;
                agent.InvalidateSources();
                SaveSettings();Status();
            };
        }
        ForgetChats.Click+=(_,_)=>{
            agent.InvalidateSources();
            try{agent.Book.Forget();SourceState.Text="Список и сохранённые имена удалены.";}
            catch{SourceState.Text="Не удалось очистить список чатов.";}
        };
        StopStep.Click+=(_,_)=>Abort?.Invoke();
        ForgetSteps.Click+=(_,_)=>{
            if(agent.Actions.Clear())RefreshSteps();
            else StepHistory.Text="Не удалось очистить журнал. Дождись завершения шага.";
        };
        agent.Actions.Changed+=()=>{if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(RefreshSteps);};
        Status();RefreshSteps();
    }
    void RefreshSteps()
    {
        string Format(StepStamp stamp)
        {
            string operation=stamp.Operation switch{
                SkyOperation.OpenApp=>"Запуск",SkyOperation.FindFile=>"Поиск файла",SkyOperation.SwitchWindow=>"Окно",
                SkyOperation.CopyProject=>"Копия",SkyOperation.UndoProjectCopy=>"Отмена копии",SkyOperation.OpenProject=>"Открытие проекта",
                SkyOperation.ReadProject=>"Проект",SkyOperation.PrimaryMonitor=>"Главный экран",SkyOperation.SkyLink=>"Sky Link",SkyOperation.AppVolume=>"Звук приложения",SkyOperation.Volume=>"Громкость",SkyOperation.ShowButton=>"Подсветка",SkyOperation.InvokeButton=>"Кнопка",_=>"Задача"};
            string status=stamp.Status switch{
                StepStatus.Running=>"в работе",StepStatus.Completed=>"проверено",StepStatus.Unknown=>"результат неизвестен",
                StepStatus.Blocked=>"остановлено",StepStatus.Cancelled=>"отменено",_=>"проверка"};
            return $"{stamp.At.LocalDateTime:HH:mm}   {operation} · {status}   {stamp.Milliseconds} мс";
        }
        var rows=agent.Actions.Recent.TakeLast(6).Reverse().ToArray();
        StepHistory.Text=rows.Length==0?"Журнал пуст":string.Join("\n",rows.Select(Format));
    }
}
