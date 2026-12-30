using System.Windows;

namespace Skydive;

internal sealed partial class Agent
{
    internal sealed record BuyInfo(int Cash,int Round,int Left,int Right,bool? CT,bool Practice);
    internal sealed record BuyChoice(string Strategy,Kit[] Items,int Spend);
    internal static BuyInfo ReadRound(IEnumerable<GameMark> marks,Rect screen)
    {
        // Read only the HUD and labelled values. Do not mistake shop prices,
        // a round clock or arbitrary numbers in chat for the player's balance.
        var cash=new HashSet<int>();int left=-1,right=-1,round=0;
        bool? ct=null;bool practice=false;
        List<(double x,int score)> scores=[];
        foreach(var mark in marks){
            double x=(mark.At.X-screen.Left)/screen.Width,y=(mark.At.Y-screen.Top)/screen.Height;
            if(x<0||x>1||y<0||y>1)continue;
            string line=mark.Text.Trim().ToLowerInvariant().Replace('ё','е');
            bool hud=y<.19;
            if((x<.26&&(y>.78||y<.22))||Regex.IsMatch(line,@"^(?:баланс|деньги|money|balance)\b")){
                var m=Regex.Match(line,@"^(?:(?:баланс|деньги|money|balance)[: ]*)?\$ *(\d{1,2}(?:[ ,.]?\d{3})?|\d{3})$");
                if(m.Success&&int.TryParse(Regex.Replace(m.Groups[1].Value,@"\D",""),out var n)&&n<=16000)cash.Add(n);
            }
            if(hud&&x is >.31 and <.69){
                var score=Regex.Match(line,@"^(?:(?:счет|score)[: ]+)?(\d{1,2})\s+[-:–]\s+(\d{1,2})$");
                if(score.Success){left=int.Parse(score.Groups[1].Value);right=int.Parse(score.Groups[2].Value);}
                if(x is >.39 and <.61&&Math.Abs(x-.5)>.012&&int.TryParse(line,out int s)&&s is >=0 and <=30)scores.Add((x,s));
            }
            if(hud){
                var no=Regex.Match(line,@"^(?:раунд|round)\s*[:#]?\s*(\d{1,2})(?:\s*(?:/|из|of)\s*\d+)?$");
                if(no.Success)round=int.Parse(no.Groups[1].Value);
                if(Regex.IsMatch(line,@"^(?:локальная тренировка|практика с ботами|practice with bots|offline with bots|offline practice|тренировка с ботами)$"))practice=true;
            }
            if(hud||y>.78){
                if(Regex.IsMatch(line,@"^(?:вы за |команда[: ]+|playing as |team[: ]+)(?:кт|спецназ|ct|counter-terrorists)$"))ct=true;
                if(Regex.IsMatch(line,@"^(?:вы за |команда[: ]+|playing as |team[: ]+)(?:т|террористы|t|terrorists)$"))ct=false;
            }
        }
        scores=scores.Distinct().OrderBy(s=>s.x).ToList();
        if(left<0&&scores.Count==2&&scores[0].x<.5&&scores[1].x>.5){left=scores[0].score;right=scores[1].score;}
        if(left>=0&&right>=0&&round==0)round=left+right+1;
        return new(cash.Count==1?cash.Single():-1,round,left,right,ct,practice);
    }
    internal static BuyChoice ChooseBuy(BuyInfo state)
    {
        int left=state.Cash;
        List<Kit> items=[];
        void Add(string name,int maxCost){
            if(maxCost>left)return;
            items.Add(Gear.Single(i=>i.Title==name));left-=maxCost;
        }
        string strategy;
        bool urgent=state.Round is 12 or 24||state.Left==12||state.Right==12;
        bool pistol=state.Round is 1 or 13&&state.Cash<=1000;
        if(left<0)return new("Не вижу баланс",[],0);
        if(pistol){strategy="Пистолетный";Add("Бронежилет",650);}
        else if(left<2000&&!urgent){
            strategy="Эко";
        }else if(left<3300&&!urgent&&state.Round is not (2 or 14)){
            strategy="Частичный закуп";
            if(left>=2650)Add("Бронежилет",650);
            if(left>=2300)Add("P250",300);
        }else{
            strategy=urgent?"Решающий раунд":left>=4000?"Полный закуп":"Экономный закуп";
            if(state.CT is bool ct){
                if(left>=(ct?3550:3350))Add(ct?"M4A1-S":"АК-47",ct?2900:2700);
                else if(left>=(ct?2700:2450))Add(ct?"FAMAS":"Galil AR",ct?2050:1800);
                else if(left>=(ct?1900:1700))Add(ct?"MP9":"MAC-10",ct?1250:1050);
                else Add("P250",300);
            }
            if(left>=1000)Add("Броня и шлем",1000);else Add("Бронежилет",650);
            Add("Дымовая",300);
            if(state.CT==true)Add("Набор сапёра",400);
            Add("Световая",200);Add("Осколочная",300);
        }
        return new(strategy,items.ToArray(),state.Cash-left);
    }
    internal static string DescribeBuy(BuyInfo state,BuyChoice choice)
    {
        string round=state.Round>0?$"Раунд {state.Round} · ":"";
        string score=state.Left>=0?$"{state.Left}:{state.Right} · ":"";
        string gear=choice.Items.Length==0?"сохрани деньги":string.Join(", ",choice.Items.Select(x=>x.Title));
        return $"{round}{score}{state.Cash} $ · {choice.Strategy} — {gear}.";
    }
}
