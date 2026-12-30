using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task CheckBoundReply()
    {
        using var limit=new CancellationTokenSource(35000);
        var ct=limit.Token;
        var p=new SkyPointer();var cfg=new Settings{Mode=WorkMode.Background};
        var a=new Agent(cfg,p);
        using var fixture=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-chat"){UseShellExecute=false})!;
        var island=new Island{Left=190,Top=15,ShowActivated=false};
        island.Optic.ActiveGlass=false;
        try{
            Target? target=null;
            for(int i=0;i<42&&target==null;i++){
                await Task.Delay(85,ct);
                target=Win.Windows().FirstOrDefault(w=>w.Pid==fixture.Id);
            }
            if(target==null)throw new InvalidOperationException("test window missing");
            var h=target;
            island.Compact(true);island.Show();
            int invocations=0;
            island.PostReply=async(msg,body)=>{
                if(!h.Alive||h.Pid!=fixture.Id)throw new InvalidOperationException("fixture closed");
                try{
                await Agent.FocusConversation(h,ct);await Task.Delay(220,ct);
                var draft=new Draft(msg.App,msg.Title,body,"",Send:true,FromNotice:true);
                bool cleared=false;
                string result=await a.ComposeIn(h with{Exe=msg.App},draft,ct,()=>invocations++,()=>cleared=true);
                Note(result);return new(cleared,result,invocations>0);
                }catch(Exception e){Note(e.ToString());throw;}
            };
            foreach(string channel in new[]{"Telegram","Discord"}){
                int previous=invocations;
                var message=new ChatNotice("demo"+channel,channel,"Дима","Уже в пути?",true);
                Require(island.Display(message),"pinned "+channel);
                island.Compose(false);
                if(channel=="Telegram")island.ReplyEntry.Text="Скоро буду";
                else{island.BeginDictation(true,false);island.EndDictation("Буду через час",null,false);}
                await island.SubmitReply();
                if(invocations==previous)Note("blocked · "+island.Snippet.Text);
                Require(invocations==previous+1&&Win.Title(h.Hwnd).EndsWith(invocations+"|||"),"capsule into isolated chat / verified empty field, single send "+channel);
                island.HideNotice();
            }
            bool stopped=false;
            try{await a.ComposeIn(h with{Exe="Telegram"},new("Telegram","Другой чат","Запрещённый тест","",Send:true,FromNotice:true),ct);}
            catch(InvalidOperationException){stopped=true;}
            Require(stopped&&Win.Title(h.Hwnd).EndsWith("2|||"),"wrong chat blocked");
        }finally{
            island.Close();a.CloseFeed();p.Close();a.Media.Dispose();
            if(!fixture.HasExited)fixture.CloseMainWindow();
        }
    }

    static async Task CheckCapsule()
    {
        Require(Controller.NoticeState(true,true).Contains("Не мешай")&&Controller.NoticeState(false,true).Contains("только в ленту")&&Controller.NoticeState(false,false).Contains("Подключено"),"quiet / fullscreen / connected notification status");
        Note("Windows access: "+WindowsAlerts.Access());
        try{int count=await WindowsAlerts.Probe().WaitAsync(TimeSpan.FromSeconds(4));Note("Windows listener returned a list: "+(count>=0));}
        catch(Exception e){Note("Windows listener unavailable: "+e.HResult+" "+e.GetType().Name);}
        var u=Controller.Coarse(49.7468,-53.27014);
        Require(u.Latitude==49.7&&u.Longitude==-53.3&&!new Settings().TravelWeather,"coarse opt-in location");
        Require(ChatNotice.Channel("Telegram Desktop","")=="Telegram"&&ChatNotice.Channel("","com.squirrel.Discord.Discord")=="Discord"&&ChatNotice.Channel("Discord","GoogleChrome") is null,"Windows app identity");
        Require(ChatNotice.Parse("1","Telegram",["Telegram","Новое сообщение"]) is {CanReply:false}&&ChatNotice.Parse("2","Discord",["Алекс (#общий, сервер)","Привет"]) is {CanReply:false},"no addressing inferred for hidden or ambiguous messages");
        Require(Agent.SameHeader("  Варя","варя")&&!Agent.SameHeader("Варя 2","Варя")&&!Agent.SameHeader("Вар-я","Варя"),"exact recipient, no aliases");
        var tg=ChatNotice.Parse("tg","Telegram",["Алина","Смотрим кино сегодня вечером?"])!;
        var ds=ChatNotice.Parse("ds","Discord",["Миша","Заходишь в голосовой?"])!;
        var q=new NoticeQueue();q.Add(tg,0);q.Add(tg,1);q.Add(ds,200);
        Require(q.Next(500)==tg&&q.Next(550)==ds&&q.Next(560)==null,"FIFO and dedup");
        q.Add(tg,500);Require(q.Next(91000)==null,"no stale toasts");
        var w=new Island{Left=SystemParameters.WorkArea.Width*.48-105,Top=SystemParameters.WorkArea.Top+86,Topmost=false,ShowActivated=false};
        int[] sample=[];int stride=0;
        w.Optic.TestSource=(x,y,b,h)=>w.Dispatcher.Invoke(()=>{
            if(sample.Length==b*h&&stride==b)return sample;
            var surface=new DemoSurface();var size=new Size(b,h);surface.Measure(size);surface.Arrange(new Rect(size));
            var bmp=new RenderTargetBitmap(b,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(surface);var pixels=new int[b*h];bmp.CopyPixels(pixels,b*4,0);sample=pixels;stride=b;return pixels;
        });
        try{
            async Task Shot(string name){await Task.Delay(490);Snapshot(w.Root,name);}
            w.Compact(true);w.Show();w.Meter=()=>.68f;
            w.UpdateWeather(null,"Настроить погоду");await Shot("idle");
            w.UpdateWeather(new(3,-4,"Тестовая погода"),"Тестовая погода");
            w.Pet.React(Mood.Watch,1700);await Shot("clock");
            w.Countdown("02:48");await Shot("countdown");w.Countdown("");w.NoticeList([tg,ds],0,false,_=>{},_=>{});await Shot("recent");w.Compact(true);
            double x=w.Left,y=w.Top;
            w.Recording(true);await Shot("recording");w.Recording(false);
            w.ShowReply("На вечер есть три варианта.\n1. «Патерсон» — тихая история о поэте.\n2. «Клаус» — зимняя сказка.\n3. «ВАЛЛ·И» — приключение маленького робота.");
            await Shot("long");w.Compact(true);
            Require(w.Display(tg),"notification visible");await Shot("Telegram");
            w.Compose(false);w.ReplyEntry.Text="Давай";w.BeginDictation(true,false);
            await Shot("voice");
            Require(!w.Display(ds)&&w.VisibleNotice==tg,"new notification cannot replace active draft");
            w.EndDictation("после восьми!",null,false);await Shot("answer");
            int sends=0;
            w.PostReply=async(msg,s)=>{
                sends++;await Task.Delay(100);
                return new(msg==tg&&s=="Давай после восьми!","Пробный чат · проверка");
            };
            await Task.WhenAll(w.SubmitReply(),w.SubmitReply());
            Require(sends==1&&w.ContactName.Text=="Отправлено","one submission, correct target and dictated text");await Shot("done");
            w.HideNotice();
            Require(Math.Abs(w.Left-x)<2&&Math.Abs(w.Top-y)<2&&w.ReplyEntry.Text.Length==0,"restore position and clear text");
            w.MaskNotices=true;w.Display(ds);await Shot("hidden");
            Require(!w.ReplyPossible&&w.Snippet.ToolTip==null&&!w.ContactName.Text.Contains(ds.Title),"private glance");
            w.Unmask();Require(w.ReplyPossible&&w.ContactName.Text==ds.Title,"reveal by click");await Shot("Discord");w.Compose(false);w.ReplyEntry.Text="Привет";
            w.PostReply=(_,_)=>Task.FromResult(new ReplyResult(false,"Чат не совпал"));
            await w.SubmitReply();Require(w.IsEditing&&w.ReplyEntry.Text=="Привет","unsent draft retained");w.HideNotice();
            string chosen="";w.PickList=_=>Cinema.Suggest(false,"",0);
            w.PickMovie=s=>chosen=s;w.ShowReply("Кино на вечер");await Shot("movies");
            ((System.Windows.Controls.Button)((System.Windows.Controls.DockPanel)w.MovieRows.Children[1]).Children[1]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Require(chosen.Contains("Интерстеллар")&&w.Movies.Visibility==Visibility.Collapsed,"click movie by name");
            w.Compact(false);await Shot("regular");
        }finally{w.Close();}
    }
}
