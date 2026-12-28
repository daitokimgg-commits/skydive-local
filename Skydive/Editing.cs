using System.Text.Json.Serialization;
namespace Skydive;

internal sealed record Cuts(double Start=0,double End=0,double SkipEnd=0,double Duration=0,double Speed=1,double Brightness=0,double Contrast=1,double Saturation=1,int Rotate=0,int Width=0,int Height=0,string Aspect="",string Caption="",bool Mirror=false,bool Mute=false,bool Gray=false,bool Sharpen=false,double Blur=0,double Fade=0,double Sound=1,bool Reverse=false);

internal static class Editing
{
    internal static bool Still(string file)=>Regex.IsMatch(file,@"\.(?:jpg|jpeg|webp|bmp|png|tiff?)$",Language.I);
    internal static bool Audio(string file)=>Regex.IsMatch(file,@"\.(?:wav|flac|mp3|m4a|ogg|aac)$",Language.I);
    internal static bool Supported(string file)=>Still(file)||Audio(file)||Regex.IsMatch(file,@"\.(?:mp4|mov|avi|mkv|wmv|webm|m4v)$",Language.I);
    static string N(double d)=>d.ToString("0.####",CultureInfo.InvariantCulture);
    internal static async Task<string> Make(string[] files,Cuts plan,string folder,CancellationToken ct)
    {
        if(files.Length==0||files.Length>15||files.Any(s=>!File.Exists(s)||!Supported(s)||!Regex.IsMatch(s,@"^[a-zA-Z]:[\\/]")))throw new InvalidOperationException("Выбери от одного до пятнадцати локальных медиафайлов.");
        string? music=files.FirstOrDefault(Audio);
        string[] inputs=files.Where(f=>!Audio(f)).ToArray();
        if(inputs.Length==0)throw new InvalidOperationException("Добавь фотографию или видео.");
        bool photo=inputs.Length==1&&Still(inputs[0])&&music==null&&plan.Duration<=0;
        var source=await MediaTools.Probe(inputs[0],ct);
        double speed=Math.Clamp(plan.Speed,.25,4);
        int width=plan.Width,height=plan.Height;
        bool rotate=plan.Rotate%180!=0;
        if(inputs.Length>1&&width<=0&&height<=0){
            width=Math.Min(1920,rotate?source.Height:source.Width);
            height=(int)Math.Round(width*(double)(rotate?source.Width:source.Height)/Math.Max(1,rotate?source.Height:source.Width));
        }
        if(plan.Aspect is "9:16" or "1:1" or "16:9" or "4:5" or "4:3"){
            var ratio=plan.Aspect.Split(':');double ar=double.Parse(ratio[0])/double.Parse(ratio[1]);
            if(width<1&&height<1){height=Math.Min(1920,(int)Math.Min(rotate?source.Width:source.Height,(rotate?source.Height:source.Width)/ar));}
            if(width<1)width=(int)Math.Round(height*ar);else height=(int)Math.Round(width/ar);
        }
        int Bound(int x)=>x<=0?-2:Math.Clamp(x,16,7680)/2*2;
        width=Bound(width);height=Bound(height);
        string result=Path.Combine(folder,photo?"Фото.png":"Монтаж.mp4");
        var tmp=new List<string>();
        try{
            for(int i=0;i<inputs.Length;i++){
                string file=inputs[i];
                var meta=i==0?source:await MediaTools.Probe(file,ct);
                if(meta.Width<1||meta.Height<1)throw new InvalidOperationException("Не вижу изображения в файле.");
                bool still=Still(file);
                var args=new List<string>();
                if(still&&!photo)args.AddRange(["-loop","1","-framerate","30"]);
                double start=Math.Max(0,plan.Start);
                if(!still&&start>0)args.AddRange(["-ss",N(start)]);
                double stop=plan.End>0?Math.Min(plan.End,meta.Seconds):meta.Seconds-Math.Max(0,plan.SkipEnd);
                double dur=still?Math.Clamp(plan.Duration>0?plan.Duration:4,1,600):stop-start;
                if(plan.Duration>0&&!still)dur=Math.Min(dur,plan.Duration);
                if(!photo&&dur<=.02)throw new InvalidOperationException("Указанный интервал вне ролика.");
                if(plan.Reverse&&dur>40)throw new InvalidOperationException("Для обратного хода выдели фрагмент до 40 секунд.");
                if(!photo)args.AddRange(["-t",N(dur)]);
                args.AddRange(["-protocol_whitelist","file","-i",file]);
                string? soundtrack=inputs.Length==1?music:null;
                if(soundtrack!=null)args.AddRange(["-stream_loop","-1","-protocol_whitelist","file","-i",soundtrack]);
                bool silence=!photo&&inputs.Length>1&&(plan.Mute||!meta.Audio);
                if(silence)args.AddRange(["-f","lavfi","-i","anullsrc=r=48000:cl=stereo"]);
                var vf=new List<string>();
                int angle=((plan.Rotate%360)+360)%360;
                if(angle==90)vf.Add("transpose=clock");
                if(angle==270)vf.Add("transpose=cclock");
                if(angle==180)vf.Add("hflip,vflip");
                if(plan.Mirror)vf.Add("hflip");
                if(width>0&&height>0)vf.Add($"scale={width}:{height}:force_original_aspect_ratio=increase:flags=lanczos,crop={width}:{height},setsar=1");
                else if(width>0||height>0)vf.Add($"scale={width}:{height}:flags=lanczos");
                if(plan.Gray||plan.Saturation!=1||plan.Brightness!=0||plan.Contrast!=1)vf.Add($"eq=brightness={N(Math.Clamp(plan.Brightness,-.85,.85))}:contrast={N(Math.Clamp(plan.Contrast,.1,3))}:saturation={N(plan.Gray?0:Math.Clamp(plan.Saturation,0,3))}");
                if(plan.Blur>0)vf.Add("gblur=sigma="+N(Math.Clamp(plan.Blur,.2,56)));
                if(plan.Sharpen)vf.Add("unsharp=5:5:0.85");
                if(!string.IsNullOrWhiteSpace(plan.Caption)){
                    await File.WriteAllTextAsync(Path.Combine(folder,"caption.txt"),plan.Caption[..Math.Min(260,plan.Caption.Length)],new UTF8Encoding(false),ct);
                    vf.Add(@"drawtext=fontfile='C\:/Windows/Fonts/segoeuib.ttf':textfile=caption.txt:expansion=none:fontcolor=white:fontsize=h/18:x=(w-text_w)/2:y=h-text_h-h/10:shadowx=2:shadowy=2:shadowcolor=black@0.8");
                }
                args.AddRange(["-map","0:v:0"]);
                if(!photo){
                    if(plan.Reverse)vf.Add("reverse");
                    if(speed!=1)vf.Add("setpts=PTS/"+N(speed));
                    vf.Add("pad=ceil(iw/2)*2:ceil(ih/2)*2,setsar=1");
                    if(inputs.Length>1)vf.Add("fps=30");
                    else if(speed!=1)args.AddRange(["-fps_mode","vfr"]);
                    if(plan.Fade>0){
                        double t=Math.Min(plan.Fade,dur/speed*.35);
                        vf.Add("fade=in:0:d="+N(t)+",fade=t=out:st="+N(dur/speed-t)+":d="+N(t));
                    }
                    if(silence||soundtrack!=null||meta.Audio&&!plan.Mute){
                        args.AddRange(["-map",silence||soundtrack!=null?"1:a:0":"0:a:0","-c:a","aac","-b:a","160k","-ar","48000","-ac","2"]);
                        var af=new List<string>();
                        if(!silence&&soundtrack==null){
                            if(plan.Reverse)af.Add("areverse");
                            if(speed!=1){af.Add("atempo="+N(Math.Sqrt(speed)));af.Add("atempo="+N(Math.Sqrt(speed)));}
                        }
                        af.Add("volume="+N(Math.Clamp(plan.Sound,0,4)));
                        args.AddRange(["-af",string.Join(",",af)]);
                    }else args.Add("-an");
                    args.AddRange(["-t",N(dur/speed),"-c:v","libx264","-pix_fmt","yuv420p","-threads","3","-preset","veryfast","-crf","18","-movflags","+faststart"]);
                }else args.AddRange(["-frames:v","1","-update","1"]);
                if(vf.Count>0)args.AddRange(["-vf",string.Join(",",vf)]);
                string output=inputs.Length==1?result:Path.Combine(folder,"part"+i+".mp4");
                if(inputs.Length>1)tmp.Add(output);
                args.Add(output);
                await MediaTools.Run(folder,args,ct);
            }
            if(tmp.Count>0){
                await File.WriteAllLinesAsync(Path.Combine(folder,"parts.txt"),tmp.Select(p=>"file '"+Path.GetFileName(p)+"'"),new UTF8Encoding(false),ct);
                var join=new List<string>{"-f","concat","-safe","1","-i","parts.txt"};
                if(music!=null)join.AddRange(["-stream_loop","-1","-protocol_whitelist","file","-i",music,"-map","0:v","-map","1:a","-c:v","copy","-c:a","aac","-shortest"]);
                else join.AddRange(["-c","copy"]);
                join.AddRange(["-movflags","+faststart",result]);
                await MediaTools.Run(folder,join,ct);
            }
            var check=await MediaTools.Probe(result,ct);
            if(check.Width<1||check.Height<1||!photo&&check.Seconds<=0)throw new InvalidDataException("Проверка экспорта не пройдена.");
            return result;
        }catch{try{File.Delete(result);}catch{}throw;}
        finally{foreach(var p in tmp.Append(Path.Combine(folder,"parts.txt")).Append(Path.Combine(folder,"caption.txt")))try{File.Delete(p);}catch{}}
    }
}
internal sealed partial class Agent
{
    internal string[] ProjectFiles=[];
    internal string? LastRender;
    internal async Task<string?> EditRequest(string line,CancellationToken ct)
    {
        if(!Regex.IsMatch(line,@"\b(смонтир\w*|монтаж|обре[жз]\w*|ускор\w*|замедл\w*|налож\w*|скле\w*|размо\w*|поверни|отзеркаль|отредактир\w*|обработай|добавь (?:музык\w*|надпись|титр\w*)|убери звук|сделай (?:вертикальн\w*|черно-бел\w*|ч[её]рно бел\w*|квадратн\w*|ярче|светлее|потемнее|темнее|реверс)|измени размер)\b",RI)
            ||!Regex.IsMatch(line,@"\b(фото\w*|сним\w*|картин\w*|кадр\w*|изображени\w*|ролик\w*|видео\w*|клип\w*|файл\w*|проект\w*|выбранн\w*|mp4|mov|jpg|webp|png|mkv|avi|mp3|монтаж|результат)\b",RI)
            ||Regex.IsMatch(line,@"^(?:напиши|отправь|передай|нарисуй)\b",RI))return null;
        if(guide||preview)return "Редактировать копию медиа · "+line;
        var quoted=Regex.Matches(line,@"(?i)[a-z]:\\[^<>""«»\r\n|*?]+?\.(?:mp4|avi|mkv|mov|webm|wmv|png|jpg|jpeg|webp|m4v|bmp|mp3|wav|flac|m4a|aac|ogg)\b").Select(m=>m.Value).ToList();
        string? selected=WorkspaceFiles.ExplorerFolder(working,true);
        string[] files=quoted.Count!=0?quoted.ToArray():line.Contains("файлы проекта",StringComparison.OrdinalIgnoreCase)?ProjectFiles:line.Contains("результат",StringComparison.OrdinalIgnoreCase)&&LastRender!=null?[LastRender]:selected!=null&&Editing.Supported(selected)?[selected]:ProjectFiles;
        if(files.Length==0&&Regex.IsMatch(line,@"последн|свеж",RI)){
            bool photo=Regex.IsMatch(line,"фото|картин|изображен|снимок",RI);
            var dirs=new[]{Environment.GetFolderPath(photo?Environment.SpecialFolder.MyPictures:Environment.SpecialFolder.MyVideos),WorkspaceFiles.Desktop,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")};
            var latest=dirs.Where(Directory.Exists).SelectMany(p=>Directory.EnumerateFiles(p)).Where(p=>Editing.Supported(p)&&!Editing.Audio(p)&&Editing.Still(p)==photo).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if(latest!=null)files=[latest];
        }
        if(files.Length==0)return AskNext("Выдели медиафайл в Проводнике и скажи «готово» или укажи путь.",async(n,c)=>await EditRequest(line+" "+n,c)??"Не вижу файл.");
        var safe=line;foreach(string f in files)safe=safe.Replace(f,"файл");
        Progress("Планирую монтаж");
        const string instruction="""
        Translate Russian editing request into one JSON object. Include ONLY requested changes. Start and End are timeline timestamps in seconds, SkipEnd trims seconds off end, Duration is retained seconds, Speed multiplier 0.25..4, Brightness is an additive change -0.5..0.5 (brighter .11), Contrast/Saturation/Sound multipliers (normal=1), Rotate clockwise degrees, Width and Height pixels, Aspect may be 9:16,16:9,1:1,4:5,4:3. Mirror, Mute, Gray, Sharpen, Reverse are booleans. Blur sigma 1..30. Fade seconds. Caption only exact text from user. Multiple files automatically join. No software instructions.
        """;
        Cuts plan=new();
        try{plan=JsonSerializer.Deserialize<Cuts>(await Model.Ask(instruction,safe,ct,json:true,limit:223),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??new();}
        catch(Exception ex)when(!ct.IsCancellationRequested){Paths.Log("edit-plan",ex);}
        if(plan.Caption!=null&&!safe.Contains(plan.Caption,StringComparison.OrdinalIgnoreCase))plan=plan with{Caption=""};
        if(Regex.IsMatch(safe,@"без звука|убери звук",RI))plan=plan with{Mute=true};
        if(Regex.IsMatch(safe,@"ч[её]рно[ -]?бел",RI))plan=plan with{Gray=true};
        if(Regex.IsMatch(safe,@"вертикальн|9:16",RI))plan=plan with{Aspect="9:16"};
        if(plan==new Cuts()&&files.Length==1)return AskNext("Что изменить в файле?",async(n,c)=>await EditRequest(line+" "+n,c)??"Не вижу параметры обработки.");
        Progress("Подготавливаю редактор…");await MediaTools.Ready(ct);
        Progress("Обрабатываю копию…");
        LastRender=await Editing.Make(files,plan,NewFolder(),ct);
        ProjectFiles=files;Desk?.Refresh();
        return "Проверил экспорт. Исходники на месте.\n"+LastRender;
    }
}
