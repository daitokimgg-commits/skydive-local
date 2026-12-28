namespace Skydive;

internal static partial class Diagnostics
{
    // One target per fresh process. Perform two calls in that same process with
    // the same inputs. Setup of test files, the WPF harness and TTS is excluded.
    static async Task Performance(string name)
    {
        var pointer=new SkyPointer();
        var cfg=new Settings{ReducedMotion=true};
        var a=new Agent(cfg,pointer){FileSandbox=Paths.Data("folder")};
        Directory.CreateDirectory(a.FileSandbox);
        File.WriteAllText(Path.Combine(a.FileSandbox,"manual.txt"),"fixture");
        var samples=name=="speech"?VoiceOut.TestAudio("Скай, нажми плюс"):[];
        SpeechModels? speech=null;
        using var limit=new CancellationTokenSource(30000);
        var ct=limit.Token;
        async Task<bool> Route(string query,string word)
        {
            var result=await a.Request(query,ct);
            return result.Contains(word,StringComparison.OrdinalIgnoreCase);
        }
        async Task<bool> Once()
        {
            switch(name)
            {
                case "speech":
                    speech??=new SpeechModels();
                    return speech.Decode(samples).Contains("плюс",StringComparison.OrdinalIgnoreCase);
                case "intent":
                    var decision=LanguageNet.Read("Открой блокнот");
                    return decision.Score>0&&LanguageNet.Error==null;
                case "file":return await Route("найди файл manual.txt","manual.txt")&&a.LastStep?.Success==true;
                case "volume":return await Route("какая громкость","%")&&a.LastStep?.Success==true;
                case "word":return await Route("Сделай доклад о Байкале","Сколько страниц")&&a.Waiting;
                case "slides":return await Route("Подготовь презентацию про космос","Сколько слайдов")&&a.Waiting;
                case "film":cfg.Mode=WorkMode.Preview;return await Route("найди фильм Дюна 2021","Дюна (2021)");
                case "anime":cfg.Mode=WorkMode.Preview;return await Route("найди аниме Attack on Titan 2 сезон 3 серия","Атака титанов");
                case "product":
                    var q=new ShopQuery(ShopSite.Ozon,"мышь g102",0,2000,false,false,false,false);
                    Agent.Offer Offer(string name,int id,decimal price)=>new(ShopSite.Ozon,new("https://www.ozon.ru/product/"+id,name,price,false,true));
                    var fits=Agent.Rank(q,[Offer("Мышь Logitech G1020",1,100),Offer("Мышь Logitech G102",2,1600),Offer("Мышь Logitech G102",3,2001)]);
                    return fits.Length==1&&fits[0].Product.title=="Мышь Logitech G102";
                case "clock":return await Route("который час","Сейчас");
                default:throw new InvalidOperationException("Unknown measurement");
            }
        }
        try
        {
            var elapsed=new List<double>();
            for(int i=0;i<2;i++)
            {
                a.ForgetRequest();
                var watch=Stopwatch.StartNew();
                bool ok=await Once();
                elapsed.Add(watch.Elapsed.TotalMilliseconds);
                Require(ok,"measured result "+name);
            }
            Paths.Save("measurement.json",new{name,cold=elapsed[0],warm=elapsed[1]});
        }
        finally{speech?.Dispose();pointer.Close();a.Media.Dispose();}
    }
}
