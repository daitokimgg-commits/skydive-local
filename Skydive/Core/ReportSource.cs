using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace Skydive;

internal sealed record SourceTable(string Source,string[] Head,List<string[]> Rows);

internal static class ReportSource
{
    static bool IsReport(string name)=>Regex.IsMatch(name,@"отч[её]т|report|ведомост|выгрузк|продажи|расходы|доходы|выручк",Language.I);
    static readonly HashSet<string> extensions=new(StringComparer.OrdinalIgnoreCase){".csv",".tsv",".xlsx",".docx"};
    internal static IEnumerable<string> Find(IEnumerable<string> roots,string goal,CancellationToken ct){
        var pending=new Queue<(string dir,int depth,bool related)>();
        foreach(string root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            pending.Enqueue((root,0,IsReport(Path.GetFileName(root))));
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files=new List<string>();
        var term=Regex.Match(goal,@"(?:из папки|в папке|из файла|отч[её]т(?:ов|ах)? по)\s+[«""]?([^»,.""\r\n]+?)(?:\s+и\s+|[»""]|$)",Language.I);
        var hint=term.Success?Catalog.Key(term.Groups[1].Value):"";
        var opts=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden};
        while(pending.Count>0&&visited.Count<900&&files.Count<80){
            ct.ThrowIfCancellationRequested();
            var (dir,depth,related)=pending.Dequeue();
            if(!visited.Add(dir))continue;
            try{
                foreach(var f in new DirectoryInfo(dir).EnumerateFileSystemInfos("*",opts)){
                    ct.ThrowIfCancellationRequested();
                    if(f.Name.StartsWith('.')||f.Name.StartsWith("~$")||f.Name.StartsWith("Сводка Sky",StringComparison.OrdinalIgnoreCase))continue;
                    bool match=hint.Length>1&&Catalog.Key(f.Name).Contains(hint);
                    if(f is DirectoryInfo sub){
                        if(depth<5&&pending.Count<1100&&!Regex.IsMatch(sub.Name,@"^(?:node_modules|obj|bin|venv|AppData|Windows|SkydiveLocal)$",Language.I))
                            pending.Enqueue((sub.FullName,depth+1,related||IsReport(f.Name)||match));
                    }else if(f is FileInfo info&&extensions.Contains(f.Extension)&&info.Length is >0 and <=24000000&&
                        (related||IsReport(f.Name)||match)&&
                        (hint.Length<2||Catalog.Key(f.FullName).Contains(hint))){
                        files.Add(f.FullName);if(files.Count>=80)break;
                    }
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }
        return files.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(File.GetLastWriteTimeUtc).Take(40);
    }
    internal static XDocument Xml(ZipArchiveEntry entry){
        if(entry.Length>28_000_000)throw new InvalidDataException("Слишком большой лист");
        using var s=entry.Open();
        using var reader=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=28_000_000});
        return XDocument.Load(reader);
    }
    static string Text(XElement element)=>string.Concat(element.Descendants().Where(v=>v.Name.LocalName=="t").Select(v=>v.Value));
    static int Col(string cell){
        int n=0;foreach(var c in cell.TakeWhile(char.IsAsciiLetter))n=Math.Min(4096,26*n+char.ToUpperInvariant(c)-64);
        return n-1;
    }
    internal static IEnumerable<SourceTable> Tables(string path,CancellationToken ct){
        string ext=Path.GetExtension(path).ToLowerInvariant(),source=Path.GetFileName(path);
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        SourceTable? Table(IEnumerable<string[]> input,string suffix=""){
            var lines=input.Take(15002).Where(a=>a.Any(t=>t.Length!=0)).ToList();
            int h=lines.FindIndex(x=>x.Count(t=>!string.IsNullOrWhiteSpace(t))>=2);
            if(h<0||h==lines.Count-1||lines.Count>15001) return null;
            var head=lines[h].Select(v=>v.Trim()).ToArray();
            return new(source+suffix,head,lines.Skip(h+1).Where(x=>x.Length>1).ToList());
        }
        if(ext is ".csv" or ".tsv"){
            string first;
            using(var sr=new StreamReader(stream,Encoding.UTF8,true,4096,true))first=sr.ReadLine()??"";
            stream.Position=0;
            var delim=ext==".tsv"?"\t":new[]{";","\t",","}.OrderByDescending(d=>first.Count(c=>c==d[0])).First();
            using var parser=new TextFieldParser(stream,new UTF8Encoding(false,true),true);
            parser.SetDelimiters(delim);parser.HasFieldsEnclosedInQuotes=true;
            var items=new List<string[]>();
            while(!parser.EndOfData&&items.Count<15002){
                ct.ThrowIfCancellationRequested();
                if(parser.ReadFields() is {} fields)items.Add(fields.Take(128).ToArray());
            }
            if(Table(items) is {} t)yield return t;
            yield break;
        }
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        if(ext==".docx"){
            if(zip.GetEntry("word/document.xml") is not {} doc)yield break;
            int k=0;
            foreach(var table in Xml(doc).Descendants().Where(e=>e.Name.LocalName=="tbl").Take(32)){
                ct.ThrowIfCancellationRequested();
                var rows=table.Elements().Where(e=>e.Name.LocalName=="tr").Select(r=>r.Elements().Where(e=>e.Name.LocalName=="tc").Select(Text).ToArray());
                if(Table(rows," · таблица "+(++k)) is {} t)yield return t;
            }
            yield break;
        }
        var strings=zip.GetEntry("xl/sharedStrings.xml") is {} ss?Xml(ss).Root!.Elements().Select(Text).ToArray():[];
        foreach(var sheet in zip.Entries.Where(x=>Regex.IsMatch(x.FullName,@"^xl/worksheets/sheet\d+\.xml$")).Take(24)){
            ct.ThrowIfCancellationRequested();
            var doc=Xml(sheet);var ns=doc.Root!.Name.Namespace;
            var rows=new List<string[]>();
            foreach(var row in doc.Descendants(ns+"row").Take(15002)){
                ct.ThrowIfCancellationRequested();
                var list=new List<string>();
                foreach(var c in row.Elements(ns+"c")){
                    int idx=Col((string?)c.Attribute("r")??"");
                    if(idx>=128)continue;
                    while(list.Count<idx)list.Add("");
                    string v=c.Element(ns+"v")?.Value??"";
                    list.Add((string?)c.Attribute("t") switch{
                        "s"=>int.TryParse(v,out int i)&&i>=0&&i<strings.Length?strings[i]:"",
                        "inlineStr"=>Text(c),"e"=>"",_=>v
                    });
                }
                rows.Add(list.ToArray());
            }
            if(Table(rows," · "+Path.GetFileNameWithoutExtension(sheet.Name)) is {} t)yield return t;
        }
    }
}
