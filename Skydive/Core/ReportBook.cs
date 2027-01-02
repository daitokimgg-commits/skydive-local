using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
namespace Skydive;

internal static class ReportBook
{
    static readonly CultureInfo inv=CultureInfo.InvariantCulture;
    static readonly XNamespace x="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal static decimal? Amount(string value){
        string v=Regex.Replace(value.Trim(),@"(?:[\s  ]|₽|руб\.?|р\.)","",Language.I);
        if(v.Contains(',')&&v.Contains('.'))v=v.LastIndexOf(',')>v.LastIndexOf('.')?v.Replace(".",""):v.Replace(",","");
        return decimal.TryParse(v.Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,inv,out var d)?d:null;
    }
    static string Key(string s)=>Catalog.Key(s.Replace("₽","").Replace("руб.","").Replace("руб",""));
    internal static (List<object[]> summary,List<object[]> rows,int skipped) Summarize(IEnumerable<SourceTable> tables,string goal,CancellationToken ct){
        var totals=new Dictionary<(string group,string measure),(decimal sum,int n)>();
        List<object[]> rows=[["Источник","Группа","Показатель","Значение","Строка данных"]];
        int skipped=0;
        var request=Key(goal);
        foreach(var table in tables){
            ct.ThrowIfCancellationRequested();
            var head=table.Head;
            var numbers=Enumerable.Range(0,head.Length).Where(i=>head[i].Length>0&&
                !Regex.IsMatch(head[i],@"^(?:№|id\b|артикул|год|код|номер|дата|месяц|телефон|индекс|день|штрих|период)|%|процент",Language.I)&&
                table.Rows.Take(80).Count(r=>r.Length>i&&Amount(r[i])!=null)>=Math.Max(1,Math.Min(80,table.Rows.Count)/2)).ToArray();
            int group=Array.FindIndex(head,s=>Key(s).Length>2&&request.Contains("по"+Key(s).TrimEnd('а','я','ь','ы','и')));
            if(group<0)group=Array.FindIndex(head,s=>Regex.IsMatch(s,@"категор|город|отдел|менеджер|регион|товар|наименован|проект|подраздел|группа|сотрудник|статья|продукт",Language.I));
            if(group<0)group=Array.FindIndex(head,s=>!string.IsNullOrWhiteSpace(s)&&!numbers.Contains(Array.IndexOf(head,s))&&!Regex.IsMatch(s,"^(№|id|код)",Language.I));
            var specific=numbers.Where(i=>Key(head[i]).Length>=3&&request.Contains(Key(head[i]).TrimEnd('а','ы','я','и','ь'))).ToArray();
            if(specific.Length>0)numbers=specific;
            int before=rows.Count;
            for(int j=0;j<table.Rows.Count;j++){
                ct.ThrowIfCancellationRequested();
                var cells=table.Rows[j];
                if(cells.Any(a=>Regex.IsMatch(a.Trim(),@"^(?:общий итог|итого|всего|подытог|итог|grand total|total|subtotal)\b",Language.I)))continue;
                string label=group>=0&&group<cells.Length?cells[group].Trim():table.Source;
                if(label.Length==0)label="Без группы";
                foreach(int i in numbers){
                    if(i==group||i>=cells.Length||Amount(cells[i]) is not decimal value)continue;
                    if(rows.Count>=65001)throw new InvalidOperationException("Слишком много строк. Уточни период или папку.");
                    var key=(label,head[i]);var t=totals.GetValueOrDefault(key);
                    totals[key]=(t.sum+value,t.n+1);
                    rows.Add([table.Source,label,head[i],value,j+1]);
                }
            }
            if(rows.Count==before)skipped++;
        }
        List<object[]> summary=[["Группа","Показатель","Сумма","Количество","Среднее"]];
        foreach(var pair in totals.OrderBy(p=>p.Key.measure).ThenByDescending(p=>p.Value.sum))
            summary.Add([pair.Key.group,pair.Key.measure,pair.Value.sum,pair.Value.n,Math.Round(pair.Value.sum/pair.Value.n,4)]);
        return(summary,rows,skipped);
    }
    static string Letters(int i)=>i<26?((char)('A'+i)).ToString():Letters(i/26-1)+((char)('A'+i)).ToString();
    internal static void Save(string file,List<object[]> summary,List<object[]> details,CancellationToken ct){
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create)){
                void Add(string path,string content){
                    using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(content);
                }
                Add("[Content_Types].xml","""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>
                """);
                Add("_rels/.rels",$"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{rel}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
                Add("xl/workbook.xml",$"""<workbook xmlns="{x}" xmlns:r="{rel}"><sheets><sheet name="Сводка" sheetId="1" r:id="rId1"/><sheet name="Данные" sheetId="2" r:id="rId2"/></sheets></workbook>""");
                Add("xl/_rels/workbook.xml.rels",$"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{rel}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{rel}/worksheet" Target="worksheets/sheet2.xml"/><Relationship Id="rId3" Type="{rel}/styles" Target="styles.xml"/></Relationships>""");
                Add("xl/styles.xml",$"""
                <styleSheet xmlns="{x}"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts>
                <fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF154458"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFEAF6F8"/><bgColor indexed="64"/></patternFill></fill></fills>
                <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
                <cellXfs count="5"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="4" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1" applyNumberFormat="1"/></cellXfs>
                <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
                """);
                void Sheet(int number,List<object[]> values){
                    using var part=zip.CreateEntry($"xl/worksheets/sheet{number}.xml").Open();
                    using var w=XmlWriter.Create(part,new XmlWriterSettings{Encoding=new UTF8Encoding(false)});
                    w.WriteStartElement("worksheet",x.NamespaceName);
                    w.WriteRaw("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><cols>""");
                    for(int i=0;i<values[0].Length;i++){
                        int width=Math.Clamp(values.Take(180).Max(row=>row.ElementAtOrDefault(i)?.ToString()?.Length??0)+6,16,56);
                        w.WriteRaw($"""<col min="{i+1}" max="{i+1}" width="{width}" customWidth="1"/>""");
                    }
                    w.WriteRaw("</cols><sheetData>");
                    for(int j=0;j<values.Count;j++){
                        ct.ThrowIfCancellationRequested();
                        w.WriteRaw($"""<row r="{j+1}" ht="{(j==0?26:19)}" customHeight="1">""");
                        for(int i=0;i<values[j].Length;i++){
                            object v=values[j][i];bool n=v is decimal or int;
                            int style=j==0?1:v is decimal?(j%2==0?4:3):(j%2==0?2:0);
                            w.WriteRaw($"""<c r="{Letters(i)}{j+1}" s="{style}" t="{(n?"n":"inlineStr")}">""");
                            w.WriteRaw(n?"<v>":"<is><t>");
                            var t=Convert.ToString(v,inv)??"";
                            w.WriteString(new string(t.Take(2048).Where(XmlConvert.IsXmlChar).ToArray()));
                            w.WriteRaw(n?"</v></c>":"</t></is></c>");
                        }
                        w.WriteRaw("</row>");
                    }
                    w.WriteRaw($"""</sheetData><autoFilter ref="A1:{Letters(values[0].Length-1)}{values.Count}"/>""");
                    w.WriteEndElement();
                }
                Sheet(1,summary);Sheet(2,details);
            }
            using(var check=ZipFile.OpenRead(temp)){
                foreach(var e in check.Entries){
                    ct.ThrowIfCancellationRequested();
                    if(e.FullName.StartsWith("xl/worksheets/")){
                        using var data=e.Open();using var reader=XmlReader.Create(data);int count=0;
                        while(reader.Read())if(reader.NodeType==XmlNodeType.Element&&reader.LocalName=="row")count++;
                        if(count!=(e.Name=="sheet1.xml"?summary:details).Count)throw new InvalidDataException("Проверка строк не прошла.");
                    }else ReportSource.Xml(e);
                }
            }
            ct.ThrowIfCancellationRequested();File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
