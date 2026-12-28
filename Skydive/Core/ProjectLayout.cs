using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Skydive;

internal static partial class Diagnostics
{
    static Task ProjectLayout()
    {
        var p=new SkyPointer();
        var cfg=new Settings{AllowFileSearch=true};
        var a=new Agent(cfg,p);
        var studio=new Studio(cfg,a){ShowActivated=false,ShowInTaskbar=false};
        try
        {
            var card=studio.ProjectCard;
            ((Panel)card.Parent).Children.Remove(card);
            var wrapper=new Border{Child=card,Padding=new Thickness(12),Background=new SolidColorBrush(Color.FromRgb(22,39,68)),UseLayoutRounding=true};
            wrapper.Resources.MergedDictionaries.Add(studio.Resources);
            TextBlock.SetForeground(wrapper,Brushes.White);
            TextBlock.SetFontFamily(wrapper,studio.FontFamily);
            TextBlock.SetFontSize(wrapper,studio.FontSize);
            void Draw(string name,int width)
            {
                wrapper.Width=width;
                wrapper.Measure(new Size(width,double.PositiveInfinity));
                wrapper.Arrange(new Rect(0,0,width,wrapper.DesiredSize.Height));
                wrapper.UpdateLayout();
                Snapshot(wrapper,name);
                Require(wrapper.ActualWidth==width&&wrapper.ActualHeight<600&&studio.PickProject.ActualWidth>=132&&!studio.IsVisible,"hidden card layout "+name);
            }
            Require(studio.ProjectList.Visibility==Visibility.Collapsed,"empty list hidden");
            Draw("empty",390);
            var list=studio.ProjectList;

            var options=new ProjectLibrary.Bookmark[]{
                new(Guid.NewGuid(),@"D:\Учёба\Электротехника",true),
                new(Guid.NewGuid(),@"D:\Архив\Материалы к защите",false),
                new(Guid.NewGuid(),@"D:\Разработка\Игра",true)};
            studio.DisplayBookmarks(options,options[0].Id);

            studio.ProjectStatus.Text="Готово · 42 файла";
            list.IsEnabled=studio.ScanProject.IsEnabled=studio.ForgetProject.IsEnabled=studio.PauseProject.IsEnabled=true;
            studio.PauseProject.Content="Отключить";
            Draw("projects",416);
            Draw("compact",348);
            Require(list.ItemContainerGenerator.ContainerFromIndex(2) is ListBoxItem {ActualHeight:>30},"project rows visible");
            Require(new System.Windows.Interop.WindowInteropHelper(studio).Handle==0,"no desktop window created");
        }
        finally{studio.ClosingNow=true;studio.Close();a.Project.Dispose();a.Media.Dispose();p.Close();}
        return Task.CompletedTask;
    }
}
