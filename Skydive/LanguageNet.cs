using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
namespace Skydive;

// Local ruBERT, trained on invented requests. The subject is always a span of the original request.
internal sealed class LanguageNet
{
    internal sealed record Decision(string Kind,double Score,string Subject);
    static readonly Lazy<LanguageNet> Instance=new(()=>new());
    readonly InferenceSession session;
    readonly Dictionary<string,int> vocab=new(StringComparer.Ordinal);
    readonly string[] labels;
    static readonly Regex Token=new(@"[\p{L}\p{M}\d]+|[^\s]",RegexOptions.Compiled);
    LanguageNet(){
        string file(string ext)=>Path.Combine(AppContext.BaseDirectory,"Assets","intent."+ext);
        int i=0;
        foreach(var word in File.ReadLines(file("vocab")))vocab[word]=i++;
        labels=File.ReadAllLines(file("labels"));
        using var opts=new SessionOptions{IntraOpNumThreads=2,InterOpNumThreads=1,ExecutionMode=ExecutionMode.ORT_SEQUENTIAL};
        opts.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
        session=new InferenceSession(file("onnx"),opts);
    }
    internal static string? Error;
    internal static Decision Read(string input){
        try{return Instance.Value.Predict(input);}
        catch(Exception e){Error=e.GetBaseException().Message;return new("other",0,"");}
    }
    Decision Predict(string input){
        var ids=new List<long>{2};
        var spans=new List<(int A,int B)>{(-1,-1)};
        foreach(Match token in Token.Matches(input.ToLowerInvariant().Replace('ё','е'))){
            int start=0,prior=ids.Count;
            string w=token.Value;
            if(w.Length>100)return new("other",0,"");
            while(start<w.Length){
                int end=w.Length,id=1;
                while(end>start&&!vocab.TryGetValue((start==0?"":"##")+w[start..end],out id))end--;
                if(end==start){
                    ids.RemoveRange(prior,ids.Count-prior);spans.RemoveRange(prior,spans.Count-prior);
                    id=1;start=0;end=w.Length;
                }
                ids.Add(id);spans.Add((token.Index+start,token.Index+end));start=end;
                if(ids.Count>47)return new("other",0,"");
            }
        }
        ids.Add(3);int n=ids.Count;
        NamedOnnxValue Input(string k,long[] values)=>NamedOnnxValue.CreateFromTensor(k,new DenseTensor<long>(values,new[]{1,n}));
        using var result=session.Run(new[]{Input("ids",ids.ToArray()),Input("mask",Enumerable.Repeat(1L,n).ToArray())});
        var intent=result.First().AsTensor<float>().ToArray();
        var slot=result.Last().AsTensor<float>().ToArray();
        var best=intent.Max();var score=1/intent.Sum(x=>Math.Exp(x-best));
        int a=-1,b=-1;
        for(int p=1;p<n-1;p++){
            if(slot[p*2+1]>slot[p*2]){if(a<0)a=spans[p].A;b=spans[p].B;}
            else if(a>=0)break;
        }
        return new(labels[Array.IndexOf(intent,best)],score,a<0?"":input[a..b].Trim(' ','.',',','«','»','!','?','"'));
    }
    internal static bool IsQuestion(string s)=>Regex.IsMatch(s,@"^(?:а |ну )*(?:если (?!найд[её]т|появится (?:катка|матч|игра))|что будет|как (?!только|найд|появ|будет готов)|(?:расскажи|объясни|скажи) (?:мне )?(?:как|что|зачем|когда)|почему |зачем |можно ли |(?:ты )?умеешь ли |представь |не (?!дороже|дешевле|спеши|торопись)|никогда |ни в коем случае )",Language.I);
    internal static string Resolve(string raw,string line,Decision d){
        if(d.Score<.73||d.Subject.Length is <2 or >110||IsQuestion(line)||!raw.Contains(d.Subject,StringComparison.OrdinalIgnoreCase)||
           Regex.IsMatch(line,@"\b(?:вместо|кроме|потом|затем|сначала|не надо|передумал|не смей|не нужно|не хочу|не открывай|не нажимай|не запускай|не надо|отмени|напиши|отправь|передай|сообщени\w*|скажи|придумай)\b",Language.I))return line;
        bool Has(string r)=>Regex.IsMatch(raw,r,Language.I);
        var t=d.Subject;
        // Never clip word pieces or lose spatial qualifiers / additional clauses.
        int offset=raw.IndexOf(t,StringComparison.OrdinalIgnoreCase);
        int end=offset+t.Length;
        if(offset>0&&char.IsLetterOrDigit(raw[offset-1])||end<raw.Length&&char.IsLetterOrDigit(raw[end]))return line;
        if(d.Kind is "point" or "press"){
            var button=Regex.Match(line,@"^(?:покажи(?: мне)?(?: курсором)? где|подсвети|укажи где|где(?: на (?:мониторе|экране))?|тапни|ткни|прожми|щ[её]лкни|клацни|жмакни|тыкай)\s+(?:(?:по|на|тут|здесь|там|мне|в)\s+)*(?:(?:кнопк[уае]|значк[уе])\s+)?(.+)$",Language.I);
            if(button.Success)t=button.Groups[1].Value.Trim(' ','.','?');
            else if(!Regex.IsMatch(raw[end..],@"^[.!?\s]*$"))return line;
        }
        else if(!Regex.IsMatch(raw[end..],@"^(?: за меня| пожалуйста| плиз| сейчас| мне|[.,!?\s])*$",Language.I))return line;
        string? prefix=d.Kind switch{
            "open" when !Has(@"\b(?:открой|запусти|зайди в|включи|вкладк\w*|папк\w*|треки?|песн\w*|вид[ео]\w*|переключи|роблокс\w*|roblox)\b")&&Has(@"\b(?:открыл|запустил|открыть|открывай|закинешь|вруб\w*|запуск\w*|нужно|надо|хочу|выведи|погнали|войти|покажешь|попасть|загрузи|вытащи|запустишь|откроешь|подруби|врубай|перекинь|стартуй|стартани|го)\b")=>"открой ",
            "press" when d.Score>.88&&Has(@"^(?:(?:ты |а |ну |можешь |давай |пожалуйста |плиз |мне )+)?(?:тапн|клацн|жмакн|прожм|ткн|щелкн|тыкан|нажал бы|надав|кликнул)")&&!Has("отправ|купить|оплат|подтверд|удал|заказ|закры|перевод|подпис")=>"нажми ",
            "point" when Has(@"где|укажи|покаж|подсвет|отыщ")&&!Has(@"на карте|на сайт|находится|город|улиц|магазин")=>"покажи где ",
            "web" when Has(@"загугл|погугл|гуглан|пробей в сети|отыщи в сети|пошар|найди в сети")&&!Has(@"откро|открой|сравни|сайт|новости|погод")=>"поищи в интернете ",
            "art" when !Has("красив|реалист|цветн|стиле|набросок|акварел|пастел")&&Has(@"изобрази|набросай|накинь эскиз|срисуй|рисани|нарисуешь|зарисуй|рисунок|набросок")&&Language.Drawing(line)==null&&!Has("деталь|быстр|подроб|кист|пейнт|paint")=>"нарисуй ",
            "hero" when Has(@"пик|залоч|лочни|возьми геро")=>"выбери героя ",
            _=>null
        };
        return prefix==null||Catalog.Key(line)==Catalog.Key(t)?line:prefix+t;
    }
}
