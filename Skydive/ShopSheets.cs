using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;

namespace Skydive;

internal sealed class Destination
{
    internal static readonly (string Key,string Label,int Max)[] Fields=[
        ("name","Имя и фамилия",96),("phone","Телефон",22),("email","Электронная почта",128),
        ("city","Город",72),("street","Улица",100),("house","Дом, корпус",28),("apt","Квартира",16),
        ("entry","Подъезд",9),("floor","Этаж",6),("zip","Индекс",12)];
    const string FileName="delivery.sky";
    internal static Dictionary<string,string> Read()
    {
        if(!File.Exists(Paths.Data(FileName)))return [];
        try{return JsonSerializer.Deserialize<Dictionary<string,string>>(ProtectedData.Unprotect(File.ReadAllBytes(Paths.Data(FileName)),null,DataProtectionScope.CurrentUser))??[];}
        catch(Exception ex) when(ex is IOException or CryptographicException or JsonException){return [];}
    }
    internal static void Save(Dictionary<string,string> values)
    {
        var filtered=Fields.Where(f=>!string.IsNullOrWhiteSpace(values.GetValueOrDefault(f.Key))).ToDictionary(f=>f.Key,f=>values[f.Key].Trim()[..Math.Min(values[f.Key].Trim().Length,f.Max)]);
        if(filtered.Count==0){File.Delete(Paths.Data(FileName));return;}
        Paths.SaveBytes(FileName,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(filtered),null,DataProtectionScope.CurrentUser));
    }
    internal static Dictionary<string,string> ForForm()
    {
        var d=Read();
        string[] name=d.GetValueOrDefault("name","").Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(name.Length>0)d["first"]=name[0];
        if(name.Length>1)d["surname"]=name[^1];
        if(name.Length>2)d["middle"]=name[1];
        if(d.ContainsKey("street"))d["address"]=string.Join(", ",new[]{"city","street","house"}.Where(d.ContainsKey).Select(k=>d[k]));
        return d;
    }
}

internal sealed class GlassSheet:Window
{
    readonly StackPanel main=new();
    readonly LiquidGlass glass;
    static SolidColorBrush Ink(string hex)=>new((Color)ColorConverter.ConvertFromString("#"+hex));
    internal GlassSheet(string title,string description,bool live,Window? owner=null)
    {
        Motion.Attach(this);
        Title="Skydive · "+title;
        Width=446;MaxWidth=SystemParameters.WorkArea.Width-12;MaxHeight=SystemParameters.WorkArea.Height-20;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;SizeToContent=SizeToContent.Height;
        FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=14;Foreground=Brushes.White;
        if(owner is {IsVisible:true}){Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;}else WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var grid=new Grid();
        glass=new LiquidGlass{Corner=29,ActiveGlass=live};
        grid.Children.Add(glass);
        var b=new Border{CornerRadius=new CornerRadius(29),Background=new LinearGradientBrush(Ink("42203149").Color,Ink("760C172C").Color,72),BorderThickness=new Thickness(1),BorderBrush=Ink("73CEEEFF"),Padding=new Thickness(24,18,24,21)};
        var scr=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=main};
        b.Child=scr;grid.Children.Add(b);Content=grid;
        var head=new DockPanel{Margin=new Thickness(0,0,0,4)};
        var close=Button("×",false);close.Width=34;close.FontSize=20;close.IsCancel=true;close.Click+=(_,_)=>Close();
        DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
        head.Children.Add(new TextBlock{Text="✦   SKYDIVE",Foreground=Ink("9CEAFB"),FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        head.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed&&e.OriginalSource is TextBlock)DragMove();};
        main.Children.Add(head);
        Text(title,23,"FFFFFF",FontWeights.SemiBold);Text(description,13,"C7D9EB",FontWeights.Normal);
        LocationChanged+=(_,_)=>glass.Schedule();
    }
    internal static Button Button(string text,bool primary)
    {
        var b=new Button{Content=text,Height=37,MinWidth=32,Padding=new Thickness(10,4,10,5),Background=primary?Paint.Mix(77,(0,"EDC7F8FF"),(.4,"DC86DCFF"),(1,"E8A6BFFF")):Paint.Mix(118,(0,"4BD1F6FF"),(.42,"1A9AB8D6"),(1,"2D9CA9EC")),Foreground=Ink(primary?"0B2442":"F2FAFF"),BorderBrush=Crystal.Rim(),BorderThickness=new Thickness(1),FontWeight=FontWeights.SemiBold,Cursor=Cursors.Hand};
        b.Template=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
        <Border x:Name="chrome" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" CornerRadius="18"
          Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1">
          <Grid><Border x:Name="glint" CornerRadius="17" IsHitTestVisible="False"><Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint=".1,1"><GradientStop Color="#43FFFFFF" Offset="0"/><GradientStop Color="#00FFFFFF" Offset=".45"/><GradientStop Color="#1070CDFF" Offset="1"/></LinearGradientBrush></Border.Background></Border><ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center" HorizontalAlignment="Center"/></Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="Tag" Value="Quiet"><Setter TargetName="glint" Property="Opacity" Value="0"/></Trigger>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="chrome" Property="Opacity" Value=".83"/><Setter TargetName="chrome" Property="BorderBrush" Value="White"/></Trigger>
          <Trigger Property="IsPressed" Value="True"><Setter TargetName="chrome" Property="Opacity" Value=".6"/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>
        """);
        return b;
    }
    internal TextBlock Text(string text,double size,string color,FontWeight weight)
    {
        var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,FontWeight=weight,Foreground=Ink(color),Margin=new Thickness(0,3,0,5)};
        main.Children.Add(t);return t;
    }
    internal void Buttons(params Button[] buttons)
    {
        var p=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(-3,13,-3,0)};
        foreach(var b in buttons){b.Margin=new Thickness(3,0,3,0);p.Children.Add(b);}
        main.Children.Add(p);
    }
    internal static bool Address(bool live,Window? owner=null)
    {
        var d=new GlassSheet("Доставка","Заполни только нужные поля. Адрес хранится в зашифрованном виде в твоём профиле Windows. Скай подставит его по твоей просьбе на сайте магазина.",live,owner);
        var source=Destination.Read();
        var boxes=new Dictionary<string,TextBox>();
        var grid=new Grid{Margin=new Thickness(0,7,0,3)};
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(134)});grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach(var (key,name,max) in Destination.Fields)
        {
            int row=grid.RowDefinitions.Count;grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(36)});
            var label=new TextBlock{Text=name,FontSize=13,VerticalAlignment=VerticalAlignment.Center};
            var input=new TextBox{MaxLength=max,Text=source.GetValueOrDefault(key,""),Padding=new Thickness(8,3,6,3),VerticalContentAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Brushes.White,CaretBrush=Brushes.White,SelectionBrush=Ink("469AD9")};
            System.Windows.Automation.AutomationProperties.SetName(input,name);boxes[key]=input;
            var border=new Border{CornerRadius=new CornerRadius(11),Background=Ink("27051024"),BorderBrush=Ink("43DEEDFF"),BorderThickness=new Thickness(1),Margin=new Thickness(1,2,1,2),Child=input};
            Grid.SetRow(label,row);Grid.SetRow(border,row);Grid.SetColumn(border,1);grid.Children.Add(label);grid.Children.Add(border);
        }
        d.main.Children.Add(grid);
        var clear=Button("Забыть адрес",false);var save=Button("Сохранить",true);
        var state=d.Text("Для оплаты всегда понадобится отдельное нажатие.",12,"A6CDE5",FontWeights.Normal);
        void Commit(Dictionary<string,string> record){try{Destination.Save(record);d.DialogResult=record.Count>0;}catch(Exception){state.Text="Не удалось сохранить адрес в профиле Windows.";}}
        clear.Click+=(_,_)=>Commit([]);save.Click+=(_,_)=>Commit(boxes.Where(p=>p.Value.Text.Trim()!="").ToDictionary(p=>p.Key,p=>p.Value.Text));
        d.Buttons(clear,save);return d.ShowDialog()==true;
    }
    internal static bool Payment(string merchant,ShopReply quote,bool live,Window owner,CancellationToken cancel)
    {
        if(quote.total<=0||quote.goods.Length==0||!owner.IsVisible)return false;
        var d=new GlassSheet("Разрешить оплату?",merchant,live,owner);
        d.Text(string.Join("\n",quote.goods.Take(5))+(quote.goods.Length>5?$"\nЕщё {quote.goods.Length-5} поз.":""),15,"FFFFFF",FontWeights.Medium);
        d.Text(SiteReview.Seller(quote),13,"CFDDF3",FontWeights.Normal);
        d.Text(quote.total.ToString("N2",CultureInfo.GetCultureInfo("ru-RU"))+" ₽",32,"A3EFF4",FontWeights.SemiBold);
        d.Text("Нажму «"+quote.action+"» один раз. Если сумма или состав заказа изменятся, остановлюсь.",13,"C7D9EB",FontWeights.Normal);
        var no=Button("Отмена",false);var pay=Button("Разрешить оплату",true);
        no.Click+=(_,_)=>d.DialogResult=false;pay.Click+=(_,_)=>d.DialogResult=true;
        d.Buttons(no,pay);
        using var reg=cancel.Register(()=>d.Dispatcher.InvokeAsync(()=>{if(d.IsVisible)d.Close();}));
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(90)};
        timer.Tick+=(_,_)=>d.Close();timer.Start();
        try{return d.ShowDialog()==true&&!cancel.IsCancellationRequested;}
        finally{timer.Stop();}
    }
}
