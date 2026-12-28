using System.Net.Http;
using System.IO.Compression;
using System.Xml.Linq;
namespace Skydive;

internal sealed record OfficeLook(string Font="Aptos",string Ink="132843",string Accent="157A78",string Paper="EEF6F5",string Caption="")
{
    internal static OfficeLook FromSample(string file)
    {
        if(!new[]{".docx",".pptx",".xlsx"}.Contains(Path.GetExtension(file).ToLowerInvariant()))throw new InvalidDataException("Выбери DOCX, PPTX или XLSX.");
        using var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        XDocument? Xml(string name){
            var entry=zip.Entries.FirstOrDefault(e=>e.FullName.EndsWith(name,StringComparison.OrdinalIgnoreCase));
            if(entry==null||entry.Length>4000000)return null;
            using var s=entry.Open();
            using var rd=System.Xml.XmlReader.Create(s,new(){DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000});
            return XDocument.Load(rd);
        }
        var theme=Xml("/theme/theme1.xml");
        string? Font(XElement? el,string attr)=>el?.Attributes().FirstOrDefault(x=>x.Name.LocalName==attr)?.Value;
        string? Theme(string key)=>theme?.Descendants().FirstOrDefault(e=>e.Name.LocalName==key)?.Elements().FirstOrDefault()?.Attribute("val")?.Value;
        string ColorCode(string? s,string fallback)=>s!=null&&Regex.IsMatch(s,"^[0-9a-fA-F]{6}$")?s:fallback;
        var styles=Xml("/styles.xml");
        var face=Font(styles?.Descendants().FirstOrDefault(e=>e.Name.LocalName=="rFonts"),"ascii")??styles?.Descendants().FirstOrDefault(e=>e.Name.LocalName=="name")?.Attribute("val")?.Value??theme?.Descendants().FirstOrDefault(e=>e.Name.LocalName=="minorFont")?.Elements().FirstOrDefault()?.Attribute("typeface")?.Value;
        string? primary=styles?.Descendants().Where(x=>x.Name.LocalName=="color").Select(x=>Font(x,"val")).FirstOrDefault(x=>x!=null&&x!="000000"&&x!="FFFFFF"&&x!="auto");
        if(theme==null&&styles==null)throw new InvalidDataException("Файл не содержит доступного оформления.");
        return new(face is {Length:>0 and <50}?face:"Aptos",ColorCode(Theme("dk2"),"162B40"),ColorCode(primary,ColorCode(Theme("accent1"),"167565")),ColorCode(Theme("lt2"),"EEF4F6"),Path.GetFileName(file));
    }
}
internal sealed record OfficeBlock(string Title,string Body,string Notes="");
internal sealed record OfficePlan(string Kind,string Title,string Genre,OfficeBlock[] Pages,Net.Result[] Sources,OfficeLook Look,
    string Photo="",string PhotoSource="",string[]? Headers=null,string[][]? Rows=null,string Formula="",int Metric=0,bool Chart=false,OfficePicture? Second=null,OfficeGrid? Compare=null,bool Motion=true,bool Pdf=false);
internal sealed record OfficePicture(string File,string Origin);
internal sealed record OfficeGrid(string[] Head,string[][] Body);
internal static partial class Net
{
    internal static async Task<(Result[] Sources,string Image,string Origin)> Study(string topic,string dir,bool photo,CancellationToken ct)
    {
        Result[] links=[];
        if(Agent.PrivateQuery(topic)||topic.Length is <2 or >100||topic.Contains('@')||topic.Contains('\\'))return (links,"","");
        try{
            links=await Reference(topic,ct);
            // Homonyms and disambiguation pages are not corroborating sources.
            links=links.Where(x=>!x.Title.Contains("(значения)",StringComparison.OrdinalIgnoreCase)).Take(1).ToArray();
            if(links.Length==0)return (links,"","");
            try{
                var lookup="https://ru.wikipedia.org/w/api.php?action=query&prop=extracts&explaintext=1&exchars=3500&titles="+Uri.EscapeDataString(links[0].Title)+"&format=json&formatversion=2";
                using var details=JsonDocument.Parse(await Read(lookup,ct,180000));
                var raw=details.RootElement.GetProperty("query").GetProperty("pages")[0].GetProperty("extract").GetString();
                if(raw?.Length>links[0].Text.Length)links[0]=links[0] with{Text=raw};
            }catch(Exception)when(!ct.IsCancellationRequested){}
            if(!photo)return (links,"","");
            using var doc=JsonDocument.Parse(await Read("https://ru.wikipedia.org/api/rest_v1/page/summary/"+Uri.EscapeDataString(links[0].Title.Replace(" ","_")),ct,200000));
            string? url=doc.RootElement.GetProperty("thumbnail").GetProperty("source").GetString();
            if(url==null)return (links,"","");
            var shot=await DownloadIllustration(url,dir,1,links[0].Link,ct);
            if(shot!=null)return (links,shot.File,shot.Origin);
        }catch(Exception e)when(!ct.IsCancellationRequested){Paths.Log("study",e);}
        return (links,"","");
    }
    static async Task<OfficePicture?> DownloadIllustration(string url,string folder,int index,string fallback,CancellationToken ct)
    {
        if(url.StartsWith("//"))url="https:"+url;
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Host is not ("upload.wikimedia.org" or "thumb.wikimedia.org")||uri.Segments.Length<5||!uri.IsDefaultPort)return null;
        string original=uri.GetLeftPart(UriPartial.Path);
        string bigger=Regex.Replace(original,@"/\d+px-","/960px-");
        foreach(string variant in (index==1?new[]{bigger,original}:new[]{original}).Distinct()){
            try{
                using var query=new HttpRequestMessage(HttpMethod.Get,variant);
                query.Headers.UserAgent.ParseAdd("SkydiveLocal/3.1 (Windows desktop assistant, interactive search)");
                using var r=await client.SendAsync(query,HttpCompletionOption.ResponseHeadersRead,ct);
                if(r.Content.Headers.ContentType?.MediaType is not ("image/jpeg" or "image/png")||!r.IsSuccessStatusCode||r.RequestMessage?.RequestUri?.Host is not ("upload.wikimedia.org" or "thumb.wikimedia.org")||r.Content.Headers.ContentLength>3000000)continue;
                await r.Content.LoadIntoBufferAsync(3000000).WaitAsync(ct);
                byte[] data=await r.Content.ReadAsByteArrayAsync(ct);
                string ext=data is [255,216,255,..]?".jpg":data is [137,80,78,71,..]?".png":"";
                if(ext=="")continue;
                var dest=Path.Combine(folder,"Иллюстрация "+index+ext);
                await File.WriteAllBytesAsync(dest,data,ct);
                string origin=uri.AbsolutePath.Contains("/commons/")?"https://commons.wikimedia.org/wiki/File:"+uri.Segments[^2].TrimEnd('/'):fallback;
                return new(dest,origin);
            }catch(Exception)when(!ct.IsCancellationRequested){}
        }
        return null;
    }
    internal static async Task<OfficePicture?> OtherPicture(Result item,string dir,string first,CancellationToken ct)
    {
        try{
            using var media=JsonDocument.Parse(await Read("https://ru.wikipedia.org/api/rest_v1/page/media-list/"+Uri.EscapeDataString(item.Title.Replace(" ","_")),ct,500000));
            foreach(var x in media.RootElement.GetProperty("items").EnumerateArray().Take(15)){
                if(!x.TryGetProperty("srcset",out var options)||options.GetArrayLength()==0)continue;
                string url=options[0].GetProperty("src").GetString()??"";
                if(!Regex.IsMatch(url,@"\.jpe?g(?:\?|$)",Language.I)||!url.Contains("/commons/")||first.EndsWith(url.Split('/')[^2],StringComparison.OrdinalIgnoreCase))continue;
                if(await DownloadIllustration(url,dir,2,item.Link,ct) is {} picture)return picture;
            }
        }catch(Exception e)when(!ct.IsCancellationRequested){Paths.Log("other-picture",e);}
        return null;
    }
}
internal sealed partial class Agent
{
    internal static string OfficeKind(string line,LanguageNet.Decision d)
    {
        if(Regex.IsMatch(line,@"^(?:как\b|расскажи|покажи|открой|запусти|не |если |объясни|нажми|отправь|напиши .{1,35} (?:в (?:тг|дс|телеграм)|сообщени))|(?:^| )не (?:делай|создавай|пиши|составляй|оформляй)|\b(?:текстовый документ|в блокнот|сообщение|найди файл|перемести|скопируй файл|удали|открой файл|кнопку)\b",RI))return "";
        bool doIt=Regex.IsMatch(line,@"^(?:запакуй|состав|созда|создавать|сдел|пиши|напиш|напис|подготов|наброс|оформ|собер|нуж|заполни|забей|построй|рассчитай|накид|сгенер|запил|хочу|можно|мне |таблиц|презент|реферат|доклад|отч[её]т|эссе|курсов|документ|слайды|в (?:ворд|эксел))",RI)
            ||d.Score>.76&&d.Kind is "slides" or "word" or "excel";
        if(!doIt)return "";
        if(Regex.IsMatch(line,@"\b(?:презентац|презу\b|презенташ|слайд|п[аоэ]у?[вэу]?е?р ?по[йи]нт|пауэрпо[йи]нт|power ?point|pptx)",RI))return "slides";
        if(Regex.IsMatch(line,@"\b(?:excel|[эеи]кс[эе]л|иксель|xlsx)",RI))return "excel";
        if(Regex.IsMatch(line,@"\b(?:доклад|отч[её]т|эссе|сочинени|курсов|реферат|ворд|word\b|docx|документ|статью)",RI))return "word";
        if(Regex.IsMatch(line,@"\bтаблиц[уаые]?\b",RI))return "excel";
        return "";
    }
    internal static string OfficeTitle(string line)
    {
        string s=Regex.Replace(CleanBrief(line),@"(?i)\b(?:(?:с |и |без )(?:фото(?:графи\w*)?|картинк\w*|изображени\w*|иллюстраци\w*|диаграмм\w*|график\w*|таблиц\w*|переход\w*)|по образцу|в стиле (?:образца|примера)|в (?:ворде?|[эи]кселе?|word|excel|power ?point)|(?:из |на )?(?:\d+|три|четыре|пять|шесть|семь|восемь|девять|десять) слайд\w*)\b"," ").Trim();
        var m=Regex.Match(s,@"(?:^|\s)(?:на тему|по теме|про|о|об)\s+(.+)$",RI);
        if(m.Success)s=m.Groups[1].Value;
        else s=Regex.Replace(s,@"^(?:(?:запакуй|накидай|состав\w*|напиш\w*|написать|нуж\w*|мне|научн\w*|красив\w*|разв[её]рнут\w*|подробн\w*|подготов\w*|сдел\w*|созда\w*|собери|оформи|для меня|небольш\w*|пожалуйста|доклад\w*|эссе|статью|през\w*|реферат\w*|документ\w*|отч[её]т\w*|слайд\w*|курсов\w*|работ[уы]|на тему|по теме|про|о|об|по|таблиц\w*|в ворде|в word)(?:[ :,\-]+|$))+","",RI);
        s=Regex.Replace(s,@"\s+"," ").Trim(' ','.',':',',','«','»','"','?');
        return s==""?"":char.ToUpperInvariant(s[0])+s[1..Math.Min(120,s.Length)];
    }
    internal static int CountSlides(string s)=>Extent(s,true);
    async Task<string?> OfficeCommand(string line,LanguageNet.Decision d,CancellationToken ct)
    {
        string kind=OfficeKind(line,d);
        if(kind=="")return null;
        string app=kind=="slides"?"PowerPoint":kind=="excel"?"Excel":"Word";
        if(preview||guide)return "Создать новый файл в "+app+". Оригиналы останутся без изменений.";
        if(Regex.IsMatch(line,@"(?:в текущ|в открыт|этот файл|существующ|этом документ|к этому|измени файл)",RI))return "Для этой команды я умею создать отдельный файл. Для правки выделенного текста скажи «перепиши текст».";
        if(kind!="excel"&&OfficeTitle(line)=="")return AskNext("На какую тему подготовить "+app+"?",async (subject,token)=>await OfficeCommand(line+" на тему "+subject,d,token)??"Не понял тему.");
        if(kind!="excel"){
            bool deck=kind=="slides";
            int size=Extent(line,deck);
            if(size<(deck?2:1)||size>(deck?30:20))return AskExtent(kind,line,d);
        }
        var answer=await MakeOffice(kind,line,ct);
        ct.ThrowIfCancellationRequested();
        try{Process.Start(new ProcessStartInfo(answer.File){UseShellExecute=true});}
        catch{return "Файл сохранён. Не удалось открыть его автоматически.\n"+answer.File;}
        return "Открыл "+app+". "+answer.Note+"\n"+answer.File;
    }
    internal async Task<(string File,string Note)> MakeOffice(string kind,string line,CancellationToken ct,bool proof=false)
    {
        string folder=NewFolder();
        string title=Editorial.Punctuation(OfficeTitle(line));
        bool show=kind=="slides",sheet=kind=="excel";
        bool image=!sheet&&!NoPictures(line)&&(Regex.IsMatch(line,@"\b(?:фото|картинк|иллюстрац|изображен)",RI)||!Regex.IsMatch(line,@"\b(?:мо[йи]|личн|наш[еауи]?|внутренн|проект|данны|резюме|клиент|сотрудник|отч[её]т|компани|собеседован|бизнес|маркетинг|продаж|секрет|конфиденц|план\b)",RI)&&line.Length<160)&&!Regex.IsMatch(line,@"без (?:фото|картинк|иллюстр|изображ|интернет|поиска)|офлайн",RI);
        int slides=CountSlides(line);
        int pages=Extent(line,false);
        if(show&&slides is <2 or >30)throw new InvalidOperationException("Укажи от 2 до 30 слайдов.");
        if(!sheet&&!show&&pages is <1 or >20)throw new InvalidOperationException("Укажи от 1 до 20 страниц.");
        string genre=Regex.Match(line,@"доклад|реферат|эссе|курсов\w*|отч[её]т|статью|сочинение",RI).Value.ToLowerInvariant() switch{"доклад"=>"Доклад","эссе"=>"Эссе","реферат"=>"Реферат","сочинение"=>"Сочинение","статью"=>"Статья","отчет" or "отчёт"=>"Отчёт",var g when g.StartsWith("курсов")=>"Курсовая работа",_=>"Документ"};
        var look=prefs.SampleLook??(sheet?new():new OfficeLook("Segoe UI","11283F","006D71","E2F3F0"));
        if(Academic(line))look=new("Times New Roman","000000",show?"264661":"000000","ECEFF3");
        State(Mood.Work,"Готовлю "+(sheet?"таблицу":show?"слайды":"текст"));
        OfficePlan plan;
        if(sheet)plan=await SheetPlan(line,look,ct);
        else{
            OfficePicture? second=null;
            bool external=!Regex.IsMatch(line,@"без (?:интернета|сети|поиска)|офлайн|не ищи в интернете",RI)&&(image||Regex.IsMatch(line,@"\b(?:источник|интернет|ссылк|википеди|реферат|курсовая)",RI));
            var (refs,photo,origin)=external?await Net.Study(title,folder,image,ct):(Array.Empty<Net.Result>(),"","");
            if(image&&show&&refs.Length==1&&slides>=4)second=await Net.OtherPicture(refs[0],folder,origin,ct);
            int count=show?slides-1:pages;
            string evidence=string.Join("\n",refs.Select(r=>r.Title+" — "+r.Text[..Math.Min(2550,r.Text.Length)]));
            bool visuals=!NoPictures(line);
            var blocks=await ComposeSections(title,show?"Презентация":genre,line,count,show,look.Font=="Times New Roman",visuals,evidence,ct);
            if(visuals&&photo=="")photo=TopicDiagram.Render(title,blocks,look,folder,show);
            OfficeGrid? table=null;
            bool explicitGrid=Regex.IsMatch(line,"таблиц|в табличн",RI);
            if(show&&(explicitGrid||slides>=5&&Regex.IsMatch(line,@"сравн|отлич|разниц|показател|статистик|виды|тип[ыа]|(?:^| )против |характеристик|этапы|фактор",RI))&&!Regex.IsMatch(line,"без таблиц",RI))
                table=await Comparison(title,blocks,ct);
            plan=new(kind,title,genre,blocks.ToArray(),refs,look,photo,origin,Second:second,Compare:table,Pdf:Regex.IsMatch(line,@"\bpdf\b",RI),Motion:!prefs.ReducedMotion&&!Regex.IsMatch(line,"без (?:анимац|переход)",RI));
        }
        State(Mood.Work,"Оформляю файл");
        string file=await Win.Sta(()=>OfficeWriter.Save(plan,folder,proof,ct));
        string summary=sheet?"Данные и формулы можно менять.":(show?$"Слайдов с титульным — {slides}. Есть заметки докладчика.":$"Страниц — {pages}.")+
            (plan.Sources.Length>0?" Источники в конце.":"")+(plan.Photo!=""&&plan.PhotoSource==""?" Добавил схему по теме.":"")+
            (plan.Pdf?" PDF сохранён рядом.":"");
        return (file,summary);
    }
}
