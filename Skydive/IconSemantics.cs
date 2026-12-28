namespace Skydive;

// One vocabulary for Windows accessibility names, SVG symbols, glyphs and local vision.
internal static class IconSemantics
{
    internal sealed record Icon(string Key,string Label,string Shape,string Glyphs,string[] Names);
    static Icon Define(string key,string label,string shape,string glyphs,string aliases)
        =>new(key,label,shape,glyphs,(aliases+"|"+key+"|"+label).Split('|').Select(Normalize).Where(v=>v.Length>0).Distinct().ToArray());
    internal static readonly Icon[] Items=[
        Define("send","Отправить","paper plane or send arrow to the right of a message input. Exclude share, forward, attach and record","✈➤➢➜🛩","самолетик|самолет|бумажный самолетик|стрелка отправки|стрелку отправки|отправку|отправь|sendmessage|submitmessage|paperplane|sendhorizontal|sendplane|отправить сообщение|message send"),
        Define("search","Поиск","magnifying glass, circular lens and a diagonal handle","🔍🔎⌕","лупа|лупу|увеличительное стекло|искать|найти|найди|find|find in page|magnifier|magnifyingglass"),
        Define("settings","Настройки","toothed gear with a hole in the centre","⚙⛭","шестерня|шестерню|шестеренка|шестеренку|параметры|настройку|gear|cog|preferences|optionssettings"),
        Define("attach","Прикрепить","paperclip beside the compose box. Not send","📎🖇","скрепка|скрепку|вложение|вложения|прикрепи|добавить файл|прикрепить файл|attachfile|paperclip|attachment|addattachment"),
        Define("mic","Микрофон","microphone for voice input, without a slash","🎙🎤","микрофончик|диктовка|голосовое сообщение|голосовой ввод|записать голосовое|microphone|voiceinput|voicemessage|recordvoice"),
        Define("mute","Без звука","speaker with a slash or cross","🔇","отключить звук|заглушить|volumeoff|volumemute|speakerxmark|volumex"),
        Define("sound","Звук","speaker with sound waves","🔊🔉","динамик|звук|громкость|включить звук|volume|volume2|volumeup|speaker|unmute"),
        Define("play","Воспроизвести","single filled triangle pointing to the right inside a media player","▶►⏵","играть|запустить|включить|плей|треугольник|проигрывание|воспроизведение|продолжить просмотр|playvideo|startplayback|playcircle"),
        Define("pause","Пауза","two parallel vertical bars inside a media player","⏸","поставить на паузу|паузу|две палочки|две полоски|две вертикальные полоски|pausevideo|pausecircle"),
        Define("nexttrack","Следующий трек","triangle pointing right with a stop bar","⏭","следующее видео|пропустить трек|следующая песня|skipnext|skipforward|nextvideo|tracknext|stepforward"),
        Define("prevtrack","Предыдущий трек","triangle pointing left with a stop bar","⏮","предыдущее видео|предыдущая песня|skipprevious|skipback|previousvideo|trackprevious|stepbackward"),
        Define("fullscreen","Во весь экран","outward facing corners of the expand view control","⛶","полный экран|на весь экран|развернуть плеер|полноэкранный режим|expand|enterfullscreen|maximize2"),
        Define("close","Закрыть","two diagonal lines forming an X","✕×✖❌╳","крестик|крест|икс|закрыть окно|закрыть вкладку|dismiss|closewindow|closetab|xmark"),
        Define("check","Готово","single checkmark or tick","✓✔☑","галочка|галочку|выполнено|готов|применить|done|ready|checkmark|tick|checkcircle"),
        Define("reload","Обновить","curved circular arrow or two rotating arrows, not undo","↻⟳🔄🔃","обновить страницу|обновление|перезагрузка|перезагрузить|круглая стрелка|стрелка по кругу|refresh|refreshcw|reloadpage|rotatecw"),
        Define("back","Назад","left navigation arrow or left chevron","←‹❮⬅⟵","обратно|стрелку влево|стрелка влево|стрелку назад|вернуться|goback|arrowback|backarrow|arrowleft|chevronleft|navigateback"),
        Define("forward","Вперёд","right navigation arrow or right chevron, not paper plane","→›❯➡⟶","далее|вперед|стрелку вправо|стрелка вправо|дальше|arrowright|chevronright|goforward|arrowforward|forwardarrow"),
        Define("undo","Отменить действие","curved left arrow on the editing toolbar","↶↩","отменить последнее действие|шаг назад|откатить|отменить ввод|rotateccw|historyundo"),
        Define("redo","Повторить действие","curved right arrow on the editing toolbar","↷↪","повторить ввод|повторить последнее действие|шаг вперед|historyredo"),
        Define("bookmark","Закладка","vertical ribbon with a V notch","🔖","закладку|сохранить на потом|добавить в закладки|в закладки|addbookmark|bookmarkplus|watchlater"),
        Define("favorite","Избранное","heart or five-point star","★☆⭐♥♡❤","сердечко|сердце|звезда|звездочка|звездочку|лайк|нравится|в избранное|добавить в избранное|star|heart|like|favourite|favorites|addtofavorites"),
        Define("more","Ещё","three dots, horizontal or vertical","…⋮⋯","три точки|три точки справа|троеточие|многоточие|дополнительно|другие действия|еще действия|kebab|ellipsis|ellipsisvertical|ellipsishorizontal|moreoptions|morevertical|morehorizontal|morevert|morehoriz|threedots"),
        Define("menu","Меню","hamburger with three parallel horizontal lines","☰≡","гамбургер|бургер|три полоски|три линии|главное меню|открыть меню|hamburger|bars|mainmenu|openmenu"),
        Define("download","Скачать","down arrow into a tray","⤓📥","загрузить файл|скачать файл|скачивание|стрелку вниз|downloadfile|arrowdowntoline"),
        Define("upload","Загрузить","up arrow out of a tray","⤒📤","загрузку|выгрузить файл|uploadfile|arrowuptoline"),
        Define("plus","Добавить","plus sign with horizontal and vertical strokes","+＋➕","плюс|плюсик|добавить элемент|add|pluscircle|create"),
        Define("minus","Уменьшить","single horizontal dash","−➖","минус|минусик|decrease|removeone"),
        Define("filter","Фильтр","funnel or horizontal adjustment sliders","∇","фильтры|фильтрация|воронку|воронка|filters|filterby|funnel|slidershorizontal|tune"),
        Define("share","Поделиться","three connected points or an arrow exiting a box, not send","","поделись|поделиться ссылкой|share2|iosshare"),
        Define("edit","Редактировать","diagonal pencil","✎✏","карандаш|карандашик|изменить|правка|редактирование|pencil|pencilline|squarepen"),
        Define("copy","Копировать","two overlapping rectangles","⧉","две страницы|скопировать|в буфер обмена|copytoclipboard|duplicate"),
        Define("bell","Уведомления","bell outline","🔔","колокольчик|оповещения|уведомление|notifications|alerts"),
        Define("home","Главная","house outline with a roof","⌂🏠","домой|домик|главная страница|house|homepage"),
        Define("camera","Камера","camera body with lens","📷","фотоаппарат|камеру|сделать фото|takephoto"),
        Define("profile","Профиль","user avatar outline","👤","аватарка|аватарку|аккаунт|пользователь|user|account|myaccount"),
        Define("image","Изображение","picture frame, sun and mountains","🖼","картинка|картинку|галерея|фотографии|photos|picture|gallery"),
        Define("reply","Ответить","bent arrow pointing left in the message actions","","ответ|ответ на сообщение|replymessage|messagereply"),
        Define("cart","Корзина покупок","shopping trolley or basket","🛒","корзину с товарами|корзина магазина|товары в корзине|shoppingcart|basket|shoppingbag"),
        Define("read","Отметить как прочитанное","mark this conversation as read, double tick, not send","","отметить прочитанным|отметить как прочитанным|прочитать|markasread|markread|markchannelread")
    ];
    internal static string Normalize(string s)=>Regex.Replace(s.ToLowerInvariant().Replace('ё','е'),@"[^\p{L}\d]","");
    static readonly Dictionary<string,Icon> Names=Items.SelectMany(x=>x.Names.Select(n=>(n,x))).DistinctBy(t=>t.n).ToDictionary(t=>t.n,t=>t.x);
    internal static Icon? Resolve(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>159)return null;
        string raw=value.Trim().TrimEnd('\ufe0f');
        if(raw=="...")return Names["more"];
        if(raw.Length<=2&&raw.EnumerateRunes().Count()==1&&Items.FirstOrDefault(x=>x.Glyphs.Contains(raw,StringComparison.Ordinal)) is {} g)return g;
        string key=Normalize(raw);
        if(Names.TryGetValue(key,out var icon))return icon;
        var reduced=Regex.Replace(key,@"^(?:(?:на|по)?кнопк[аеиуы]|значок|иконк[ауеии]|иконкус|нажмина|кнопкус|кнопочк[ауе]|btn|button|icon|ico|svg|symbol|lucide|materialsymbols|tabler|fas|mdi|toolbar|фигурк[ау]|изображени[ем])+(?:ввиде|со|с(?=самолет|шестерен|лупой|тремя))?|(?:button|btn|icon|glyph|toolbutton|action|outlined|outline|solid|fill|filled|svg)+$","");
        if(Names.TryGetValue(reduced,out icon))return icon;
        return reduced switch{
            "самолетиком" or "самолетом" or "ввидесамолетика"=>Names["send"],
            "шестеренкой" or "шестерней"=>Names["settings"],
            "лупой"=>Names["search"],"тремяточками"=>Names["more"],
            "крестиком"=>Names["close"],"плюсиком"=>Names["plus"],"сердечком"=>Names["favorite"],
            _=>null
        };
    }
    internal static Icon? FromControl(Hit h)
    {
        // An explicit semantic label has precedence over decorative class names.
        var icon=Resolve(h.Name);
        if(icon!=null)return icon;
        if(!string.IsNullOrWhiteSpace(h.Name)&&Regex.IsMatch(h.Name,@"\p{L}{3,}")&&!Regex.IsMatch(h.Name,@"^(button|кнопка|icon|image|svg)$",Language.I))return null;
        return Resolve(h.Hint)??Resolve(h.Id)??Resolve(h.IconClass);
    }
    internal static string Describe(string s)=>Resolve(s) is {} icon?
        s+". Icon may be unlabeled. Look for "+icon.Shape+". Distinguish it from similar controls by toolbar and adjacent fields. If there are multiple plausible matches, report not found.":s;
}
