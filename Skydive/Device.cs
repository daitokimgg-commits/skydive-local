using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
namespace Skydive;

internal static partial class Device
{
    internal sealed record Command(string Kind,int Number=0,bool Relative=false,bool Query=false);
    static readonly Dictionary<string,int> spoken=new(){
        ["ноль"]=0,["один"]=1,["два"]=2,["три"]=3,["четыре"]=4,["пять"]=5,["шесть"]=6,["семь"]=7,["восемь"]=8,["девять"]=9,["десять"]=10,
        ["одиннадцать"]=11,["двенадцать"]=12,["тринадцать"]=13,["четырнадцать"]=14,["пятнадцать"]=15,["шестнадцать"]=16,
        ["семнадцать"]=17,["восемнадцать"]=18,["девятнадцать"]=19,["двадцать"]=20,["тридцать"]=30,["сорок"]=40,["пятьдесят"]=50,
        ["шестьдесят"]=60,["семьдесят"]=70,["восемьдесят"]=80,["девяносто"]=90,["сто"]=100
    };
    internal static string SpokenLevels=>string.Join("|",spoken.Keys);
internal static bool TryLevel(string s,out int result)
{
if(int.TryParse(s,out result))return true;
string[] words=s.ToLowerInvariant().Split(' ');
if(!spoken.TryGetValue(words[0],out result))return false;
if(words.Length==1)return true;
if(words.Length!=2||result is <20 or >90||result%10!=0||!spoken.TryGetValue(words[1],out int one)||one is <1 or >9)return false;
result+=one;
return true;
}
static int? Number(string s)
    {
        if(Regex.IsMatch(s,@"\b(?:наполовину|половин\w*|половину)\b"))return 50;
        if(Regex.IsMatch(s,@"\b(?:макс\w*|полную|всю|все сто)\b"))return 100;
        if(s.Contains("минимум"))return 0;
        var m=Regex.Match(s,@"(?<!\d)(\d{1,4})(?!\d)");if(m.Success)return int.Parse(m.Value);
        int? n=null;
        foreach(var word in Regex.Split(s,@"[^\p{L}]+"))
        {
            if(!spoken.TryGetValue(word,out var part))continue;
            if(n!=null&&n%10==0&&part<10)return n+part;
            n=part;
        }
        return n;
    }
    internal static Command? Parse(string input)
    {
        string s=Language.Strip(input).ToLowerInvariant().Replace('ё','е').Trim(' ','!','?','.',',');
        if(s.Length>155||Regex.IsMatch(s,@"\b(?:не|нет|если|когда|как|зачем|почему|объясни|напиши|набери|скажи ему|отправь|передай|сообщение|найди|нарисуй|запиши|загугли|расскажи|через|после|завтра|инструкци\w*)\b"))return null;
        bool Has(string r)=>Regex.IsMatch(s,@"\b(?:"+r+@")\b");
        s=Regex.Replace(s,@"\b(?:мне|мой|у меня|пожалуйста|давай|сейчас|прямо|свой|наконец|уже|просто|теперь|пж|плиз|пора)\b"," ");
        s=Regex.Replace(s,@"\s+"," ").Trim();
        const string pc=@"(?:комп(?:ьютер|ик|уктер)?|пк|ноут(?:бук)?|винду|windows|систему)";
        const string off=@"(?:выключи|выключить|выключай|выруби|вырубить|выключим|отключи|отключить|погаси|потуши|гаси|выключишь)";
        const string on=@"(?:включи|включай|включить|вруби|разбуди|зажги|активируй|верни|включишь|врубить)";
        const string display=@"(?:дисплей|монитор(?:ы)?|экран(?:ы)?)";
        if(Regex.IsMatch(s,@"^(?:"+off+" "+pc+"|"+pc+" "+off+@"|заверши работу(?: компьютера| винды| windows| системы| пк)?|отключи питание компьютера)$"))return new("shutdown");
        const string restart=@"(?:перезагрузи(?:ть)?|перезапусти(?:ть)?|перезагружай|перезагрузим|перезагрузи-ка)";
        if(Regex.IsMatch(s,"^(?:"+restart+" "+pc+"|"+pc+" "+restart+@"|перезагрузка (?:пк|компьютера|ноутбука|windows|системы))$"))return new("restart");
        if(Regex.IsMatch(s,@"^(?:(?:отправь|введи|погрузи|переведи|перевести|переключи|поставь|поставить|уведи|включи|уложи|отправить)(?: "+pc+@")? (?:в |на )?(?:спящий режим|режим сна|сон|спать)|усыпи "+pc+"|"+pc+@" (?:в спящий режим|спать|в сон)|спящий режим)$"))return new("sleep");
        if(Regex.IsMatch(s,"^(?:"+off+" "+display+"|"+display+" "+off+")$"))return new("off");
        if(Regex.IsMatch(s,"^(?:"+on+" "+display+"|"+display+" "+on+")$"))return new("on");
        if(Has(@"ютуб\w*|youtube|трек\w*|песн\w*|видео|музык\w*")&&!Has("звук|громкост\\w*"))return null;
        if(Has(@"замуть|замьюти|мут|мьют|заглуши|обеззвучь|без звука")||Has(@"звук\w*|громкост\w*")&&Has(off+@"|убери весь|убери звук"))return new("mute");
        if(Has(@"размуть|размьюти|убери мут|сними мут")||Has(@"звук\w*|громкост\w*")&&Has(on)&&Number(s)==null)return new("unmute");
        bool light=Has(@"яркост\w*|ярче|поярче|потемнее|темнее|потусклее|тусклее|поcветлее|посветлее|светлее|слишком ярко|слишком темно");
        bool audio=Has(@"громкост\w*|звук\w*|громче|погромче|тише|потише|прибавь звука|слишком громко|слишком тихо");
        if(!light&&!audio)return null;
        string kind=light?"brightness":"volume";
        bool less=Has(@"понизь|убав\w*|уменьш\w*|сниз\w*|пониз\w*|приглуши|сбавь|потише|тише|минус|темнее|потемнее|тусклее|потусклее|слишком (?:громко|ярко)|убери");
        bool more=Has(@"повысь|подними|добав\w*|прибав\w*|увелич\w*|повыс\w*|поддай|погромче|громче|плюс|ярче|поярче|светлее|посветлее|слишком (?:тихо|темно)");
        var number=Number(s);
        if(Has("какая|какой|сколько|текущая|проверь|покажи|какую")||number==null&&!less&&!more)return new(kind,Query:true);
        bool relative=(less||more)&&!Has("до|максимум|минимум|наполовину|половину");
        return new(kind,(relative&&less?-1:1)*(number??(Has(@"чуть|немного|чуток")?5:10)),relative);
    }
    internal static int TargetLevel(int old,Command cmd)=>Math.Clamp((cmd.Relative?old:0)+cmd.Number,0,100);
    internal static string Sound(Command c)
    {
        using var e=new MMDeviceEnumerator();using var dev=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        var volume=dev.AudioEndpointVolume;
        if(c.Kind=="mute"||c.Kind=="unmute")
        {
            volume.Mute=c.Kind=="mute";
            return volume.Mute?"Звук выключен.":"Звук включён.";
        }
        int current=(int)Math.Round(volume.MasterVolumeLevelScalar*100);
        if(!c.Query)
        {
            int target=TargetLevel(current,c);
            volume.MasterVolumeLevelScalar=target/100f;
            if(target>0&&volume.Mute)volume.Mute=false;
            current=(int)Math.Round(volume.MasterVolumeLevelScalar*100);
        }
        return $"Громкость {current}%."+(volume.Mute?" Сейчас звук выключен.":"");
    }
    [DllImport("kernel32.dll")]static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll")]static extern nint GetShellWindow();
    internal static string Display(bool on)
    {
        if(on)SetThreadExecutionState(2);
        nint hwnd=GetShellWindow();
        if(hwnd==0||Win.SendMessageTimeoutW(hwnd,0x112,0xF170,on?-1:2,2,2500,out _)==0)
            throw new InvalidOperationException("Windows не приняла запрос к дисплею.");
        return on?"Передал дисплею сигнал пробуждения.":"Передал дисплею команду отключения. Скажи «Скай, включи экран», чтобы вернуть изображение.";
    }
    [DllImport("user32.dll")]static extern nint MonitorFromPoint(Win.XY xy,uint flags);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Physical
    {
        internal nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string Description;
    }
    [DllImport("dxva2.dll")]static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor,out uint count);
    [DllImport("dxva2.dll")]static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor,uint count,[Out]Physical[] physical);
    [DllImport("dxva2.dll")]static extern bool DestroyPhysicalMonitors(uint count,[In]Physical[] physical);
    [DllImport("dxva2.dll")]static extern bool GetMonitorBrightness(nint h,out uint min,out uint current,out uint max);
    [DllImport("dxva2.dll")]static extern bool SetMonitorBrightness(nint h,uint value);
    static int? Hardware(Command c,Point at)
    {
        var monitor=MonitorFromPoint(new(at),2);
        if(GetNumberOfPhysicalMonitorsFromHMONITOR(monitor,out var count)&&count is >0 and <20)
        {
            Physical[] panels=new Physical[count];
            if(GetPhysicalMonitorsFromHMONITOR(monitor,count,panels))
            {
                try{
                    foreach(var panel in panels)
                    {
                        if(!GetMonitorBrightness(panel.Handle,out uint lo,out uint value,out uint hi)||hi<=lo)continue;
                        int old=(int)Math.Round(100.0*(value-lo)/(hi-lo));
                        if(c.Query)return old;
                        uint desired=lo+(uint)Math.Round((hi-lo)*TargetLevel(old,c)/100.0);
                        if(!SetMonitorBrightness(panel.Handle,desired))continue;
                        Thread.Sleep(125);
                        if(GetMonitorBrightness(panel.Handle,out lo,out value,out hi)&&hi>lo)return (int)Math.Round(100.0*(value-lo)/(hi-lo));
                        throw new InvalidOperationException("Монитор принял команду, но не вернул новую яркость.");
                    }
                }finally{DestroyPhysicalMonitors(count,panels);}
            }
        }
        if(Forms.Screen.AllScreens.Length>1&&!Forms.Screen.FromPoint(new((int)at.X,(int)at.Y)).Primary)return null;
        try{
            dynamic locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!;
            dynamic wmi=locator.ConnectServer(".",@"root\WMI");
            foreach(dynamic info in wmi.ExecQuery("SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE"))
            {
                int old=Convert.ToInt32(info.CurrentBrightness);
                if(c.Query)return old;
                byte level=(byte)TargetLevel(old,c);
                foreach(dynamic panel in wmi.ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                {
                    if(panel.InstanceName!=info.InstanceName)continue;
                    panel.WmiSetBrightness(0,level);
                    Thread.Sleep(140);
                    foreach(dynamic after in wmi.ExecQuery("SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE"))
                        if(after.InstanceName==info.InstanceName)return Convert.ToInt32(after.CurrentBrightness);
                }
            }
        }catch(Exception e)when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentNullException){}
        return null;
    }
    static readonly Dictionary<string,(Window Layer,int Level)> dim=[];
    internal static async Task<string> Brightness(Command c,Point at,CancellationToken ct)
    {
        var screen=Forms.Screen.FromPoint(new((int)at.X,(int)at.Y));var id=screen.DeviceName;
        if(!dim.ContainsKey(id)&&await Task.Run(()=>Hardware(c,at),ct) is int measured)return $"Яркость монитора {measured}%.";
        ct.ThrowIfCancellationRequested();
        int old=dim.TryGetValue(id,out var pair)?pair.Level:100;
        if(c.Query)return $"Монитор не сообщает яркость. Программный уровень {old}%.";
        int target=TargetLevel(old,c);
        if(target>=100){if(dim.Remove(id,out var stale))stale.Layer.Close();}
        else
        {
            var window=pair.Layer;
            if(window==null)
            {
                window=new Window{ShowInTaskbar=false,AllowsTransparency=true,ShowActivated=false,Topmost=true,WindowStyle=WindowStyle.None,IsHitTestVisible=false,
                    ResizeMode=ResizeMode.NoResize,Background=System.Windows.Media.Brushes.Black,Opacity=0,Width=1,Height=1};
                window.SourceInitialized+=(_,_)=>{
                    var h=new WindowInteropHelper(window).Handle;
                    SetWindowLongPtrW(h,-20,GetWindowLongPtrW(h,-20)|0x08000000|0x80|0x20);
                };
                window.Show();var rect=screen.Bounds;
                SetWindowPos(new WindowInteropHelper(window).Handle,-1,rect.Left,rect.Top,rect.Width,rect.Height,16);
            }
            window.Opacity=.87*(100-target)/100d;dim[id]=(window,target);
        }
        return $"Программная яркость {target}%. Аппаратная регулировка недоступна.";
    }
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint h,int i,nint value);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint h,int i);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint order,int x,int y,int width,int height,uint flags);
    // Keep the countdown in Sky. Windows implies /f for a positive shutdown timeout.
    internal static ProcessStartInfo PowerCommand(string kind)
    {
        string action=kind switch{"restart"=>"/r","shutdown"=>"/s",_=>throw new ArgumentOutOfRangeException(nameof(kind))};
        return new(Path.Combine(Environment.SystemDirectory,"shutdown.exe")){
            UseShellExecute=false,CreateNoWindow=true,ArgumentList={action,"/t","0"}
        };
    }
    internal static async Task<string> Power(string kind,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(kind=="sleep")
            return await Task.Run(()=>Forms.Application.SetSuspendState(Forms.PowerState.Suspend,false,false),ct)?"Возобновил работу после сна.":"Windows не смогла перейти в сон.";
        using var proc=Process.Start(PowerCommand(kind))
            ??throw new InvalidOperationException("Windows не приняла команду питания.");
        await proc.WaitForExitAsync(ct);
        return proc.ExitCode switch {
            0=>kind=="restart"?"Windows начала перезагрузку.":"Windows начала завершение работы.",
            5 or 1314=>"Политика Windows не разрешает этой учётной записи выключение или перезагрузку.",
            1190=>"В Windows уже запланировано выключение.",
            _=>"Windows отклонила команду питания, код "+proc.ExitCode+"."
        };
    }
}
internal sealed partial class Agent
{
    async Task<string> DeviceTask(Device.Command c,CancellationToken ct)
    {
        if(preview||guide)return c.Kind switch{"off"=>"Выключить экран.","on"=>"Включить экран.","sleep"=>"Перевести ПК в спящий режим.","shutdown"=>"Завершить работу ПК.","restart"=>"Перезагрузить ПК.","mute"=>"Выключить звук.","unmute"=>"Включить звук.",_=>(c.Kind=="volume"?"Громкость":"Яркость")+(c.Query?" · узнать уровень":$" {(c.Relative?"изменить на":"установить")} {c.Number}%.")};
        if(!prefs.AllowAudioCommands&&c.Kind is "volume" or "mute" or "unmute")return "Управление звуком отключено.";
        if(c.Kind is "shutdown" or "restart" or "sleep")
        {
            string operation=c.Kind switch{"sleep"=>"Сон","restart"=>"Перезагрузка ПК",_=>"Выключение ПК"};
            for(int i=8;i>0;i--)
            {
                Progress($"Esc · {i} с · {operation}");await Task.Delay(1000,ct);
            }
            return await Device.Power(c.Kind,ct);
        }
        if(c.Kind=="brightness")return await Device.Brightness(c,Win.Mouse,ct);
        if(c.Kind is "off" or "on")return await Task.Run(()=>Device.Display(c.Kind=="on"),ct);
        return await Task.Run(()=>Device.Sound(c),ct);
    }
}
