namespace Skydive;
internal sealed partial class Agent
{
    internal const string QuickTerms=@"\b(?:по[ \-‑–]?(?:быстрому|бвстрому|бистрому|быстренькому)|быстро|быстренько|наброском|без деталей|не трать много времени|на скорую руку|в пару штрихов|за пару секунд|схематично|экспресс|попроще|черновой вариант|эскизом|по быстрячку)\b";
    internal const string FineTerms=@"\b(?:детал(?:ьн\w*|изир\w*|изац\w*)|подробно|с деталями|не спеши|не торопись|не торопясь|постарайся|тщательно|кропотливо|качественно|прорис\w* (?:кажд\w*|мелоч\w*)|высок\w* качеств\w*|максимальн\w* качеств\w*|во всех подробностях|фотореалистич\w*)\b";
    internal static int ArtDetail(string s){
        var quick=Regex.Matches(s,QuickTerms,Language.I);
        var fine=Regex.Matches(s,FineTerms,Language.I);
        if(Regex.IsMatch(s,@"\b(?:не быстро|не по[ -]быстрому|не спеши|без спешки)\b",Language.I))return 1;
        if(Regex.IsMatch(s,@"\b(?:без детализации|не детально)\b",Language.I))return -1;
        return quick.Count>0&&(fine.Count==0||quick[^1].Index>fine[^1].Index)?-1:fine.Count>0?1:0;
    }
    internal async Task<string> CreateArt(string prompt,bool mesh,CancellationToken cancel,bool inPaint=false)
    {
        State(Mood.Work,mesh?"Собираю модель":"Рисую…");
        int quality=ArtDetail(prompt);
        prompt=Regex.Replace(Regex.Replace(prompt,QuickTerms+"|"+FineTerms," ",Language.I),@"\s+"," ").Trim(' ','.',',');
        var subject=prompt.ToLowerInvariant();
        bool external=!inPaint&&HereArt(subject);
        if(external){
            subject=Regex.Replace(ExternalArt.Replace(subject," "),@"\s+"," ").Trim(' ', ',', '.');
            prompt=subject;
        }
        bool sketch=Regex.IsMatch(subject,@"черно[ -]?бел|чёрно[ -]?бел|карандаш|контур|набросок|монохром|без цвет|не цветн|скетч");
        string dir=NewFolder();
        bool Has(string pattern)=>Regex.IsMatch(subject,pattern);
        string Asset(string id)=>Path.Combine(AppContext.BaseDirectory,"Assets",id);
        if(mesh)
        {
            string model=Has("машин|джип|авто|пикап")?(Has("красн")?"red":Has("син")?"blue":"car"):"house";
            if(model=="house"&&!Has("дом|коттедж"))throw new InvalidOperationException("Сейчас доступны дом и автомобиль в GLB.");
            File.Copy(Asset(model+".glb"),Path.Combine(dir,"model.glb"));
            return "GLB готов для импорта.\n"+Path.Combine(dir,"model.glb");
        }
        BeforeDesktop();
        if(Regex.IsMatch(subject,@"^(?:(?:просто|мне|обычный|простой|вес[ёе]лый|улыбающийся|милый|красивый|яркий|красн\w*|син\w*|оранжев\w*|зел[её]н\w*|ж[ёе]лт\w*|голуб\w*|цветн\w*|розов\w*|карандашом|черн\w*|в цвете|мышкой|фиолетов\w*)\s+)*(?:смайл(?:ик)?|улыбку|круг|квадрат|сердце|сердечко|треугольник)(?:\s+(?:в цвете|мышкой|карандашом|на белом фоне|цветной|с нуля))*[!.?]*$")){
            var shape=Path.Combine(dir,"shape.png");
            bool outline=sketch||(!external&&Regex.IsMatch(subject,@"^(?:смайл(?:ик)?|улыбку|круг|квадрат|треугольник)$"));
            using(var b=new System.Drawing.Bitmap(620,560)){
                using var g=System.Drawing.Graphics.FromImage(b);g.Clear(System.Drawing.Color.White);
                using var pen=new System.Drawing.Pen(System.Drawing.Color.Black,outline?5:12);
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var pigment=Has("син")?"3F48CC":Has("голуб")?"00A2E8":Has("зел")?"22B14C":Has("оранж")?"FF7F27":Has("розов")?"FFAEC9":Has("фиолет")?"A349A4":Has("красн|серд")?"ED1C24":"FFF200";
                using var paint=new System.Drawing.SolidBrush(System.Drawing.ColorTranslator.FromHtml("#"+pigment));
                if(Has("квадрат")){if(!outline)g.FillRectangle(paint,70,50,450,450);g.DrawRectangle(pen,70,50,450,450);}
                else if(Has("треугольник")){
                    System.Drawing.Point[] tri=[new(310,50),new(60,490),new(560,490)];
                    if(!outline)g.FillPolygon(paint,tri);g.DrawPolygon(pen,tri);
                }
                else if(Has("серд")){
                    using var heart=new System.Drawing.Drawing2D.GraphicsPath();
                    heart.AddBezier(310,493,262,440,48,295,48,168);heart.AddBezier(48,168,48,12,249,14,310,151);
                    heart.AddBezier(310,151,371,14,572,12,572,168);heart.AddBezier(572,168,572,295,358,440,310,493);
                    heart.CloseFigure();if(!outline){g.FillPath(paint,heart);g.FillEllipse(System.Drawing.Brushes.White,103,103,60,39);}g.DrawPath(pen,heart);
                }else{
                    if(!outline)g.FillEllipse(paint,70,50,450,450);
                    g.DrawEllipse(pen,70,50,450,450);
                    if(!Has("круг")){
                        if(!outline){
                            g.FillEllipse(System.Drawing.Brushes.LightPink,125,263,83,36);g.FillEllipse(System.Drawing.Brushes.LightPink,382,263,83,36);
                            foreach(int x in new[]{170,370}){
                                g.FillEllipse(System.Drawing.Brushes.Black,x,170,50,80);
                                g.FillEllipse(System.Drawing.Brushes.White,x+9,181,20,23);
                            }
                            g.FillPie(System.Drawing.Brushes.Black,185,236,220,163,0,180);
                            g.FillEllipse(System.Drawing.Brushes.Red,249,356,92,34);
                        }else{
                            g.DrawEllipse(pen,170,170,50,80);g.DrawEllipse(pen,370,170,50,80);
                            g.DrawArc(pen,170,240,240,160,20,140);
                        }
                    }
                }
                b.Save(shape,System.Drawing.Imaging.ImageFormat.Png);
            }
            return outline&&!external?await PaintDrawing(shape,true,cancel):await PaintColors(shape,external,outline,cancel,quality);
        }
        var ct=cancel;
        Progress("Разбираю сюжет и цвета…");
        var brief=await PlanArt(prompt,ct);
        if(brief.Painting.Length>0){
            Progress("Ищу образец · "+brief.Painting);
            var refFile=await ArtSources.Painting(brief.Painting,dir,ct);
            if(refFile!=null){
                Progress("Проверяю образец…");
                if((await ReviewArt(prompt,refFile,ct)).ok){
                    var copy=Path.Combine(dir,"reference"+Path.GetExtension(refFile));
                    File.Copy(refFile,copy,true);
                    if(sketch&&!external)return await PaintDrawing(copy,true,ct);
                    return await PaintColors(copy,external,sketch,ct,quality);
                }
            }
        }
        if(!ArtSetup.Ready)throw new InvalidOperationException("В установщике выбери «Рисование Z-Image Turbo». Модель пока не загружена.");
        string output=Path.Combine(dir,"drawing.png"),previewFile=Path.Combine(dir,"work.png");
        (int w,int h)=Has(@"вертикальн|обои на телефон|портретн[аоу]")||brief.Shape=="portrait"?(640,960):Has(@"широкоформат|широки[йе]|горизонтальн|панорам|обои на (?:пк|рабочий стол)")||brief.Shape=="landscape"?(960,640):(768,768);
        int steps=quality<0?5:quality>0?10:8;
        if(quality<0){w=w>=h?512:352;h=brief.Shape=="portrait"?512:brief.Shape=="landscape"?352:512;}
        if(quality>0){(w,h)=w==h?(896,896):w>h?(1024,704):(704,1024);}
        string english=brief.Description;
        for(int attempt=0;attempt<2;attempt++){
            ct.ThrowIfCancellationRequested();
            if(quality<0)english+=" Fast, elegant graphic gouache sketch. Broad, bold flat shapes, a small harmonious palette, no tiny textures, preserve the subject.";
            if(quality>0)english+=" High detail, precise edges, nuanced color transitions, carefully rendered fine textures, depth and delicate lighting, stay faithful to requested colours and medium.";
            english+=sketch?" Clear expressive black ink line art on pure white. Complete smooth unbroken contours.":" Faithful colors. Clear edges and natural lighting, no extra objects. Complete composition, all key details fully in frame.";
            await Brain.ReleaseForDrawing(ct);
            string ModelFile(string file)=>Path.Combine(ArtSetup.Root,file);
            var info=new ProcessStartInfo(ModelFile("sd-cli.exe")){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
            foreach(var value in new[]{"--diffusion-model",ModelFile("zimage.gguf"),"--vae",ModelFile("vae.safetensors"),"--llm",ModelFile("qwen.gguf"),"-p",english,"--cfg-scale","1.0","--steps",steps.ToString(CultureInfo.InvariantCulture),"--sampling-method","euler","--flow-shift","3","--offload-to-cpu","--diffusion-fa","--mmap","-W",w.ToString(),"-H",h.ToString(),"-s",Random.Shared.Next(1,2_000_000_000).ToString(),"-o","drawing.png"})info.ArgumentList.Add(value);
            using var tool=new Process{StartInfo=info};

            int step=0;
            void Output(object _,DataReceivedEventArgs e)
            {
                if(e.Data==null)return;
                var m=Regex.Match(e.Data,@"\|\s*(\d+)/\d+\s+-");
                if(m.Success)Volatile.Write(ref step,int.Parse(m.Groups[1].Value));
            }
            tool.ErrorDataReceived+=Output;tool.OutputDataReceived+=Output;
            if(!tool.Start())throw new InvalidOperationException("Не получилось запустить рисование.");
            tool.BeginOutputReadLine();tool.BeginErrorReadLine();
            using var stop=ct.Register(()=>{try{if(!tool.HasExited)tool.Kill(true);}catch(InvalidOperationException){}});
            int last=-1;
            try
            {
                while(!tool.HasExited)
                {
                    ct.ThrowIfCancellationRequested();
                    int pass=Volatile.Read(ref step);
                    string status=pass==0?"Готовлю эскиз":pass>=steps?"Завершаю эскиз":$"Рисую · {pass} из {steps}";
                    if(pass!=last){Progress(status);last=pass;}
                    await Task.Delay(170,ct);
                }
                await tool.WaitForExitAsync(ct);
                ct.ThrowIfCancellationRequested();
                if(tool.ExitCode!=0||!File.Exists(output))throw new InvalidOperationException("Не смог закончить рисунок. Проверь Vulkan и доступную видеопамять. Код "+tool.ExitCode+".");
            }
            finally
            {
                if(!tool.HasExited){tool.Kill(true);await tool.WaitForExitAsync();}
                try{File.Delete(previewFile);}catch(IOException){}
            }
            Progress("Сверяю сюжет и цвета с просьбой…");
            var check=await ReviewArt(prompt,output,ct);
            if(check.ok)break;
            if(attempt==1)return "Оба эскиза расходятся с описанием. Что важнее всего сохранить в рисунке?";
            Progress("Исправляю эскиз до переноса на холст…");
            english=check.fix.Length>16?check.fix:brief.Description;
            File.Move(output,Path.Combine(dir,"rejected.png"),true);
        }
            try{return await PaintColors(output,external,sketch,ct,quality);}
            catch(OperationCanceledException){throw;}
            catch(Exception e){Paths.Log("drawing",e);return "Не смог закончить рисунок в выбранном окне. Проверь холст и палитру.";}
    }
}
