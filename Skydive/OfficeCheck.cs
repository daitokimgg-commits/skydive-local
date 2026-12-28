using System.IO.Compression;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task OfficeCheck()
    {
        using var limit=new CancellationTokenSource(480000);
        var ct=limit.Token;
        var a=new Agent(new Settings(),new SkyPointer());
        int failed=0;
        foreach(var (kind,line) in new[]{("excel","Составь таблицу в Excel расходы за день с диаграммой и итогом. Еда 580, такси 320, книги 740"),("word","Сделай доклад на 2 страницы с фото на тему Байкал"),("word","Сделай эссе про Байкал на три страницы по ГОСТу офлайн и PDF"),("slides","Подготовь презентацию про полярное сияние на 5 слайдов с фото и таблицей")}){
            try{
                var d=LanguageNet.Read(line);
                Require(Agent.OfficeKind(line,d)==kind,"route "+kind+" "+d.Kind);
                var (file,msg)=await a.MakeOffice(kind,line,ct,true);
                Note(file+" "+msg);
                using var zip=ZipFile.OpenRead(file);
                string Entry(string key){using var reader=new StreamReader(zip.GetEntry(key)!.Open());return reader.ReadToEnd();}
                Require(OfficeLook.FromSample(file).Font!="","sample "+kind);
                if(kind=="excel")Require(Entry("xl/worksheets/sheet1.xml").Contains("SUM(")&&Entry("xl/worksheets/sheet1.xml").Contains("1640")&&zip.Entries.Any(e=>e.FullName.StartsWith("xl/charts/chart")),"sum 1640 and graph");
                if(kind=="word")Require(Entry("word/document.xml").Contains("Байкал")&&zip.Entries.Any(e=>e.FullName.StartsWith("word/media/")),"picture and text");
                if(kind=="slides")Require(zip.Entries.Count(e=>Regex.IsMatch(e.FullName,@"^ppt/slides/slide\d+.xml$"))==5,"requested count");
                if(kind=="slides"){
                    string[] pages=Enumerable.Range(1,5).Select(i=>Entry("ppt/slides/slide"+i+".xml")).ToArray();
                    Require(pages.All(s=>!s.Contains('—'))&&pages.Skip(1).All(s=>s.Contains("p:transition"))&&pages.Any(s=>s.Contains("<a:tbl>"))&&pages.Count(s=>s.Contains("p:pic"))>=2,"transitions, 2 images, short dashes and native table");
                }
            }catch(Exception e){Note(e.ToString());failed++;}
        }
        string source="Необходимо отметить, что Иван проверил 27 образцов и не обнаружил дефектов.";
        var clean=await Editorial.Edit(a.Model,source,true,ct);Note(clean);
        Require(Editorial.Preserved(source,clean)&&!Editorial.Preserved(source,source.Replace("27","21"))&&!Editorial.Preserved(source,source.Replace("Иван","Олег"))&&!Editorial.Preserved(source,source.Replace("не обнаружил","обнаружил"))&&!clean.Contains("Необходимо отметить"),"editing guards");
        Require(failed==0,"all native apps");
    }
}
