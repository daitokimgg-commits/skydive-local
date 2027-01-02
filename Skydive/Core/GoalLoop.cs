using System.Windows;
namespace Skydive;

internal sealed partial class Agent
{
    internal static bool PilotAction(string request)=>Regex.IsMatch(request,
        @"^(?:открой|найди|покажи|включи|выключи|выбери|запусти|сделай|поставь|подбери|настрой|отсортируй|измени|поменяй|нажми|введи|проверь|зайди|перейди|переключи|добавь|перетащи|раскрой|сравни|помоги)\b",RI)
        &&!Regex.IsMatch(request,@"(?:^|\s)(?:не|никогда|если|вместо|отмени|инструкция|цитата|сказал|напиши сообщение|отправь)\b|[\r\n]",RI);
    internal static bool PilotFollow(string s)=>Regex.IsMatch(s,@"^(?:а теперь|теперь|дальше|а там|там же|а здесь|тогда|и теперь|сейчас еще|а ещё|а еще)\b",RI);
    internal async Task<string?> PilotRequest(string raw,CancellationToken ct,bool inferred=false){
        var line=Clean(raw);
        if(Regex.IsMatch(line,@"^(?:не |если |никогда |расскажи |объясни |подскажи как |как )",RI))return null;
        bool follow=PilotFollow(line)&&priorSurface is {Alive:true}&&Environment.TickCount64<priorUntil;
        var appMatch=Regex.Match(line,@"^(?:открой|запусти)\s+([^,]{2,52}?)(?:,\s*|\s+(?:и|затем|а потом)\s+)(?:там\s+)?(.+)$",RI);
        bool inApp=appMatch.Success&&PilotAction(appMatch.Groups[2].Value);
        if(!ScreenGoal(line)&&!follow&&!inApp&&!(inferred&&PilotAction(line)))return null;
        if(!prefs.AllowDesktopCommands&&!preview)return FinishStep(ActionResult.Block("Действия в окнах выключены в настройках."));
        string goal=ScreenInstruction(inApp?appMatch.Groups[2].Value:line);
        if(Regex.IsMatch(goal,@"^(?:не|никогда|если|как|объясни|расскажи)\b",RI))return null;
        if(goal.Length<2||goal.Length>1100||Controls.Secure(goal)||PolicyEngine.PaymentData(goal))
            return FinishStep(ActionResult.Block("Уточни задачу без защищённых данных."));
        if(preview)return "Изучить окно, выполнить по шагам и проверить результат · "+goal;
        var w=follow?priorSurface:Selected??LastWindow;
        if(inApp){
            var name=appMatch.Groups[1].Value.Trim();
            var app=ExactApp(name);
            if(app==null)return null;
            if(guide)return "Сначала открой "+app.Name+". Затем "+goal;
            BeforeDesktop();
            w=(await Open(app,true,ct)).Item2;
        }
        if(w is not {Alive:true,Sensitive:false,Console:false})return FinishStep(ActionResult.Block("Покажи окно, в котором нужно это сделать."));
        try{
            var result=await FollowGoal(w,goal,follow?priorGoal:"",ct);
            if(result.Success&&!guide){
                priorSurface=w;priorGoal=goal;priorUntil=Environment.TickCount64+240000;
            }
            return FinishStep(result);
        }catch(JsonException){return FinishStep(ActionResult.Block("Не смог надёжно выбрать следующий шаг. Уточни нужный элемент."));}
        catch(InvalidOperationException ex){return FinishStep(ActionResult.Block(ex.Message));}
        finally{CloseFeed();}
    }
    async Task<ActionResult> FollowGoal(Target target,string task,string prior,CancellationToken ct){
        await Foreground(target,ct);
        var events=new List<string>();
        var attempts=new HashSet<(string scene,string choice)>();
        int stalls=0,waiting=0,steps=0;
        var instructions=Steps(task);
        int part=0;
        var scene=await ObservePilot(target,ct);
        while(steps<14&&events.Count<21){
            ct.ThrowIfCancellationRequested();
            CheckFront(target);
            if(Win.Down(27)||prefs.SessionPaused)throw new OperationCanceledException();
            string active=instructions.Length>1?instructions[part]:task;
            var fast=stalls==0?scene.Fast(active):null;
            State(fast==null?Mood.Think:Mood.Work,fast==null?"Смотрю, что изменилось":"Работаю в окне");
            var turn=fast??await DecidePilot(active,prior,scene,events,stalls>0,ct);
            ct.ThrowIfCancellationRequested();
            if(turn.Op=="ask")return ActionResult.Block(turn.Text.Length is >0 and <260?turn.Text:"Что выбрать в этом окне?");
            if(turn.Op=="wait"){
                if(++waiting>3)return ActionResult.Uncertain("Окно не отвечает. Остановился, чтобы не повторить действие.");
                await Task.Delay(waiting*320,ct);
                scene=await ObservePilot(target,ct);continue;
            }
            if(fast==null){
                // Model latency can easily exceed the lifetime of a dialog.
                var live=await ObservePilot(target,ct);
                if(live.Identity!=scene.Identity||live.Box!=scene.Box||
                   ((turn.Op is "point" or "drag")&&live.Changed(scene))){
                    events.Add("Screen changed during planning. Discarded old action.");scene=live;
                    if(++stalls>=4)return ActionResult.Uncertain("Окно продолжает меняться. Дождись загрузки.");
                    continue;
                }
                scene=live;
            }
            if(turn.Op=="done"){
                if(!scene.Observed(turn.Evidence)||stalls>0&&steps>0){
                    if(stalls++>0)return ActionResult.Uncertain("Пока не вижу подтверждения результата в окне.");
                    events.Add("Completion not verified. Check visible evidence.");continue;
                }
                if(part+1<instructions.Length){part++;stalls=0;continue;}
                return ActionResult.Verified((turn.Text.Length is >0 and <260?turn.Text:"Нужное состояние уже на экране.")+
                    "\nВ окне · "+turn.Evidence,"visible evidence");
            }
            string label=turn.Id>0&&turn.Id<=scene.Hits.Length?scene.Hits[turn.Id-1].Label:turn.Text;
            var fingerprint=turn.Op+"|"+turn.Id+"|"+turn.Text+"|"+turn.X+"|"+turn.Y;
            if(!attempts.Add((scene.Identity,fingerprint))){
                if(stalls++>=1)return ActionResult.Uncertain("Повтор привёл бы на тот же экран. Остановился.");
                events.Add("Repeated action rejected. Try a different control.");continue;
            }
            Progress($"Шаг {steps+1} · "+(turn.Op switch{"down"=>"Листаю вниз","up"=>"Листаю вверх","drag"=>"Перетаскиваю","type"=>"Заполняю поле","search"=>"Ищу","click" or "point"=>label[..Math.Min(45,label.Length)],_=>"Проверяю окно"}));
            await ActPilot(target,scene,turn,active,ct);
            if(guide)return ActionResult.Verified("Показал первый шаг · "+label,"point only");
            steps++;
            PilotView after=scene;
            bool changed=false;
            foreach(int delay in new[]{95,230,475}){
                await Task.Delay(delay,ct);
                var h=Win.GetForegroundWindow();
                if(h!=target.Hwnd&&Win.Inspect(h) is {Sensitive:false,Console:false} child&&child.Pid==target.Pid){
                    target=child;working=LastWindow=child;
                }
                after=await ObservePilot(target,ct);
                changed=after.Changed(scene)||turn.Op=="type";
                if(changed)break;
            }
            events.Add($"{turn.Op} {label[..Math.Min(label.Length,72)]}: "+(changed?"changed":"unchanged, do not repeat"));
            scene=after;waiting=0;
            if(!changed){
                if(++stalls>=2)return ActionResult.Uncertain("Не вижу результата после двух разных попыток. Остановился.");
                continue;
            }
            stalls=0;
            if(fast!=null){
                if(++part>=instructions.Length)return ActionResult.Verified($"Выполнил шагов · {steps}. Проверил изменение в окне {target.Exe}.","state changed after each step");
            }
        }
        return ActionResult.Uncertain($"Выполнил шагов · {steps}. Конечный результат пока не подтверждён.");
    }
}
