namespace Skydive;

internal sealed record Draft(string App,string Person,string Body,string Subject,bool Current=false,bool Replace=false,bool Send=false,bool FromNotice=false);
internal static class MessageParser
{
    const RegexOptions I=Language.I;
    const string Apps=@"(?<![\p{L}\d@.])(?:тел[еи]гр[ао]м{1,2}(?:чик|ку|е|у|а)?|теле[гж](?:к?[еауи])|т[ .-]?г|т[эе] ?г[эе]|telegram(?: desktop)?|telega|tg|д[иыe]скор[дт](?:ик)?[еуа]?|д[ .-]?с|дэ ?эс|discord|дис|джи[ -]?м[эе]йл(?:е)?|гм[эе]йл(?:е)?|gmail|почт[аеуы]|почтовый ящик|аутлук[еа]?|outlook|e-?mail|имейл|м[еэ]йл)(?![\p{L}\d.]\w)";
    const string Compose=@"(?:дай знать|пиши|напи(?:ши|сать|шем|шешь)|черк(?:ни|нуть)|настрочи|отпиши(?:сь)?|напечатай|состав(?:ь|ить)|сформулируй|набери|ответь|отправ(?:ь|ить)|скинь|отошли|пошли|кинь|передай|сообщи|сделай|подготовь|создай|запиши|скинуть|набрать|отстучи|перешли)";
    const string Thing=@"(?:смс|месседж|мес[еэ]дж|сообщени[еяю]|сообщеньице|сообщуху|сообщенку|письм[оа]|письмецо|личку|личные сообщения|черновик(?: письма)?|ответ|лс|текст сообщения)";
    internal static string WithoutChannel(string s)=>Regex.Replace(s,@"\s*(?:(?:в|через|по|на)\s+)?"+Apps+@"\s*"," ",I).Trim();
    internal static string Channel(string raw)
    {
        var match=Regex.Match(raw,Apps,I);if(!match.Success)return "";
        string k=Catalog.Key(match.Value);
        if(k is "tg" or "тг" or "telegramdesktop"||k.StartsWith("тел")||k.StartsWith("tele"))return "Telegram";
        if(k.StartsWith("д")&&!k.StartsWith("дж")||k=="discord")return "Discord";
        return k is "gmail" or "джимейл" or "гмейл" or "джимэйл"?"Gmail":"Outlook";
    }
    internal static string Plain(string text)=>text.Trim(' ','«','»','"','“','”','\'','\n','\r');
    internal static string ToName(string s)
    {
        s=Regex.Replace(s,@"^(?:для|к|у|моему|моей|мне|пользователю|своему|подруге|другу|человеку|на имя|контакту|по имени|в чат с|в чат|в группу|в личку|ник|нику|получатель|кому|на адрес|по адресу)\s+","",I);
        return Plain(s.Trim(' ',',','.',':',';','!','?','—'));
    }
    static string Body(string s)
    {
        s=Regex.Replace(s,@"^[,;\s:—-]*(?:(?:следующего содержания|со словами|вот (?:такое|что)|такое|сообщение|текст|скажи|напиши|мол|что|то что)[,:\s]+){0,3}","",I);
        return Plain(Regex.Replace(s,@"[,. ]+(?:но |только )?не отправляй[.?!]*$","",I));
    }
    internal static bool WantsSend(string input)
    {
        if(Regex.IsMatch(input,@"\b(?:не (?:надо )?(?:отправ\w*|посыла\w*|публику\w*)|без отправки|черновик\w*|только набери|просто напиши|как отправить)\b",I))return false;
        return Regex.IsMatch(input,@"^(?:(?:в|через|на|по)\s+"+Apps+@"[, ]+)?(?:(?:напиши|набери|подготовь|составь|пиши)(?: сообщение)?\s+и\s+)?(?:отправь|отправить|отошли|пошли|перешли|скинь|кинь|передай|сообщи|дай знать)\b|\s+(?:и|потом|затем) (?:сразу )?(?:отправь|отошли)(?: (?:его|это))?[.!?]*$",I);
    }
    internal static Draft? Parse(string raw)
    {
        string s=Language.Strip(raw);
        s=Regex.Replace(s,@"^(?:дай|давай дадим|передай)\s+(\S+)\s+знать\b","сообщи $1",I);
        s=Regex.Replace(s,@"^(?:(?:можно|давай|сейчас|сразу|быстренько)\s+)*(?:свяжись с|передай-ка|маякни|черкани|отправляй|кинь в личку)\s+((?:@[\w.]+|[а-яё]+[еюу])(?=\s|,|:|$))","сообщи $1",I);
        bool send=WantsSend(s);
        s=Regex.Replace(s,@"^(?:напиши|набери|подготовь|составь)(?: сообщение)?\s+и\s+(?:сразу )?(?:отправь|отошли)\s+","напиши ",I);
        s=Regex.Replace(s,@"[, ]+(?:и|потом|затем) (?:сразу )?(?:отправь|отошли)(?: (?:его|это))?[.!?]*$","",I);
        string app=Channel(s);
        bool hasThing=Regex.IsMatch(s,@"\b"+Thing+@"\b",I);
        bool verb=Regex.IsMatch(s,@"\b"+Compose+@"\b",I);
        bool current=Regex.IsMatch(s,@"\b(?:в (?:этот|текущий|открытый|выбранный) чат|в (?:этом|открытом|выбранном) чате|тут в чате|в чат сюда|в активный чат|в текущую переписку|в этот диалог|в открытый диалог)\b",I);
        if(!verb&&!Regex.IsMatch(s,@"^(?:сообщение|письмо|черновик)\b",I))return null;
        bool personal=Regex.IsMatch(s,@"^(?:напиши|черкни|напишем|отпиши|отправь|сообщи|передай|скинь|отошли|напиши-ка)\s+(?:для )?(?!(?:стих\w*|план\w*|песню|истори\w*|программ\w*|шутк\w*|привет|доброе|как|текст|фразу|мне|сюда|тут|в|на)\b)(?:@[\w.]+|[а-яё]{2,}(?:е|у|ю|ы|ой|ам|ям))(?=$|[\s,:!?])",I);
        if(!personal&&!hasThing&&app==""&&!current&&!Regex.IsMatch(s,@"^(?:черкни|напиши|передай|ответь|скинь|отпиши|сообщи)\s+[\p{L}@.]+(?:[,]?\s+(?:что|привет|доброе|как |добрый)|\s*[:«])",I))return null;
        if(Regex.IsMatch(s,@"^(?:как|почему|объясни|научи|покажи как|скажи как|не пиши|не надо)\b",I))return null;
        if(app==""&&Regex.IsMatch(s,@"\b(?:письмо|письмецо|письма)\b",I))app="Outlook";
        string text="",subject="",person="";
        var quote=Regex.Match(s,"[«“\"](.+?)[»”\"]",I);
        if(quote.Success){text=Plain(quote.Groups[1].Value);s=s.Remove(quote.Index,quote.Length);}
        var addr=Regex.Match(s,@"[\p{L}0-9._%+\-]+@[\p{L}0-9.\-]+\.[\p{L}]{2,}|(?<!\S)@[\p{L}0-9_.-]+",I);
        if(addr.Success)
        {
            person=addr.Value.TrimEnd('.');s=s.Remove(addr.Index,addr.Length);
            if(person.Contains('@')&&!person.StartsWith("@")&&app=="")app="Outlook";
        }
        var subj=Regex.Match(s,@"(?:с темой|тема|про тему|заголовок)\s*[: ]\s*([^,:;]+?)(?:,?\s+(?:текст|содержание)\b|:|;|,|$)",I);
        if(subj.Success){subject=ToName(subj.Groups[1].Value);s=s.Remove(subj.Index,subj.Length).Insert(subj.Index,":");}
        s=Regex.Replace(s,@"\b(?:в|через|на|по|из)\s+(?:приложении\s+|электронную\s+|мессенджере\s+|почту\s+(?=gmail))?(?="+Apps+")"," ",I);
        s=new Regex(Apps,I).Replace(s," ",1).TrimStart(' ',',');
        s=Regex.Replace(s,@"^(?:(?:открой|зайди|запусти|иди|включи|перейди|в|запускай|и|потом|там|теперь|давай|сначала|вот|мне|пожалуйста|на|нужно|я|бы|хотел|хочу|ты|чтобы|попрошу|а|другу|да)[,\s]+)*"+Compose+@"\b"," ",I);
        s=Regex.Replace(s,@"\b(?:в (?:этот|текущий|открытый|выбранный) чат|в (?:этом|открытом|выбранном) чате|тут в чате|в чат сюда|в активный чат|в текущую переписку|в этот диалог|в открытый диалог)\b"," ",I);
        s=Regex.Replace(s,@"\b(?:(?:в|на)\s+)?"+Thing+@"\b"," ",I);
        s=Regex.Replace(s,@"\s+"," ").Trim(' ',',','—');
        s=Regex.Replace(s,@"^(?:(?:на адрес|для|пользователю|контакту|моему|моей|знакомому|человеку|моему другу|другу|по имени|подруге|по адресу|в чат с|в чат|мне|на|в|там|и|ему|ей|с текстом|пожалуйста)[,\s]+)+","",I);
        if(person!=""||current){if(text=="")text=Body(s);}
        else
        {
            var sep=Regex.Match(s,@"\s*[:;—]\s*|,?\s+(?:что|то что|мол|со словами|с текстом|вот что|текст|скажи)\s+|,\s*|\s+(?=(?:привет|здравствуй|как дела|алло|доброе|добрый|приветик|салют|слушай|я|ты|мы|завтра|сегодня|пока|спасибо|буду|давай|пошли|подойди|го|хай|здорово|хочу|напомни|мне|пожалуйста|не|где)\b)",I);
            if(sep.Success)
            {
                person=ToName(s[..sep.Index]);if(text=="")text=Body(s[(sep.Index+sep.Length)..]);
            }
            else if(Regex.IsMatch(s,@"^(?:привет|спасибо|доброе|я |давай |хочу |здравствуйте|как дела|что )",I))
            {if(text=="")text=Body(s);}
            else
            {
                var pieces=s.Split(' ',2,StringSplitOptions.RemoveEmptyEntries);
                if(pieces.Length==2&&text.Length==0&&(!char.IsUpper(pieces[1][0])||pieces[1].Contains(' ')))
                {person=ToName(pieces[0]);text=Body(pieces[1]);}
                else person=ToName(s);
            }
        }
        if(Catalog.Key(person) is "в" or "на" or "кому" or "там" or "когонить" or "емy" or "ему" or "ей")person="";
        return new Draft(app,person,text,subject,current,Send:send);
    }
    internal static string[] Variants(string person)
    {
        var list=new List<string>{person};
        var key=Catalog.Key(person);
        var variants=key switch
        {
            "варюше" or "варе" or "варваре" or "варюшке" or "вареньке" or "варя" or "варюша" or "варвара"=>new[]{"Варя","Варюша","Варвара","Варюшка","Варенька","Varya","Varia","Varvara"},
            "кате" or "катюше" or "екатерине"=>new[]{"Катя","Катюша","Екатерина"},
            "диме" or "димке" or "дмитрию"=>new[]{"Дима","Дмитрий","Димка"},
            "саше" or "сане" or "александру"=>new[]{"Саша","Александр","Саня"},
            "сереге" or "сергею"=>new[]{"Сергей","Серёга"},
            "маме" or "мамке"=>new[]{"Мама"}, "папе"=>new[]{"Папа"},
            "леше" or "лексе" or "алексею"=>new[]{"Лёша","Алексей"},
            "егору"=>new[]{"Егор"}, "мише" or "михаилу"=>new[]{"Миша","Михаил"},
            "максу" or "максиму"=>new[]{"Макс","Максим"}, "маше" or "марии"=>new[]{"Маша","Мария"},
            "ване" or "ивану"=>new[]{"Ваня","Иван"}, "ане" or "анне"=>new[]{"Аня","Анна"},
            "жене"=>new[]{"Женя"}, "себе" or "мне"=>new[]{"Избранное","Saved Messages"}, _=>Array.Empty<string>()
        };
        list.AddRange(variants);
        if(!person.Contains(' ')&&key.Length>=4&&!person.StartsWith('@')&&Regex.IsMatch(person,@"^[а-яё]+$",I))
        {
            if(key.EndsWith('е')){list.Add(person[..^1]+"а");list.Add(person[..^1]+"я");}
            if(key.EndsWith('у'))list.Add(person[..^1]);
            if(key.EndsWith("ию"))list.Add(person[..^1]+"й");
        }
        if(person.Contains(' ')&&person.Split(' ',StringSplitOptions.RemoveEmptyEntries) is {Length:2} parts){
            var other=parts[1];
            if(Regex.IsMatch(other,@"(?:ову|еву|ину)$",I))other=other[..^1];
            if(Regex.IsMatch(other,@"(?:овой|евой|иной)$",I))other=other[..^2]+"а";
            list.AddRange(Variants(parts[0]).Take(7).Select(v=>v+" "+other));
        }
        if(!person.StartsWith("@")){
            foreach(var n in list.ToList()){
                if(Regex.IsMatch(n,@"^[а-яё]{3,}$",I))list.Add(Catalog.Latin(Catalog.Key(n)));
            }
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
