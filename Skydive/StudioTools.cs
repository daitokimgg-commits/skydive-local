using D=System.Drawing;
using System.Windows;
using System.Windows.Automation;
namespace Skydive;

internal sealed partial class Agent
{
    internal static readonly string[] PaintBrushes=["Кисть","Каллиграфическая кисть","Перьевая ручка","Распылитель","Кисть для масляных красок","Цветной карандаш","Маркер","Текстурный карандаш","Кисть для акварели"];
    internal static string ToolName(string phrase)
    {
        string k=phrase.ToLowerInvariant().Replace('ё','е');
        foreach(var (pat,id) in new (string,int)[]{("каллиграф|calligraph",1),("перьев|перо|fountain",2),("спре[йе]|распыл|аэрограф|баллон|airbrush",3),("масл|oil brush",4),("цветн.*карандаш|crayon",5),("маркер|фломастер|marker",6),("текстур|textured",7),("акварел|watercol",8),("кисточ|кисть|кисти|brush",0)})
            if(Regex.IsMatch(k,pat))return PaintBrushes[id];
        foreach(var (pat,label) in new (string,string)[]{("пипет|пипетк|взять цвет|пипетку|eyedropper","Палитра"),("колес.*цвет|цветов.*круг|палитр|спектр|изменить цвета","Изменить цвета"),("ластик|резинк|eraser","Ластик"),("карандаш|pencil","Карандаш"),("луп[уаы]|увеличител|magnif","Экранная лупа"),("заливк|вед[ёе]р|ведро|fill","Заливка"),("текст|надпис|[шщ]рифт|text","Текст"),("прямоугольн","Прямоугольник"),("овал|эллипс|круг","Овал"),("лини[яию]","Линия"),("выделен|выделить","Выбрать"),("поверн|поворот","Повернуть"),("отражен|переверн","Перевернуть"),("изменить размер|размер изображения","Изменить размер и наклонить")})
            if(Regex.IsMatch(k,pat))return label;
        return phrase.Trim();
    }
    static void CheckPaintPoint(Target w,Point p)
    {
        if(!w.Alive||Win.GetForegroundWindow()!=w.Hwnd||!w.Bounds.Contains(p)||Win.Pid(Win.WindowFromPoint(new Win.XY(p)))!=w.Pid||Win.Down(27)||Win.Down(2)||Win.Down(17)||Win.Down(18)||Win.Down(91))throw new OperationCanceledException();
    }
    async Task RealTap(Target w,Point p,string purpose,CancellationToken ct)
    {
        await YieldToUser(w,ct);
        CheckPaintPoint(w,p);if(Win.Down(1))throw new OperationCanceledException();
        var last=Win.Mouse;
        await pointer.MoveAsync(last,p,purpose,false,ct,null,prefs.ReducedMotion);
        if((Win.Mouse-last).Length>5)throw new OperationCanceledException();
        CheckPaintPoint(w,p);
        Win.SetCursorPos((int)Math.Round(p.X),(int)Math.Round(p.Y));await Task.Delay(54,ct);
        CheckPaintPoint(w,p);
        if((Win.Mouse-p).Length>3||Win.Down(1))throw new OperationCanceledException();
        Win.Send(new Win.Input{MouseFlags=2},new Win.Input{MouseFlags=4});
        await Task.Delay(123,ct);
    }
    internal static (double x,double y,double scale)? Spectrum(D.Bitmap img)
    {
        for(int y=2;y<img.Height-40;y+=2)for(int x=2;x<img.Width-108;x++){
            var red=img.GetPixel(x,y);
            if(red.R<207||red.G>85||red.B>90)continue;
            int edge=x;
            while(edge<img.Width){
                var p=img.GetPixel(edge,y);
                if(Math.Max(p.R,Math.Max(p.G,p.B))<185||p.GetSaturation()<.62f)break;
                edge++;
            }
            int width=edge-x;
            if(width>132&&width<660&&y+width<img.Height){
                var green=img.GetPixel(x+width/3,y);var blue=img.GetPixel(x+width*2/3,y);
                if(green.G>180&&green.R<90&&green.B<90&&blue.B>180&&blue.G<90&&blue.R<100){
                    while(y>0&&img.GetPixel(x+width/3,y-1).G>200)y--;
                    return(x,y,width/256d);
                }
            }
            x=Math.Max(x,edge);
        }
        return null;
    }
    internal async Task<bool> SetPaintColor(Target w,D.Color c,CancellationToken ct)
    {
        await Foreground(w,ct);
        if(Eyes==null)return false;
        var ui=await Visible(w,ct);
        var control=ui.FirstOrDefault(b=>Regex.IsMatch(b.Name,@"^(Изменить цвета|Изменение цветов|Edit colou?rs)$",RI));
        if(control==null)return false;
        await RealTap(w,control.Spot,"Палитра",ct);
        await Task.Delay(322,ct);
        var region=Rect.Intersect(w.Bounds,Eyes.Desktop);
        using var img=Eyes.Crop(region);
        var found=await Task.Run(()=>Spectrum(img),ct);
        if(found is not {} a)return false;
        Point P(double x,double y)=>new(region.Left+a.x+x*a.scale,region.Top+a.y+y*a.scale);
        var edit=P(427,16);
        await RealTap(w,edit,"HEX",ct);CheckPaintPoint(w,edit);
        Hotkey(w,17,65);
        var hex=$"{c.R:X2}{c.G:X2}{c.B:X2}";
        Win.Send(hex.SelectMany(ch=>new[]{new Win.Input{Type=1,Scan=ch,KeyFlags=4},new Win.Input{Type=1,Scan=ch,KeyFlags=6}}).ToArray());
        await Task.Delay(230,ct);
        CheckPaintPoint(w,edit);
        await Eyes.After(Eyes.Revision,ct,180);
        var sample=P(291,111);
        using var patch=Eyes.Crop(new Rect(sample.X-3,sample.Y-3,6,6));
        if(ColorPlot.Distance(patch.GetPixel(2,2),c)>1800){Hotkey(w,27);return false;}
        await RealTap(w,P(152,537),"Применяю",ct);
        await Task.Delay(298,ct);
        var primary=ui.FirstOrDefault(h=>h.Type==ControlType.RadioButton&&Regex.IsMatch(h.Name,@"^(?:цвет|color) 1\b",RI));
        if(primary==null)return false;
        using var result=Eyes.Crop(new Rect(primary.Spot.X-3,primary.Spot.Y-3,6,6));
        return ColorPlot.Distance(result.GetPixel(2,2),c)<2300;
    }
    internal async Task<bool> SelectTool(Target w,string tool,CancellationToken ct)
    {
        var ui=await Visible(w,ct);
        int index=Array.IndexOf(PaintBrushes,tool);
        if(index<0){
            var hit=ui.FirstOrDefault(h=>h.Name.Equals(tool,StringComparison.OrdinalIgnoreCase)&&!h.Risk&&h.Type!=ControlType.Text);
            if(hit==null)return false;
            await RealTap(w,hit.Spot,tool,ct);
            return true;
        }
        var brush=ui.FirstOrDefault(h=>h.Id=="BrushesSplitButton"||h.Name is "Кисти" or "Brushes");
        if(brush==null||Eyes==null)return false;
        await RealTap(w,new Point(brush.Spot.X,brush.Area.Bottom-5),"Кисти",ct);
        await Task.Delay(255,ct);
        double dpi=Math.Clamp(brush.Area.Height/72d,.8,2);
        var part=Rect.Intersect(new Rect(brush.Spot.X-42*dpi,brush.Area.Bottom,370*dpi,453*dpi),Eyes.Desktop);
        var labels=await Eyes.Labels(part,false,true).WaitAsync(TimeSpan.FromSeconds(4),ct);
        var rows=labels.Where(x=>x.At.Y>brush.Area.Bottom&&x.Bounds.Left<brush.Spot.X+56*dpi&&x.Text.Length>=3).OrderBy(l=>l.At.Y).ToList();
        string key=Catalog.Key(tool);
        var choose=rows.FirstOrDefault(t=>Catalog.Key(t.Text)==key);
        if(choose==null){
            var anchors=rows.Select(t=>(t,id:Array.FindIndex(PaintBrushes,n=>Catalog.Key(n)==Catalog.Key(t.Text)))).Where(z=>z.id>=0).ToArray();
            if(anchors.Length<3){CheckFront(w);Hotkey(w,27);return false;}
            var left=anchors[0];var right=anchors[^1];double pitch=(right.t.At.Y-left.t.At.Y)/(right.id-left.id);
            if(!double.IsFinite(pitch)||pitch<28||pitch>110){Hotkey(w,27);return false;}
            var y=left.t.At.Y+(index-left.id)*pitch;
            if(!part.Contains(new Point(left.t.At.X,y))){Hotkey(w,27);return false;}
            await RealTap(w,new Point(left.t.Bounds.Left+25,y),tool,ct);
        }else await RealTap(w,choose.At,tool,ct);
        await Task.Delay(152,ct);
        return true;
    }
    internal static D.Color? ParseColor(string line)
    {
        var rgb=Regex.Match(line,@"\b(?:rgb|ргб|эр джи би)\s*\(?\s*(\d{1,3})[ ,;]+(\d{1,3})[ ,;]+(\d{1,3})",RI);
        if(rgb.Success&&byte.TryParse(rgb.Groups[1].Value,out var r)&&byte.TryParse(rgb.Groups[2].Value,out var g)&&byte.TryParse(rgb.Groups[3].Value,out var b))return D.Color.FromArgb(r,g,b);
        var hex=Regex.Match(line,@"(?:#|\bhex\s*|\bцвет\s+)([0-9a-f]{6})\b",RI);
        if(hex.Success)return D.ColorTranslator.FromHtml("#"+hex.Groups[1].Value);
        foreach(var (n,x) in new (string,string)[]{("небесн|светло голуб","84D5FA"),("бирюз","27C5BB"),("персик","FFB788"),("лаванд","AE9DFA"),("изумруд","198565"),("фиолет","8141BA"),("оранж","FC852D"),("желт","FFDB39"),("красн","ED292D"),("розов","FA88AC"),("белы|белого","FFFFFF"),("черн","000000"),("зелен","28AC55"),("сини|синю","226BDF"),("голуб","43B7F6"),("серый|серого","818995"),("коричнев","835338")})
            if(Regex.IsMatch(line.ToLowerInvariant().Replace('ё','е'),n))return D.ColorTranslator.FromHtml("#"+x);
        return null;
    }
    async Task<string?> PaintCommand(string line,CancellationToken ct)
    {
        if(!Regex.IsMatch(line,@"^(?:(?:в|на) (?:п[еэ]йнт[еау]?|paint)[, ]+)?(?:переключи(?:сь)?|выбери|возьми|установи|поставь|поменяй|настрой|сделай цвет|открой палитру|измени цвет|включи)\b",RI))return null;
        var w=working;
        bool named=Regex.IsMatch(line,@"\b(?:п[еэ]йнт[еау]?|paint)\b",RI);
        if(named)w=Win.Windows().FirstOrDefault(t=>t.Exe.Equals("mspaint",StringComparison.OrdinalIgnoreCase));
        if(w==null||!w.Exe.Equals("mspaint",StringComparison.OrdinalIgnoreCase))return null;
        var tool=ToolName(line);var color=ParseColor(line);
        var slider=Regex.Match(line,@"\b(размер|толщин[ау]|прозрачность|непрозрачность|масштаб)\D{0,26}(\d{1,3})",RI);
        if(tool==line&&color==null&&!slider.Success&&!Regex.IsMatch(line,@"инструмент|фигуру",RI))return null;
        if(preview||guide)return "Paint · "+line;
        await Foreground(w,ct);
        if(slider.Success){
            var name=slider.Groups[1].Value.ToLowerInvariant();
            name=name.Contains("прозрач")?"Прозрачность":name=="масштаб"?"Масштаб":"Размер";
            var hit=(await Visible(w,ct)).FirstOrDefault(h=>h.Type==ControlType.Slider&&h.Name==name);
            if(hit==null)return "Сначала выбери кисть с доступной настройкой.";
            var requested=double.Parse(slider.Groups[2].Value,CultureInfo.InvariantCulture);
            await Travel(w,hit.Spot,false,ct);
            return await Ui(()=>{
                CheckFront(w);Controls.Validate(hit);
                if(!hit.Element.TryGetCurrentPattern(RangeValuePattern.Pattern,out var p))return "Ползунок недоступен.";
                var range=(RangeValuePattern)p;double factor=range.Current.Maximum<=1?.01:1;
                range.SetValue(Math.Clamp(requested*factor,range.Current.Minimum,range.Current.Maximum));
                return name+" · "+Math.Round(range.Current.Value/factor);
            },ct);
        }
        if(tool!=line&&!(tool=="Изменить цвета"&&color!=null)&&!await SelectTool(w,tool,ct))return "Не смог выбрать инструмент «"+tool+"».";
        if(color is {} c)return await SetPaintColor(w,c,ct)?$"Установил цвет #{c.R:X2}{c.G:X2}{c.B:X2} в Paint.":"Цвет не подтвердился, проверь палитру.";
        return "Выбрал в Paint · "+tool;
    }
}
