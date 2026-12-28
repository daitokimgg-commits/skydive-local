using System.Windows;
namespace Skydive;
internal sealed partial class Agent
{
    internal sealed record Kit(string Title,string Aliases,params string[] Labels);
    internal static readonly Kit[] Gear=[
        new("АК-47",@"ак[ -]?47|калаш(?:ник[оа]в)?(?:[ау]|ом)?|калашик|ака|ак|ak[ -]?47","АК-47","AK-47","AK47"),
        new("AWP",@"авп|авик[ау]?|авэпэ|слона?|awp","AWP","авп"),
        new("M4A1-S",@"эм(?:ку|ка|очка) с глушителем|эмку с глушаком|[mм]4[аa]1[ -]?[sс]|эм один эс","M4A1-S","М4А1-S","М4А1-С"),
        new("M4A4",@"[mм]4[аa]4|эмк[ау] без глушителя","M4A4","М4А4"),
        new("M4",@"эмк[уа]|мк[ау]|эмочку|эм четыре|[mм]4","M4A1-S","М4А1-S","М4А1-С","M4A4","М4А4"),
        new("Desert Eagle",@"дигл[а]?|д[еи]зерт ?игл|deagle|desert eagle","Desert Eagle","Дезерт Игл"),
        new("SSG 08",@"мух[ау]|скаут|ssg ?0?8|ссг","SSG 08","ССГ 08"),
        new("Galil AR",@"галил(?:ь|ку)?|галиль|galil(?: ar)?","Galil AR","Галиль"),
        new("FAMAS",@"фамас|famas","FAMAS","ФАМАС"),
        new("MP9",@"мп ?9|mp ?9","MP9","МР9"),
        new("MAC-10",@"мак[ -]?10|мак десять|mac[ -]?10","MAC-10","МАК-10"),
        new("P90",@"петух[а]?|пэ девяносто|[pрп] ?90","P90","Р90"),
        new("P250",@"[pрп] ?250","P250","Р250"),
        new("Броня и шлем",@"(?:броню|армор|бронежилет) (?:и шлем|со шлемом)|полный армор|фулл? (?:броню|армор)|шлем","Бронежилет + шлем","Бронежилет и шлем","Kevlar + Helmet","Kevlar & Helmet","Kevlar Helmet","Шлем"),
        new("Бронежилет",@"броник[а]?|брон(?:ежилет|ю|ь|я)|армор|kevlar","Бронежилет","Kevlar","Kevlar Vest"),
        new("Световая",@"фл[еэ]шк[уаи]|светов(?:ая|ую)|фл[еэ]х[уиа]|flash(?:bang)?","Световая граната","Световая","Flashbang"),
        new("Дымовая",@"дым(?:овух[уа]|ов(?:ая|ую))?|смок[а]?|smoke","Дымовая граната","Дымовая","Smoke Grenade","Smoke"),
        new("Осколочная",@"ха[еэ]шк[уа]|х[ае]е|осколочн(?:ая|ую)|грен[ау]|he grenade","Осколочная граната","Осколочная","HE Grenade","High Explosive Grenade"),
        new("Молотов",@"молик[а]?|молотов[а]?|зажигательн(?:ая|ую)|molotov","Молотов","Коктейль Молотова","Molotov","Incendiary Grenade","Зажигательная граната"),
        new("Набор сапёра",@"дефуз(?:[ыа]| кит)?|щипц[ыа]|набор сапера|дифуза?|киты|кусачки","Набор сапёра","Набор для обезвреживания","Defuse Kit")
    ];
    const string Strike=@"\b(?:cs[ :.-]?(?:2|go)?|кс(?:[ -]?(?:2|го|два|очка|ку|ке))?|ка[эе]с(?:ке|ку| (?:два|го))?|контр[ -]?страйк\w*|counter[ -]?strike(?: 2)?)\b";
    internal static Kit[] ParseKit(string s){
        var batch=new List<(int Order,Kit K)>();
        s=s.ToLowerInvariant().Replace('ё','е');
        foreach(var k in Gear){
            string r=@"\b(?:"+k.Aliases+@")\b";var m=Regex.Match(s,r);
            if(!m.Success)continue;batch.Add((m.Index,k));s=Regex.Replace(s,r,x=>new string(' ',x.Length));
        }
        return batch.OrderBy(x=>x.Order).Select(x=>x.K).Take(9).ToArray();
    }
    internal static GameIntent? ParseLobby(string s){
        if(Regex.IsMatch(s,@"\b(?:не|никогда|зачем|почему|объясни|сообщение|напиши|скажи|покажи как|расскажи|оплати|корзин\w*|мыш[ьикуа]\w*|клавиатур\w*|наушник\w*|гарнитур\w*|монитор\w*|рубл\w*|купить игру|торгов\w* площадк\w*|скин\w*|маркет\w*|озон\w*|кейс\w*|робукс\w*|донат\w*|за реальные)\b|[₽€]|https?://"))return null;
        bool cs=Regex.IsMatch(s,Strike);
        string body=Regex.Replace(s,@"\b(?:(?:в|на|для|из) )?"+Strike, " ").Trim(' ','.',',','?');
        var invite=Regex.Match(body,@"\b(?:пригласи|пригласить|инвайтни|инвайт|зови|позови|закинь|приглашай|кинь инвайт|кинь приглашение|пошли инвайт|добавь)\b\s+(.+)$");
        if(invite.Success&&(cs||Regex.IsMatch(body,@"\b(?:в (?:мое |мою |наше |нашу )?(?:лобби|пати|команду|группу в игре|отряд|игру)|инвайтни)\b"))){
            string user=Regex.Replace(invite.Groups[1].Value,@"\b(?:мне|нашего|друга|подругу|игрока|ко мне|к нам|сюда|в (?:мою |нашу |наше |мое )?(?:команду|пати|отряд|группу в игре|игру|лобби)|с ником|по нику|по имени|пожалуйста)\b"," ").Trim(' ','«','»','@',',','"');
            if(Regex.IsMatch(user,@"^(?:моих |всех )?(?:ребят|друзей|тиммейтов|дружбанов)$"))user="";
            return new("invite",user);
        }
        if(Regex.IsMatch(body,@"^(?:(?:ты|там|теперь|мне|за меня|в игре|на раунд|в этом раунде|сейчас)[, ]+)*(?:купи|купить|закупи(?:сь)?|закуп(?:ка|иться)?|сделай закуп|закупай|возьми|закупись на|открой закуп\w*|открой меню покупок)\b")&&
            (cs||Regex.IsMatch(body,@"закуп|на раунд|в игре|меню покупок|мне авик|калаш|дигл|бронежилет|ак[ -]?47|awp|эмку|смок|хаешку|молик|m4a|дефуз")))return new("buygame",body);
        if(Regex.IsMatch(s,@"\b(?:в (?:роблоксе|игре|плейсе)|внутри (?:игры|плейса)|в roblox|роблокс(?=,? (?:нажми|жми|нажать|кликни|выбери|прожми|открой меню)))\b")){
            var verbal=Regex.Match(s,@"\b(?:нажми|жми|нажать|кликни|выбери|прожми|открой)\s+(?:на |по )?(?:кнопку |меню )?(.+)");
            if(verbal.Success){
                var value=Regex.Replace(verbal.Groups[1].Value,@"(?:\s+в (?:игре|плейсе|роблоксе|roblox))+$","").Trim('«','»','"',' ');
                if(!Regex.IsMatch(value,@"(?:роблокс|roblox|плейс|игру|карту)")&&value.Length is >0 and <48&&!Regex.IsMatch(value,@"приня|матч|катк|героя|персонажа|куп|обмен|согла|продат|друз|gift|торгов|трейд|trade|robux|pay|buy|accept|магазин|удал|код|програм|установ|скач"))return new("menu",value);
            }
        }
        return null;
    }
    static bool IsCS(Target w)=>w.Exe.Equals("cs2",StringComparison.OrdinalIgnoreCase)||w.Exe.Equals("csgo",StringComparison.OrdinalIgnoreCase);
    internal static string[] GameLabels(string s)=>Catalog.Key(s) switch{
        "играть" or "старт" or "начать" or "запуск" or "плей" or "play"=>["Play","Играть","Начать","Start","Play game","Старт"],
        "дальше" or "продолжить" or "продолжай"=>["Continue","Продолжить","Далее","Next"],
        "пропустить" or "скип" or "скипнуть"=>["Skip","Пропустить","Skip tutorial","Пропустить обучение"],
        "появиться" or "возродиться" or "респавн"=>["Spawn","Respawn","Возродиться","Появиться"],
        "инвентарь"=>["Инвентарь","Inventory","Backpack","Рюкзак"],
        "настройки"=>["Настройки","Settings","Options"],
        "машины" or "автомобили"=>["Машины","Автомобили","Cars","Vehicles"],
        "гараж"=>["Гараж","Garage"],
        "войти" or "зайти"=>["Войти","Join","Присоединиться"],
        "экипировать" or "надеть"=>["Equip","Надеть","Экипировать"],
        "назад"=>["Back","Назад","Вернуться"],
        "закрыть"=>["Close","Закрыть"],
        _=>[s]
    };
}
