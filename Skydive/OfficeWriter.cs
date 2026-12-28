namespace Skydive;
internal sealed partial class Agent
{
    async Task<OfficeGrid?> Comparison(string title,List<OfficeBlock> parts,CancellationToken ct)
    {
        string notes=string.Join("\n",parts.Select(x=>x.Title+" "+x.Body));
        try{
            using var doc=JsonDocument.Parse(await Model.Ask("Составь короткую таблицу сравнения по предоставленному материалу. Верни JSON {\"headers\":[\"Признак\",\"Описание\"],\"rows\":[[\"название\",\"суть\"]]}. 2 или 3 колонки, от 2 до 4 строк. До 35 знаков на ячейку, без вымышленных чисел. Не дублируй заголовки строк.",title+"\n"+notes,ct,json:true,limit:680));
            string[] Cells(JsonElement x)=>x.EnumerateArray().Select(c=>Editorial.Tidy(c.ToString())).ToArray();
            var head=Cells(doc.RootElement.GetProperty("headers"));
            var data=doc.RootElement.GetProperty("rows").EnumerateArray().Take(4).Select(Cells).ToArray();
            if(head.Length is 2 or 3&&data.Length>=2&&data.All(x=>x.Length==head.Length)&&data.Append(head).SelectMany(row=>row).All(c=>c.Length is >0 and <70&&Regex.Matches(c,@"\d+").All(m=>notes.Contains(m.Value))))return new(head,data);
        }catch(Exception e)when(!ct.IsCancellationRequested){Paths.Log("summary-grid",e);}
        if(parts.Count<2)return null;
        return new(["Раздел","Основная мысль"],parts.Take(3).Select(b=>new[]{b.Title,Regex.Split(b.Body,@"(?<=[.!?])\s")[0]}).ToArray());
    }
    internal async Task<OfficePlan> SheetPlan(string input,OfficeLook look,CancellationToken ct)
    {
        const string instruction="""
        Спроектируй редактируемую таблицу Excel по просьбе. Верни только JSON
        {"title":"название","headers":["статья","сумма"],"rows":[["название","100"]],"calculation":"SUM","metric":2}.
        От 2 до 10 столбцов с разными короткими заголовками. Все значения ячеек — строки. Не придумывай факты, цены, даты и суммы, перенеси только явно данные, недостающие оставь пустыми. Если нет данных, дай пустую таблицу с подходящими заголовками и названиями категорий по смыслу. В rows не должно быть строки итогов. Не пиши формул или кода. calculation только SUM, AVERAGE, COUNT, MIN, MAX либо пустая строка. metric — номер нужного числового столбца начиная с 1. Числа без единиц измерения.
        """;
        using var doc=JsonDocument.Parse(await Model.Ask(instruction,input,ct,json:true,limit:1600));
        JsonElement r=doc.RootElement;
        string Cell(string t)=>Editorial.Punctuation(t.Trim()[..Math.Min(125,t.Trim().Length)]);
        string[] labels=r.GetProperty("headers").EnumerateArray().Take(10).Select(e=>Cell(e.ToString())).ToArray();
        if(labels.Length<2||labels.Any(x=>x.Length==0)||labels.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=labels.Length)
            throw new InvalidOperationException("Назови хотя бы два разных столбца для таблицы.");
        string title=Cell(r.GetProperty("title").ToString());
        string calc=r.TryGetProperty("calculation",out var func)?func.ToString().ToUpperInvariant():"";
        if(calc is not ("SUM" or "MIN" or "MAX" or "COUNT" or "AVERAGE"))calc="";
        if(Regex.IsMatch(input,"подведи итог|посчитай сумм|с итог|суммир|сколько всего",RI))calc="SUM";
        if(Regex.IsMatch(input,"средн(?:ее|юю|его|ей)|в среднем",RI))calc="AVERAGE";
        if(Regex.IsMatch(input,"без итог|без формул",RI))calc="";
        int metric=r.TryGetProperty("metric",out var ind)&&int.TryParse(ind.ToString(),out var idx)?Math.Clamp(idx,1,labels.Length):labels.Length;
        var numbers=Regex.Matches(input,@"(?<!\d)[-+]?\d+(?:[.,]\d+)?").Select(m=>m.Value.Replace(',','.')).ToHashSet();
        List<string[]> rows=[];
        foreach(var data in r.GetProperty("rows").EnumerateArray().Take(100)){
            if(data.ValueKind!=JsonValueKind.Array)continue;
            var row=data.EnumerateArray().Select(e=>Cell(e.ToString())).Concat(Enumerable.Repeat("",labels.Length)).Take(labels.Length).ToArray();
            if(Regex.IsMatch(row[0],"^(итого|всего|итог|сумма|итоги)$",RI))continue;
            for(int i=0;i<row.Length;i++){
                string raw=row[i].Replace(",",".");
                if(Regex.IsMatch(raw,@"^[-+]?\d+(\.\d+)?$")&&!numbers.Contains(raw))row[i]="";
            }
            if(row.Any(t=>t.Length!=0))rows.Add(row);
        }
        bool chart=Regex.IsMatch(input,"диаграм|график|гистограм",RI);
        return new("excel",title,"Таблица",[],[],look,Headers:labels,Rows:rows.ToArray(),Formula:calc,Metric:metric,Chart:chart);
    }
}
internal static class OfficeWriter
{
    static int Col(string rgb)=>Convert.ToInt32(rgb[4..]+rgb[2..4]+rgb[0..2],16);
    internal static string Save(OfficePlan plan,string dir,bool proof,CancellationToken ct)
    {
        string app=plan.Kind switch{"excel"=>"Excel","slides"=>"PowerPoint",_=>"Word"};
        string ext=plan.Kind switch{"excel"=>"xlsx","slides"=>"pptx",_=>"docx"};
        string name=Regex.Replace(plan.Title,@"[\\/:*?""<>|\x00-\x1f]"," ").Trim(' ','.');
        string path=Path.Combine(dir,"Скай - "+name[..Math.Min(name.Length,64)]+"."+ext);
        dynamic? office=null,doc=null;
        ct.ThrowIfCancellationRequested();
        try{
            var prog=Type.GetTypeFromProgID(app+".Application")??throw new InvalidOperationException("Установи настольный "+app+".");
            office=Activator.CreateInstance(prog)!;
            if(app=="Word"){
                doc=office.Documents.Add(Type.Missing,false,0,true);
                Document(doc,plan,ct);
                doc.Repaginate();
                int actual=doc.ComputeStatistics(2);
                if(actual!=plan.Pages.Length)throw new InvalidOperationException($"Word насчитал {actual} стр. вместо {plan.Pages.Length}. Попробуй без иллюстраций.");
                doc.SaveAs2(path,16);
                if(plan.Pdf)doc.ExportAsFixedFormat(Path.ChangeExtension(path,"pdf"),17);
                if(proof)doc.ExportAsFixedFormat(Path.Combine(dir,"proof.pdf"),17);
            }else if(app=="Excel"){
                doc=office.Workbooks.Add(-4167);
                Sheet(doc,plan,ct);
                doc.SaveAs(path,51);
                if(proof)doc.Worksheets[1].ExportAsFixedFormat(0,Path.Combine(dir,"proof.pdf"));
            }else{
                doc=office.Presentations.Add(0);
                Deck(doc,plan,ct);
                doc.SaveAs(path,24);
                if(plan.Pdf)doc.SaveAs(Path.ChangeExtension(path,"pdf"),32);
                if(proof)for(int i=1;i<=doc.Slides.Count;i++)doc.Slides[i].Export(Path.Combine(dir,"slide-"+i+".png"),"PNG",960,540);
            }
            if(!File.Exists(path))throw new IOException("Office не вернул файл.");
            return path;
        }finally{
            try{if(doc!=null){if(app=="PowerPoint"){doc!.Saved=-1;doc!.Close();}else doc!.Close(0);}}catch(Exception e){Paths.Log("close-document",e);}
            try{if(office!=null&&((app=="Excel"&&office!.Workbooks.Count==0)||(app=="Word"&&office!.Documents.Count==0)))office!.Quit();}catch(Exception e){Paths.Log("office",e);}
        }
    }
    static void Document(dynamic doc,OfficePlan p,CancellationToken ct)
    {
        var palette=p.Look;
        bool academic=palette.Font=="Times New Roman";
        dynamic page=doc.PageSetup;
        page.PageWidth=595f;page.PageHeight=842f;
        page.LeftMargin=academic?85.04f:69f;page.RightMargin=academic?42.52f:62f;
        page.TopMargin=academic?56.7f:56f;page.BottomMargin=academic?56.7f:63f;
        bool startPage=false;
        List<(int Start,int End,string Body)> paragraphs=[];
        List<int> starts=[0];
        void Line(string text,float size,string color,bool bold=false,bool keep=false,float before=0,int outline=10){
            ct.ThrowIfCancellationRequested();
            int pos=doc.Content.End-1;
            dynamic rg=doc.Range(pos,pos);
            rg.InsertAfter(text.Replace("\n"," ").Replace("\r","")+"\r");
            rg=doc.Range(pos,(int)doc.Content.End-1);
            rg.Font.Name=!academic&&palette.Font=="Segoe UI"&&bold&&size>=15?"Georgia":palette.Font;
            rg.Font.Size=size;rg.Font.Color=Col(academic?"000000":color);rg.Font.Bold=bold?-1:0;
            dynamic pf=rg.ParagraphFormat;
            pf.PageBreakBefore=startPage?-1:0;startPage=false;
            pf.SpaceBefore=before;pf.SpaceAfter=academic?0f:keep?5f:8f;pf.FirstLineIndent=0f;pf.Alignment=0;pf.KeepWithNext=keep?-1:0;
            pf.OutlineLevel=outline;pf.WidowControl=-1;
            pf.LineSpacingRule=academic?1:5;
            if(!academic)pf.LineSpacing=size*1.35f;
            if(!bold&&size>=11){pf.Alignment=academic?3:0;pf.FirstLineIndent=academic?35.43f:0f;}
        }
        Line(p.Genre.ToUpperInvariant(),10,palette.Accent,true,true);
        Line(p.Title,academic?18:25,palette.Ink,true,true,4);
        int part=0;
        foreach(var b in p.Pages){
            part++;
            if(part>1){startPage=true;starts.Add((int)doc.Content.End-1);}
            if(p.Genre!="Эссе")Line(b.Title,academic?14:17,palette.Accent,true,true,part==1?8:0,1);
            int begin=(int)doc.Content.End-1;
            var segments=Regex.Split(b.Body,@"[\r\n]+").Where(s=>s.Trim()!="").ToArray();
            if(segments.Length==1&&b.Body.Length>470){
                var phrases=Regex.Split(b.Body,@"(?<=[.!?])\s+");
                segments=phrases.Chunk(Math.Max(2,(phrases.Length+2)/3)).Select(x=>string.Join(" ",x)).ToArray();
            }
            foreach(string paragraph in segments)Line(paragraph,academic?14:12,"1E2D40");
            paragraphs.Add((begin,(int)doc.Content.End-2,b.Body));
            if(part==1&&p.Photo!=""){
                int pos=doc.Content.End-1;
                dynamic at=doc.Range(pos,pos);
                dynamic pic=doc.InlineShapes.AddPicture(p.Photo,false,true,at);
                // Bound the thumbnail while preserving the original image inside the file.
                try{
                    float width=(float)pic.Width,height=(float)pic.Height;
                    float ratio=Math.Min(1,Math.Min(323f/Math.Max(1,width),160f/Math.Max(1,height)));
                    if(ratio<1){pic.Width=ratio*width;pic.Height=ratio*height;}
                    pic.AlternativeText=p.Title;
                }catch(System.Runtime.InteropServices.COMException){ }
                dynamic end=doc.Range((int)doc.Content.End-1,(int)doc.Content.End-1);
                end.InsertAfter("\r");
                Line((academic?"Рисунок 1 - ":"Рис. 1. ")+(p.PhotoSource==""?"План по теме":p.Sources.First().Title),academic?12:10,palette.Accent);
            }
        }
        if(p.Sources.Length!=0){
            Line("Материалы для проверки",13,palette.Ink,true,true,12,1);
            foreach(var info in p.Sources){
                int pos=doc.Content.End-1;Line(info.Title+"  ·  Википедия",10,palette.Accent);
                doc.Hyperlinks.Add(doc.Range(pos,pos+info.Title.Length),info.Link);
            }
            if(p.PhotoSource!=""){
                int pos=doc.Content.End-1;Line("Источник иллюстрации и условия использования",10,palette.Accent);
                doc.Hyperlinks.Add(doc.Range(pos,(int)doc.Content.End-2),p.PhotoSource);
            }
        }
        dynamic tail=doc.Paragraphs.Last;
        tail.Format.PageBreakBefore=0;tail.Format.KeepWithNext=0;tail.Range.Font.Size=1f;
        tail.Format.SpaceBefore=0f;tail.Format.SpaceAfter=0f;
        doc.Sections[1].Footers[1].PageNumbers.Add(academic?1:2,true);
        // Fit using the installed Word layout engine. Work backwards to keep earlier ranges stable.
        doc.Repaginate();
        for(int i=paragraphs.Count-1;i>=0;i--){
            ct.ThrowIfCancellationRequested();
            int last=i==paragraphs.Count-1?(int)doc.Content.End-2:starts[i+1]-2;
            var (first,end,body)=paragraphs[i];
            int PageAt(int pos)=>(int)doc.Range(pos,pos).Information[3];
            bool Overflow()=>PageAt(last)>PageAt(starts[i]);
            if(!Overflow())continue;
            dynamic rg=doc.Range(first,end);
            rg.ParagraphFormat.SpaceAfter=0f;
            if(!academic)rg.ParagraphFormat.LineSpacing=15.5f;
            doc.Repaginate();
            if(Overflow()&&!academic){rg.Font.Size=11f;rg.ParagraphFormat.LineSpacing=14.5f;doc.Repaginate();}
            if(i==0&&Overflow()&&p.Photo!=""){
                try{
                    dynamic pic=doc.InlineShapes[1];
                    float scale=Math.Min(1,95f/(float)pic.Height);
                    float w=(float)pic.Width,h=(float)pic.Height;
                    pic.Width=w*scale;pic.Height=h*scale;
                }catch(System.Runtime.InteropServices.COMException){ }
                doc.Repaginate();
            }
            // Preserve the closing sentence and avoid cutting sections mid-thought.
            var sentences=Regex.Split(body.Trim(),@"(?<=[.!?])\s+").ToList();
            while(Overflow()&&sentences.Count>4){
                ct.ThrowIfCancellationRequested();
                sentences.RemoveAt(sentences.Count-2);
                string compact=string.Join(" ",sentences);
                int old=(int)doc.Content.End;
                doc.Range(first,end).Text=compact;
                int diff=(int)doc.Content.End-old;last+=diff;end+=diff;
                doc.Repaginate();
            }
        }
    }
    static string Safe(string s)=>Regex.IsMatch(s,@"^[\s]*[=@+\-]")?"'"+s:s;
    static void Sheet(dynamic book,OfficePlan p,CancellationToken ct)
    {
        var labels=p.Headers!;var rows=p.Rows!;var theme=p.Look;
        int n=labels.Length,last=4+Math.Max(5,rows.Length),v=Math.Clamp(p.Metric,1,n);
        dynamic ws=book.Worksheets[1];ws.Name="Данные";
        book.Windows[1].DisplayGridlines=false;
        dynamic RangeAt(int a,int b,int c,int d)=>ws.Range[ws.Cells[a,b],ws.Cells[c,d]];
        dynamic band=RangeAt(1,1,last+2,n);
        band.Font.Name=theme.Font;band.Font.Size=11;band.Font.Color=Col(theme.Ink);band.RowHeight=24;band.VerticalAlignment=-4108;
        dynamic title=RangeAt(1,1,1,n);
        title.Merge();title.Value2=Safe(p.Title);title.Font.Size=17;title.Font.Bold=true;title.Font.Color=Col("FFFFFF");title.Interior.Color=Col(theme.Ink);title.RowHeight=42;title.IndentLevel=1;
        dynamic strap=RangeAt(2,1,2,n);strap.Merge();
        strap.Value2=rows.Length==0?"Шаблон для заполнения":$"Строк с данными     /    {rows.Length}";
        strap.Interior.Color=Col(theme.Paper);strap.Font.Size=10;strap.IndentLevel=1;
        ws.Rows[3].RowHeight=8;
        for(int j=0;j<n;j++){
            ct.ThrowIfCancellationRequested();
            ws.Cells[4,j+1].Value2=Safe(labels[j]);
            ws.Columns[j+1].ColumnWidth=Math.Clamp(Math.Max(labels[j].Length,rows.Select(x=>x[j].Length).DefaultIfEmpty(0).Max())+6,21,40);
            for(int i=0;i<rows.Length;i++){
                dynamic cell=ws.Cells[5+i,j+1];var t=rows[i][j];
                if(Regex.IsMatch(t,@"^-?(?:0|[1-9]\d{0,12})(?:[,.]\d+)?$")&&double.TryParse(t.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double val))cell.Value2=val;
                else if(t!=""){cell.NumberFormat="@";cell.Value2=Safe(t);}
            }
        }
        dynamic table=ws.ListObjects.Add(1,RangeAt(4,1,last,n),Type.Missing,1);
        table.Name="SkyData";table.TableStyle="TableStyleLight1";
        dynamic header=RangeAt(4,1,4,n);header.Font.Bold=true;header.Interior.Color=Col(theme.Accent);header.Font.Color=Col("FFFFFF");header.RowHeight=30;
        for(int i=5;i<=last;i+=2)RangeAt(i,1,i,n).Interior.Color=Col(theme.Paper);
        if(p.Formula is "SUM" or "MIN" or "MAX" or "COUNT" or "AVERAGE"){
            int summary=last+2;ws.Rows[last+1].RowHeight=6;
            var line=RangeAt(summary,1,summary,n);
            ws.Cells[summary,v==1?2:1].Value2=p.Formula switch{"AVERAGE"=>"Среднее","MIN"=>"Минимум","MAX"=>"Максимум","COUNT"=>"Количество",_=>"Итого"};
            string column=((char)('A'+v-1)).ToString();
            ws.Cells[summary,v].Formula=$"=IFERROR({p.Formula}({column}5:{column}{last}),0)";
            line.Interior.Color=Col(theme.Ink);line.RowHeight=31;line.Font.Bold=true;line.Font.Color=Col("FFFFFF");line.Font.Size=13;
        }
        if(p.Chart&&v>1){
            dynamic chart=ws.ChartObjects().Add(0,ws.Cells[last+4,1].Top,418,205).Chart;
            chart.ChartType=51;chart.HasLegend=false;
            dynamic series=chart.SeriesCollection().NewSeries();series.Name=Safe(labels[v-1]);
            series.XValues=RangeAt(5,1,last,1);series.Values=RangeAt(5,v,last,v);series.Format.Fill.ForeColor.RGB=Col(theme.Accent);
            chart.HasTitle=true;chart.ChartTitle.Text=Safe(labels[v-1]);
        }
        ws.PageSetup.Zoom=false;ws.PageSetup.FitToPagesWide=1;ws.PageSetup.FitToPagesTall=false;
    }
    static void Deck(dynamic doc,OfficePlan p,CancellationToken ct)
    {
        var theme=p.Look;int total=1+p.Pages.Length;
        doc.PageSetup.SlideWidth=960f;doc.PageSetup.SlideHeight=540f;
        dynamic? slide=null;
        void Rect(float x,float y,float w,float h,string color,int shape=1){
            dynamic o=slide!.Shapes.AddShape(shape,x,y,w,h);
            o.Line.Visible=0;o.Fill.Solid();o.Fill.ForeColor.RGB=Col(color);
        }
        dynamic Text(string value,float x,float y,float w,float h,float size,string color,bool bold=false){
            dynamic box=slide!.Shapes.AddTextbox(1,x,y,w,h);
            dynamic frame=box.TextFrame;frame.AutoSize=0;frame.WordWrap=-1;
            frame.MarginLeft=frame.MarginRight=frame.MarginTop=frame.MarginBottom=0f;
            dynamic txt=frame.TextRange;txt.Text=value;txt.Font.Name=theme.Font=="Segoe UI"&&bold&&size>=28?"Georgia":theme.Font;
            txt.Font.Bold=bold?-1:0;txt.Font.Size=size;txt.Font.Color.RGB=Col(color);
            for(int k=0;k<32&&size>11&&(txt.BoundHeight>h+1||txt.BoundWidth>w+4);k++)txt.Font.Size=--size;
            return box;
        }
        void Start(int num,bool dark){
            ct.ThrowIfCancellationRequested();slide=doc.Slides.Add(num,12);
            if(num>1&&p.Motion){
                var transition=slide.SlideShowTransition;
                transition.EntryEffect=interlude(num)?3853:3849;
                transition.Duration=interlude(num)?.53f:.39f;
                transition.AdvanceOnClick=-1;transition.AdvanceOnTime=0;
            }
            slide.FollowMasterBackground=0;slide.Background.Fill.Solid();slide.Background.Fill.ForeColor.RGB=Col(dark?theme.Ink:"FAFCFC");
            Rect(58,48,38,5,dark?"83E6D0":theme.Accent);
            Text(num.ToString("00")+"    /    "+total.ToString("00"),818,37,110,30,14,dark?"DDEEF2":theme.Accent,true);
        }
        int gridNo=p.Compare==null?-1:Math.Max(total-1,2);
        bool interlude(int number)=>number==gridNo;
        void Link(dynamic shape,string url){
            if(url=="")return;
            shape.ActionSettings[1].Action=7;shape.ActionSettings[1].Hyperlink.Address=url;
        }
        void Cover(string file,string link,float x,float y,float width,float height){
            dynamic photo=slide!.Shapes.AddPicture(file,0,-1,x,y,-1f,-1f);
            float dw=photo.Width,dh=photo.Height,k=Math.Max(width/dw,height/dh);
            photo.LockAspectRatio=0;
            var crop=photo.PictureFormat.Crop;
            crop.ShapeWidth=width;crop.ShapeHeight=height;
            crop.PictureWidth=dw*k;crop.PictureHeight=dh*k;
            crop.PictureOffsetX=0f;crop.PictureOffsetY=0f;
            photo.Left=x;photo.Top=y;
            Link(photo,link);
        }
        void Footer(){
            if(p.Sources.Length>0){
                dynamic source=Text("Подробнее   /   "+p.Sources[0].Title+"    ↗",59,493,563,25,12,"90CFCB");
                Link(source,p.Sources[0].Link);
            }
        }
        void Matrix(OfficeGrid grid){
            int cols=grid.Head.Length;int count=grid.Body.Length+1;
            dynamic shape=slide!.Shapes.AddTable(count,cols,57f,179f,844f,286f);
            var matrix=shape.Table;
            var rows=grid.Body.Prepend(grid.Head).ToArray();
            if(cols==2){matrix.Columns[1].Width=288f;matrix.Columns[2].Width=556f;}
            for(int r=0;r<count;r++)for(int j=0;j<cols;j++){
                var cell=matrix.Cell(r+1,j+1).Shape;
                cell.Fill.Solid();cell.Fill.ForeColor.RGB=Col(r==0?theme.Accent:r%2==1?theme.Paper:"F0F5F9");
                var f=cell.TextFrame;
                f.MarginLeft=12f;f.MarginRight=10f;f.MarginTop=4f;f.MarginBottom=4f;
                var t=f.TextRange;
                t.Text=Editorial.Punctuation(rows[r][j]);t.Font.Name=theme.Font;t.Font.Size=rows[r][j].Length>72?13f:rows[r][j].Length>38?15f:18f;
                t.Font.Color.RGB=Col(r==0?"FFFFFF":theme.Ink);t.Font.Bold=r==0||j==0?-1:0;
                t.ParagraphFormat.Alignment=1;
            }
            if(shape.Height>296)shape.Height=296f;
        }
        Start(1,true);
        if(p.Photo!=""){
            Cover(p.Photo,p.PhotoSource,515,0,445,540);
            Rect(502,0,13,540,theme.Accent);
        }else{
            Rect(641,85,268,361,theme.Accent);
            Rect(615,119,284,284,"9BE3D0",9);Rect(698,169,185,185,theme.Ink,9);
            Rect(645,253,212,7,"FFFFFF");
        }
        Text(p.Title,55,120,p.Photo!=""?425:514,226,53,"FFFFFF",true);
        Text(p.Pages[0].Title,60,358,p.Photo!=""?405:496,85,21,"B6DFE2");
        if(p.PhotoSource!="")Link(Text("Фотография и лицензия    ↗",58,488,377,24,12,"B6DFE2"),p.PhotoSource);
        slide!.NotesPage.Shapes.Placeholders[2].TextFrame.TextRange.Text=p.Title+"\r"+string.Join("\r",p.Pages.Select(x=>x.Title));
        for(int i=0;i<p.Pages.Length;i++){
            int no=i+2;
            bool table=interlude(no),hasImage=p.Second!=null&&no==Math.Min(3,total-1)&&!table;
            bool dark=(no==total||i%4==2)&&!table;
            Start(no,dark);
            var b=p.Pages[i];var fg=dark?"FFFFFF":theme.Ink;
            Text(p.Title.ToUpperInvariant(),115,37,658,35,13,dark?"B8E8E6":theme.Accent,true);
            if(table){
                Text(p.Compare!.Head[0]=="Раздел"?"Главные мысли":"Сравнение",57,90,850,63,38,fg,true);Matrix(p.Compare!);
                slide!.NotesPage.Shapes.Placeholders[2].TextFrame.TextRange.Text=b.Title+"\r"+b.Body;
            }else if(hasImage){
                Cover(p.Second!.File,p.Second.Origin,53,104,371,359);
                Rect(53,458,371,7,theme.Accent);
                Text(b.Title,460,100,450,135,34,fg,true);
                Text(b.Body,462,247,430,210,22,fg);
                Link(Text("Фотография и лицензия    ↗",53,478,325,24,12,dark?"B6DFE2":theme.Accent),p.Second.Origin);
            }else if(i%2==0||dark){
                Rect(57,114,10,312,dark?"A1E2DB":theme.Accent);
                Text(b.Title,99,104,794,121,37,fg,true);
                Text(b.Body,101,239,767,231,b.Body.Length<150?30:26,fg);
            }else{
                Rect(56,112,292,335,theme.Paper);
                Text((i+1).ToString("00"),78,120,222,98,63,theme.Accent,true);
                Text(b.Title,79,235,248,184,30,fg,true);
                Text(b.Body,390,b.Body.Length<130?183:134,508,305,b.Body.Length<125?30:24,fg);
            }
            slide!.NotesPage.Shapes.Placeholders[2].TextFrame.TextRange.Text=(table?b.Title+"\r"+b.Body+"\r":"")+b.Notes;
            if(no==total)Footer();
        }
    }
}
