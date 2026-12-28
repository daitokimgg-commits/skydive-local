namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckMeaning()
    {
        var ptr=new SkyPointer();
        try
        {
            var a=new Agent(new Settings{Mode=WorkMode.Preview},ptr);
            int passed=0;
            var samples=new (string,string)[]{
                ("мне бы сейчас оказаться в дискорде","open"),
                ("чет я вообще не врубаюсь, что за ошибка тут выскочила","describe"),
                ("скажи там Максу через тележку, что я уже еду","draft"),
                ("хочется увидеть рыжего кота на скейте, сможешь такое изобразить","draw"),
                ("в каком году придумали мобильный телефон","chat"),
                ("давай-ка врубим блокнотик и туда впишем привет","open,type"),
                ("где тут плюсик, пальцем покажешь","point"),
                ("погугли-ка где взять новые обои для винды","search"),
                ("только не открывай пока дискорд, расскажи что это","chat")
            };
            foreach(var (input,expected) in samples)
            {
                var timer=Stopwatch.StartNew();
                var steps=await a.Interpret(input,default);
                string actual=string.Join(",",steps.Select(s=>s.Action));
                bool ok=actual==expected;if(ok)passed++;
                Note($"{(ok?"OK":"MISS")} {timer.ElapsedMilliseconds}ms · {input} → "+string.Join(" + ",steps.Select(s=>s.Action+" "+s.App+" "+s.Recipient+" "+s.Value)));
            }
            Note($"Free speech {passed}/{samples.Length}");Require(passed>=8,"free speech");
        }
        finally{ptr.Close();}
    }
}
