using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using static Skydive.Paint;
namespace Skydive;
internal sealed class ButtonOverlay:Window
{
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint h,int i,nint value);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint h,int i);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint order,int x,int y,int cx,int cy,int flags);
    internal readonly Target Target;
    internal readonly Rect BoundsAtStart;
    internal readonly Agent.SpotKey[] Choices;
    internal readonly long End=Environment.TickCount64+24000;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(240)};
    readonly Rect frame;
    internal ButtonOverlay(Target target,Rect frame,Agent.SpotKey[] choices){
        this.frame=frame;BoundsAtStart=target.Bounds;Target=target;Choices=choices;
        AllowsTransparency=true;WindowStyle=WindowStyle.None;Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;
        IsHitTestVisible=false;Focusable=false;Topmost=true;ResizeMode=ResizeMode.NoResize;Width=20;Height=20;Opacity=0;
        SourceInitialized+=(_,_)=>{
            nint h=new WindowInteropHelper(this).Handle;
            SetWindowLongPtrW(h,-20,GetWindowLongPtrW(h,-20)|0x08000000|0x80|0x20);
        };
        Loaded+=(_,_)=>{
            nint h=new WindowInteropHelper(this).Handle;
            SetWindowPos(h,-1,(int)frame.X,(int)frame.Y,(int)frame.Width,(int)frame.Height,0x10);Opacity=1;InvalidateVisual();
        };
        timer.Tick+=(_,_)=>{
            var h=Win.GetForegroundWindow();
            if(Environment.TickCount64>=End||!target.Alive||target.Bounds!=BoundsAtStart||h!=target.Hwnd&&Win.Pid(h)!=Environment.ProcessId)Close();
        };
        Closed+=(_,_)=>timer.Stop();timer.Start();
    }
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        if(ActualWidth<80||ActualHeight<80)return;
        var dpi=VisualTreeHelper.GetDpi(this);
        var face=new Typeface(new FontFamily("Segoe UI Variable,Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        var used=new List<Rect>();
        for(int i=0;i<Choices.Length;i++){
            var p=Choices[i].Point;
            double x=(p.X-frame.X)*ActualWidth/frame.Width,y=(p.Y-frame.Y)*ActualHeight/frame.Height;
            var text=new FormattedText((i+1).ToString(),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,12,Ink("FFF1FFFF"),dpi.PixelsPerDip);
            double width=Math.Max(23,text.Width+12);
            var marker=new Rect(Math.Clamp(x-width/2,1,ActualWidth-width-1),Math.Clamp(y-26,1,ActualHeight-24),width,21);
            for(int j=0;j<3&&used.Any(r=>r.IntersectsWith(marker));j++)marker.Y=Math.Clamp(y+4+j*22,1,ActualHeight-24);
            used.Add(marker);
            dc.DrawLine(Line("FFA6EAFF",1.3),new Point(x,y),Win.Center(marker));dc.DrawEllipse(Ink("FF71E1FF"),Line("FF193D65"),new Point(x,y),3,3);
            dc.DrawRoundedRectangle(Mix(70,(0,"FB256694"),(1,"FC142944")),Line("FF9DEAFC",1.2),marker,10,10);
            dc.DrawText(text,new Point(marker.X+(marker.Width-text.Width)/2,marker.Y+(marker.Height-text.Height)/2-.5));
        }
    }
}
internal sealed partial class Agent
{
    internal sealed record SpotKey(string Name,Point Point,Hit? Control=null);
    ButtonOverlay? badges;
    internal bool Badges=>badges?.IsVisible==true;
    internal void HideNumbers(){if(Badges)badges!.Close();badges=null;}
    internal static Point? Spatial(IEnumerable<SpotKey> points,string query,Rect frame)
    {
        string clean=Regex.Replace(query.Trim(' ','«','»','?','.',',').ToLowerInvariant().Replace('ё','е'),@"^(?:самую |самый |крайнюю |крайний |кнопк[уаие] |значок |значку |иконк[уае] )+","");
        var m=Regex.Match(clean,@"^(?:(?<dir>левую|правую|нижнюю|верхнюю|левый|правый|самую левую|самую правую|вторую|первую|третью|последнюю) (?:кнопку |иконку )?)?(?<what>.*?)(?: (?:котор[а-я]+ )?(?<loc>вверху справа|вверху слева|сверху слева|сверху справа|снизу справа|снизу слева|внизу слева|внизу справа|справа сверху|слева сверху|в правом верхнем углу|в левом верхнем углу|справа|слева|сверху|снизу|вверху|внизу|по центру))?$");
        if(!m.Success)return null;
        string what=m.Groups["what"].Value,dir=m.Groups["dir"].Value+" "+m.Groups["loc"].Value;
        var list=points.Where(k=>frame.Contains(k.Point)&&k.Name.Length>0).ToArray();
        if(Regex.Match(clean,@"^(?:(.+?) )?(справа от|слева от|над|под) (?:кнопки |кнопкой |строкой |строки |полем |поля )?(.+)$") is {Success:true} near){
            string refName=Regex.Replace(near.Groups[3].Value,@"^поиска$","поиск");
            var anchor=Equivalent(refName).Append(Catalog.Key(refName)).ToArray();
            var origin=list.Where(t=>anchor.Contains(Catalog.Key(t.Name))).ToArray();if(origin.Length!=1)return null;
            var basis=origin[0].Point;bool across=near.Groups[2].Value.EndsWith("от");
            int sign=near.Groups[2].Value is "справа от" or "под"?1:-1;
            var filter=Equivalent(near.Groups[1].Value);
            var nearby=list.Where(t=>t!=origin[0]&&(!near.Groups[1].Success||filter.Contains(Catalog.Key(t.Name))))
                .Select(t=>(t.Point,a:(across?t.Point.X-basis.X:t.Point.Y-basis.Y)*sign,b:Math.Abs(across?t.Point.Y-basis.Y:t.Point.X-basis.X)))
                .Where(t=>t.a>12&&t.a<400&&t.b<35).OrderBy(t=>t.a+t.b*2).ToArray();
            return nearby.Length==0?null:nearby[0].Point;
        }
        if(string.IsNullOrWhiteSpace(dir))return null;
        var aliases=Equivalent(what).Append(Catalog.Key(what)).ToArray();
        var pool=list.Where(t=>what.Length==0||aliases.Contains(Catalog.Key(t.Name.Split('(','[')[0]))).Select(t=>t.Point).Distinct().ToList();
        if(pool.Count==0)return null;
        if(Regex.IsMatch(dir,"первую|вторую|третью|последнюю")){
            var sorted=pool.OrderBy(t=>Math.Round((t.Y-frame.Top)/20)).ThenBy(t=>t.X).ToArray();
            var n=dir.Contains("вторую")?1:dir.Contains("третью")?2:dir.Contains("последнюю")?sorted.Length-1:0;
            return n<sorted.Length?sorted[n]:null;
        }
        double x=dir.Contains("прав")?1:dir.Contains("лев")?-1:0,y=Regex.IsMatch(dir,"низ|ниж")?1:dir.Contains("верх")?-1:0;
        double Distance(Point p)=>Math.Abs((p.X-frame.Left)/frame.Width-(x+1)*.5)*(x!=0||y==0?1:0)+Math.Abs((p.Y-frame.Top)/frame.Height-(y+1)*.5)*(y!=0||x==0?1:0);
        var choices=pool.OrderBy(Distance).ToArray();
        if(choices.Length>1&&Distance(choices[1])-Distance(choices[0])<.009)return null;
        return choices[0];
    }
    async Task<Hit?> SpatialHit(Target w,string description,CancellationToken ct){
        if(!Regex.IsMatch(description,"прав|лев|верх|низ|ниж|перву|втору|третью|последнюю|по центру|над |под ",RI))return null;
        await Foreground(w,ct);
        var visible=(await Visible(w,ct)).Where(h=>(IsButton(h)||h.IsEdit)&&Win.Exposed(w,h.Spot)&&!Controls.Secure(h.Label)).ToList();
        var found=Spatial(visible.Select(h=>new SpotKey(h.Label,h.Spot,h)),description,w.Bounds);
        return found==null?null:visible.FirstOrDefault(h=>h.Spot==found.Value);
    }
    async Task<string?> NumberButtons(string s,CancellationToken ct){
        bool request=Regex.IsMatch(s,@"^(?:покажи|показать|подсвети|отметь|пронумеруй|выдели|включи|где)(?: мне)? (?:номера |все |доступные |активные |видимые |интерактивные |цифры на |карту )*(?:кнопк\w*|элемент\w*|что можно нажать)(?: с номерами| на экране| в окне| здесь| цифрами| тут)*[.!?]?$",RI);
        if(!request&&!Badges)return null;
        if(request){
            if(preview)return "Подсветить кнопки с номерами";
            HideNumbers();
            var w=Window();await Foreground(w,ct);
            var area=Eyes==null?w.Bounds:Rect.Intersect(w.Bounds,Eyes.Desktop);
            if(area.Width<120||area.Height<80)return "Окно не видно.";
            var controls=(await Visible(w,ct)).Where(t=>(IsButton(t)||t.IsEdit||t.Type==System.Windows.Automation.ControlType.ListItem)&&t.Label.Length>0&&
                t.Area.Height<175&&t.Area.Width<area.Width*.90&&!Controls.Secure(t.Label)&&!Checkout.MayCharge(t,"")&&area.Contains(t.Spot)&&Win.Exposed(w,t.Spot))
                .Select(t=>new SpotKey(t.Label,t.Spot,t)).ToList();
            if(controls.Count<6&&Eyes!=null){
                foreach(var line in await Eyes.Labels(area,false).WaitAsync(TimeSpan.FromSeconds(5),ct)){
                    if(line.Text.Length is <2 or >36||!Win.Exposed(w,line.At)||Controls.Secure(line.Text)||Controls.Risky(line.Text)||controls.Any(t=>(t.Point-line.At).Length<21))continue;
                    controls.Add(new(line.Text,line.At));
                }
            }
            if(controls.Count==0)return "Не вижу подписанных элементов. Опиши значок или место.";
            var points=controls.OrderBy(t=>Math.Round(t.Point.Y/22)).ThenBy(t=>t.Point.X).DistinctBy(t=>((int)t.Point.X/14,(int)t.Point.Y/14)).Take(65).ToArray();
            CheckFront(w);badges=new ButtonOverlay(w,area,points);badges.Show();
            return $"Метки · {points.Length}. Скажи «нажми номер три». Esc уберёт метки.";
        }
        if(Regex.IsMatch(s,@"^(?:скрой|убери|выключи|закрой) (?:номера|метки|подсветку|кнопки)",RI)){HideNumbers();return "Убрал метки.";}
        var match=Regex.Match(s.Trim(),@"^(?:(нажми|жми|тыкни|кликни|выбери|покажи|подсвети) )?(?:(?:на|по|номер|номеру|кнопку|метку|цифру|под номером) )*(\d{1,2}|один|два|три|четыре|пять|шесть|семь|восемь|девять|десять|первую|вторую|третью)[.!?]?$",RI);
        var view=badges!;
        if(!match.Success){HideNumbers();return null;}
        string spoken=match.Groups[2].Value.ToLowerInvariant();
        if(!int.TryParse(spoken,out int n))n=spoken switch{"первую"=>1,"вторую"=>2,"третью"=>3,_=>Array.IndexOf("ноль один два три четыре пять шесть семь восемь девять десять".Split(),spoken)};
        if(n<1||n>view.Choices.Length)return "Метки с таким номером нет.";
        var pick=view.Choices[n-1];var target=view.Target;
        HideNumbers();
        if(Environment.TickCount64>view.End||!target.Alive||target.Bounds!=view.BoundsAtStart||working?.Hwnd!=target.Hwnd)return "Окно изменилось. Покажи кнопки заново.";
        if(preview)return pick.Name;
        await Foreground(target,ct);await Task.Delay(130,ct);
        if(!Win.Exposed(target,pick.Point))return "Кнопка перекрыта.";
        var h=pick.Control;
        if(h==null){
            if(Eyes==null||!(await Eyes.Labels(view.BoundsAtStart,false)).Any(l=>l.Text==pick.Name&&(l.At-pick.Point).Length<8))return "Надпись уже изменилась.";
            h=await Ui(()=>Controls.PointAt(target,pick.Point),ct);
        }
        await Ui(()=>{Controls.Validate(h);return true;},ct);
        bool show=guide||match.Groups[1].Value.StartsWith("по",StringComparison.OrdinalIgnoreCase);
        await Click(h,show,ct,true,pick.Name);return (show?"Вот":"Нажал")+" · "+pick.Name;
    }
}
