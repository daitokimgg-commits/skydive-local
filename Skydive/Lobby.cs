using System.Windows;
namespace Skydive;
internal sealed partial class Agent
{
    internal sealed record GameMark(string Text,Point At);
    internal static bool BlockGame(IEnumerable<GameMark> marks)=>marks.Any(r=>Regex.IsMatch(r.Text,@"\b(?:лицензия|условия (?:игры|лицензии|использования)|принять (?:покупку|условия|соглашение)|подтвердить (?:заказ|покупку|обмен)|confirm purchase|оплатить|платеж|платёж|пополнить|покупка предмета|купить робуксы|количество robux|реальные деньги|real money|purchase|buy robux|license agreement|cookies|place order|confirm trade|trade offer|принять обмен|античит|captcha)\b|[₽€]|R\$",RI));
    internal static bool BuyPanel(IEnumerable<GameMark> marks)
    {
        string text=string.Join(" ",marks.Select(m=>m.Text)).ToLowerInvariant().Replace('ё','е');
        return !BlockGame(marks)&&(Regex.IsMatch(text,@"время (?:на |для )?покупки|осталось (?:времени )?на закупку|buy time|buy menu|время закупки|меню покупок|возврат покупки")||
            Regex.Matches(text,@"пистолеты|снаряжение|винтовки|средний класс|гранаты|equipment|rifles|mid-tier|grenades|pistols").Cast<Match>().Select(m=>m.Value).Distinct().Count()>=2);
    }
    static string TagGame(string s)=>Catalog.Key(Regex.Replace(s,@"^(?:\$\s*\d[\d, ]*|\[\d\])\s*|\s*(?:\$\s*\d[\d, ]*|\(\d+\)|\[\d\]|\d+ ?сек\.?)$","")).Trim();
    internal static GameMark? ExactGame(IEnumerable<GameMark> marks,string[] names,bool nick=false){
        string Key(string t)=>nick?t.Trim().TrimStart('@').ToLowerInvariant():TagGame(t);
        var wanted=names.Select(Key).Where(x=>x.Length>=2).Distinct().ToHashSet();
        GameMark? match=null;
        foreach(var m in marks.Where(m=>wanted.Contains(Key(m.Text)))){
            if(match!=null&&(m.At-match.At).Length>24)return null;
            match??=m;
        }
        return match;
    }
    async Task<GameMark[]> GameRead(Target w,CancellationToken ct,bool english=false)
    {
        CheckFront(w);var eye=await Observe(w,ct);if(eye==null)return [];
        var rect=Rect.Intersect(w.Bounds,eye.Desktop);
        if(rect.Width<200||rect.Height<120)return [];
        var items=await eye.Labels(rect,false,false,english).WaitAsync(TimeSpan.FromSeconds(5),ct);
        CheckFront(w);
        return items.Where(t=>Win.Exposed(w,t.At)).Select(t=>new GameMark(t.Text,t.At)).ToArray();
    }
    async Task<(GameMark[] List,GameMark? Target,bool Latin)> GameLook(Target w,string[] names,CancellationToken ct,bool nick=false)
    {
        var set=new List<GameMark>();bool en=names.All(n=>!Regex.IsMatch(n,@"[а-яё]",RI));
        for(int i=0;i<2;i++){
            var items=await GameRead(w,ct,en);set.AddRange(items);
            if(BlockGame(set))return (set.ToArray(),null,en);
            var target=ExactGame(items,names,nick);
            if(target!=null)return (set.ToArray(),target,en);
            en=!en;
        }
        return (set.ToArray(),null,en);
    }
    async Task<bool> TapGame(Target w,GameMark target,bool latin,string action,CancellationToken ct,bool buying=false,bool nick=false)
    {
        CheckFront(w);
        if(guide){await Travel(w,target.At,true,ct);return true;}
        await YieldToUser(w,ct);
        var start=Win.Mouse;
        await pointer.MoveAsync(start,target.At,action,false,ct,null,prefs.ReducedMotion);
        if((Win.Mouse-start).Length>6||Win.Down(1)||Win.Down(2))throw new OperationCanceledException();
        var now=await GameRead(w,ct,latin);
        var still=ExactGame(now,[target.Text],nick);
        if(still==null||(target.At-still.At).Length>13||BlockGame(now)||buying&&!BuyPanel(now))return false;
        ct.ThrowIfCancellationRequested();CheckFront(w);
        if((Win.Mouse-start).Length>6||!Win.Exposed(w,still.At)||Win.Down(27)||Win.Down(1)||Win.Down(2))throw new OperationCanceledException();
        Win.SetCursorPos((int)Math.Round(still.At.X),(int)Math.Round(still.At.Y));await Task.Delay(65,ct);
        CheckFront(w);if((Win.Mouse-still.At).Length>4||!Win.Exposed(w,still.At)||Win.Down(1)||Win.Down(2)||Win.Down(27))throw new OperationCanceledException();
        Win.Send(new Win.Input{MouseFlags=2},new Win.Input{MouseFlags=4});
        await pointer.Pulse(PointerState.Press,action,130,ct);return true;
    }
    async Task<string> GameShop(Target w,GameIntent job,CancellationToken ct)
    {
        if(!IsCS(w))return "Открой окно Counter-Strike 2 для закупки.";
        var kit=ParseKit(job.Hero);
        bool automatic=kit.Length==0&&!Regex.IsMatch(job.Hero,"открой",RI)&&Regex.IsMatch(job.Hero,"закуп",RI);
        string plan="";
        if(!automatic&&kit.Length==0&&!Regex.IsMatch(job.Hero,"открой",RI))return "Не разобрал название снаряжения.";
        Progress("Ищу меню закупки");
        var scan=await GameRead(w,ct);
        if(BlockGame(scan))return "На экране нет безопасного меню раунда.";
        if(!BuyPanel(scan))scan=scan.Concat(await GameRead(w,ct,true)).ToArray();
        if(BlockGame(scan))return "Вижу другое окно покупки. Остановился.";
        var hud=ReadRound(scan,w.Bounds);
        if(!BuyPanel(scan)){
            if(automatic&&!hud.Practice&&hud.Cash>=0){
                return DescribeBuy(hud,ChooseBuy(hud))+" В сетевой игре выбираешь сам.";
            }
            if(guide)return "В игре стандартная клавиша закупки — B.";
            if(scan.Any(m=>Regex.IsMatch(m.Text,@"чат|написать|say to|chat|сообщение|консоль|console|поиск игры|поиск матча|инвентарь|информация об игре|торговая площадка",RI)))return "Сейчас открыто другое меню. Выведи на экран раунд.";
            await YieldToUser(w,ct);Hotkey(w,66);
            for(int i=0;i<6;i++){await Task.Delay(i==0?420:190,ct);scan=await GameRead(w,ct,i%2==1);if(BuyPanel(scan)||BlockGame(scan))break;}
        }
        if(!BuyPanel(scan))return "Не вижу меню закупки раунда. Проверь привязку B и зону закупки.";
        if(automatic){
            var menu=ReadRound(scan,w.Bounds);
            bool seesAK=ExactGame(scan,Gear[0].Labels)!=null;
            bool seesM4=ExactGame(scan,Gear[4].Labels)!=null;
            var state=hud with {
                Cash=hud.Cash>=0?hud.Cash:menu.Cash,
                Round=hud.Round>0?hud.Round:menu.Round,
                Left=hud.Left>=0?hud.Left:menu.Left,Right=hud.Right>=0?hud.Right:menu.Right,
                CT=hud.CT??menu.CT??(seesAK!=seesM4?(bool?)seesM4:null),
                Practice=hud.Practice||menu.Practice
            };
            if(state.Cash<0)return "Не вижу однозначный баланс игрока. Оставил деньги на раунд.";
            if(hud.Cash>=0&&menu.Cash>=0&&hud.Cash!=menu.Cash)return "Баланс изменился. Остановил закупку.";
            var choice=ChooseBuy(state);
            plan=DescribeBuy(state,choice)+" ";
            if(!state.Practice)return plan+"Автозакуп доступен в локальной тренировке с ботами.";
            if(state.Round<=0||state.Left<0||state.Right<0||state.Round!=state.Left+state.Right+1)
                return plan+"Не смог сверить раунд со счётом, покупку не начинал.";
            if(state.CT==null&&state.Cash>=1700)return plan+"Не удалось определить сторону, покупку не начинал.";
            kit=choice.Items;
            if(kit.Length==0)return plan;
        }
        if(kit.Length==0)return "Открыл меню закупки.";
        List<string> chosen=[],missing=[];
        foreach(var item in kit){
            Progress("Закупка · "+item.Title);
            var row=await GameLook(w,item.Labels,ct);
            if(!BuyPanel(row.List))break;
            if(row.Target==null){missing.Add(item.Title);continue;}
            if(!await TapGame(w,row.Target,row.Latin,item.Title,ct,true)){missing.Add(item.Title);break;}
            if(guide)return "Вот "+item.Title+".";
            chosen.Add(item.Title);await Task.Delay(170,ct);
        }
        string[] skipped=kit.Select(i=>i.Title).Except(chosen).ToArray();
        return plan+(chosen.Count>0?"В меню нажал · "+string.Join(", ",chosen)+". ":"")+(skipped.Length>0?"Не выбрал · "+string.Join(", ",skipped)+".":"")+" Покупку по инвентарю не проверял.";
    }
    async Task<string> Lobby(Target w,GameIntent job,CancellationToken ct)
    {
        if(job.Kind=="buygame")return await GameShop(w,job,ct);
        bool friend=job.Kind=="invite";
        string[] wanted=friend?[job.Hero]:GameLabels(job.Hero);
        Progress(friend?"Ищу игрока · "+job.Hero:"Ищу · "+job.Hero);
        var row=await GameLook(w,wanted,ct,friend);
        if(BlockGame(row.List))return "Вижу оплату, условия или обмен. Остановился.";
        if(friend&&row.Target==null&&!guide){
            var menu=await GameLook(w,["Друзья","Список друзей","Friends","Friends list"],ct);
            if(menu.Target!=null&&await TapGame(w,menu.Target,menu.Latin,"Друзья",ct)){
                await Task.Delay(450,ct);row=await GameLook(w,wanted,ct,true);
            }
        }
        if(row.Target==null)return friend?"В видимом списке нет одного точного совпадения с ником «"+job.Hero+"». Уточни ник или разверни список друзей.":"Не вижу однозначной кнопки «"+job.Hero+"» в игре.";
        if(!await TapGame(w,row.Target,row.Latin,friend?"Игрок":job.Hero,ct,nick:friend))return "Цель сместилась, не нажимал.";
        if(guide)return "Показываю «"+row.Target.Text+"».";
        if(!friend)return "Нажал «"+row.Target.Text+"» в "+w.Exe+".";
        await Task.Delay(390,ct);
        string[] labels=["Пригласить в лобби","Пригласить в команду","Пригласить в группу","Пригласить играть","Invite to lobby","Invite to party","Invite to game","Invite to squad"];
        var invite=await GameLook(w,labels,ct);
        if(invite.Target==null||ExactGame(invite.List,[job.Hero],true)==null&&!invite.List.Any(t=>string.Equals(t.Text.Trim(),job.Hero,StringComparison.OrdinalIgnoreCase)))return "Выбрал игрока. Не вижу рядом ника и кнопки приглашения в лобби.";
        if((invite.Target.At-row.Target.At).Length>Math.Min(620,w.Bounds.Width*.53))return "Не удалось связать кнопку приглашения с выбранным игроком.";
        if(!await TapGame(w,invite.Target,invite.Latin,"Приглашаю",ct))return "Меню изменилось. Приглашение не отправлял.";
        await Task.Delay(350,ct);
        var after=await GameRead(w,ct,invite.Latin);
        return after.Any(m=>Regex.IsMatch(m.Text,"приглашение отправлено|приглашен|приглашён|invite sent|invited",RI))?"Игра показала отправку приглашения · "+job.Hero+".":"Нажал приглашение для "+job.Hero+". Игра не показала статус, повторять не буду.";
    }
}
