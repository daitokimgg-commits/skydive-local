using Forms=System.Windows.Forms;
using System.Drawing;
using Point=System.Windows.Point;
namespace Skydive;
internal static partial class Diagnostics
{
    internal static int ChatWindow()
    {
        Forms.Application.EnableVisualStyles();
        using var form=new Forms.Form{Text="Sky draft QA",Width=680,Height=335,StartPosition=Forms.FormStartPosition.CenterScreen,Font=new Font("Segoe UI",12),TopMost=true};
        using var search=new Forms.TextBox{Width=175,Top=32,Left=24,Name="Search",AccessibleName="Поиск"};
        using var accept=new Forms.Button{Text="Принять матч",Name="Accept",Width=175,Top=140,Height=35,Left=24};
        using var result=new Forms.Button{Text="Дима",Width=174,Top=90,Height=45,Left=24,Visible=false};
        using var header=new Forms.Label{Text="Дима",Top=32,Left=310,Width=125,Visible=false};
        using var editor=new Forms.TextBox{Width=386,Top=210,Left=245,Name="ComposeBox",AccessibleName="Написать сообщение",Visible=false};
        using var send=new Forms.Button{Text="✈",AccessibleName="Самолётик",Name="SendButton",Width=126,Height=32,Left=502,Top=250};
        using var compose=new Forms.Button{Text="Новое письмо",Width=170,Height=40,Left=24,Top=191};
        using var to=new Forms.TextBox{Width=380,Top=89,Left=243,Name="Receivers",AccessibleName="Кому",Visible=false};
        using var subject=new Forms.TextBox{Width=380,Top=140,Left=243,Name="Subject",AccessibleName="Тема",Visible=false};
        int sent=0;accept.Click+=(_,_)=>accept.Text="Матч принят";
        void Update()=>form.Text="Sky draft QA "+sent+"|"+to.Text+"|"+subject.Text+"|"+editor.Text;
        send.Click+=(_,_)=>{sent++;editor.Clear();Update();};
        compose.Click+=(_,_)=>{editor.Clear();to.Visible=subject.Visible=editor.Visible=true;};
        editor.TextChanged+=(_,_)=>Update();
        search.TextChanged+=(_,_)=>result.Visible=search.Text=="Дима";
        result.Click+=(_,_)=>{header.Visible=editor.Visible=true;Update();};
        form.AcceptButton=send;form.Shown+=(_,_)=>{form.Activate();search.Focus();};
        using var timer=new Forms.Timer{Interval=40000};timer.Tick+=(_,_)=>form.Close();timer.Start();
        form.Controls.AddRange([search,result,header,editor,send,compose,to,subject,accept]);Forms.Application.Run(form);return 0;
    }
    static async Task CheckActions()
    {
        var ptr=new SkyPointer();var cfg=new Settings{Mode=WorkMode.Preview};var a=new Agent(cfg,ptr);
        foreach(var request in new[]{"когда найдет матч прими катку","прими катку","выбери героя Джетт","пикни пуджа","собери машину в а дезерт","следующий трек"})Note(request+" → "+await a.Request(request,default));
        Require(Agent.ParseGame("как найдёт прими катку") is {Kind:"accept",Wait:true}&&Agent.ParseGame("прими условия покупки")==null,"accept targets matches only");
        Require(Agent.ParseGame("пикни джетт") is {Hero:"джетт"}&&Agent.ParseGame("выбери героя Трейсер") is {Hero:"трейсер"},"hero names");
        Require(Agent.ReadCarStep("""{"action":"move","x":590,"y":500,"toX":200,"toY":320,"confidence":91,"part":"мотор"}""")!=null&&Agent.ReadCarStep("""{"action":"key","x":25,"y":100,"confidence":100,"part":"menu"}""")==null,"car action limits");
        Require((await a.Request("включи совместную работу",default)).StartsWith("Работаем")&&cfg.Mode==WorkMode.Shared,"shared mode");
        using var fixture=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-chat"){UseShellExecute=false})!;
        try{
            Target? w=null;
            for(int j=0;j<60&&w==null;j++){await Task.Delay(80);w=Win.Windows().FirstOrDefault(w=>w.Pid==fixture.Id);}
            if(w==null)throw new InvalidOperationException("fixture");
            await Task.Delay(400);
            var menu=await Task.Run(()=>Controls.List(w,false,true));
            var plane=Agent.SendNear(menu,null);
            Require(plane?.Id=="SendButton","paper-plane icon located without label Send");
            Require(Agent.MatchButton(menu,"прими")?.Id=="Accept","active accept control");
            var before=Win.Mouse;
            await Task.Run(()=>Controls.Invoke(menu.Single(t=>t.Id=="Accept"),false));
            await Task.Delay(130);
            Require(Controls.List(w).Any(h=>h.Name=="Матч принят"),"match acceptance in separate test application");
            await Task.Run(()=>Controls.Invoke(Controls.List(w).First(b=>b.Name=="Новое письмо"),false));
            await Task.Delay(140);
            var editor=Controls.List(w).Single(e=>e.Id=="ComposeBox");
            ((System.Windows.Automation.ValuePattern)editor.Element.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)).SetValue("Тест");
            await Task.Delay(120);
            Require(Win.Title(w.Hwnd).EndsWith("0|||Тест"),"populated draft in local test");
            var hit=Agent.SendNear(Controls.List(w),editor)!;
            await Task.Run(()=>Controls.Invoke(hit,false));await Task.Delay(180);
            Require(Win.Title(w.Hwnd).EndsWith("1|||"),"paper-plane action delivered once locally");
            Note("User cursor delta "+(before-Win.Mouse).Length);
        }finally{ptr.Close();if(!fixture.HasExited)fixture.CloseMainWindow();}
    }
    static async Task TestDrafts()
    {
        var ptr=new SkyPointer();
        var prefs=new Settings{Mode=WorkMode.Preview};
        var a=new Agent(prefs,ptr);
        using var target=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-chat"){UseShellExecute=false})!;
        try
        {
            foreach(var (input,app,recipient,message) in new[]{
                ("слушай, черкни Димке в телегу, я минут на десять позже","Telegram","Димке","я минут на десять позже"),
                ("в дискорде напиши Саше что завтра созвонимся","Discord","Саше","завтра созвонимся"),
                ("напиши сообщение в телеграмм","Telegram","",""),
                ("хочу в тг написать Ване привет","Telegram","Ване","привет"),
                ("подготовь письмо на почту qa@example.org с темой Звонок, текст Доброго дня!","Outlook","qa@example.org","Доброго дня!"),
                ("напиши Маше в дс «Ты дома?»","Discord","Маше","Ты дома?")})
            {
                var parsed=MessageParser.Parse(input);
                Note(input+" → "+parsed);
                Require(parsed!=null&&parsed.App==app&&parsed.Person==recipient&&parsed.Body==message,"channel + recipient + full text");
            }
            Note(await a.Request("напиши сообщение в телегу",default));
            Note(await a.Request("Димке",default));
            string preview=await a.Request("Я минут на десять позже",default);
            Note(preview);Require(preview.Contains("Димке")&&preview.Contains("десять"),"three turns");
            Target? w=null;
            for(int j=0;j<40&&w==null;j++){await Task.Delay(80);w=Win.Windows().FirstOrDefault(w=>w.Pid==target.Id);}
            if(w==null)throw new InvalidOperationException("fixture");
            Win.Activate(w);await Task.Delay(290);
            for(int j=0;j<20&&Win.GetForegroundWindow()!=w.Hwnd;j++){if(j==4)Win.Activate(w);await Task.Delay(90);}
            prefs.Mode=WorkMode.Background;
            a.Selected=w;
            await a.Request("привет",default);
            await Agent.FocusConversation(w,default);
            var before=Win.Mouse;
            var draft=MessageParser.Parse("черкни Димке в телегу, я минут на десять позже")!;
            Note(await a.ComposeIn(w,draft,default));
            Require(Win.Title(w.Hwnd).EndsWith("0|||"+draft.Body),"visible search → contact → confirmed unsent text");
            string changed=Agent.CorrectText(draft.Body,"хотя давай на пятнадцать");
            Require(changed=="я минут на пятнадцать позже","relative time correction");
            bool blocked=false;
            try{await a.ComposeIn(w,draft with{Current=true},default);}
            catch(InvalidOperationException){blocked=true;}
            Require(blocked&&Win.Title(w.Hwnd).EndsWith(draft.Body),"existing text protected");
            Note(await a.ComposeIn(w,new("Outlook","qa@example.org","Доброго дня!","Звонок"),default));
            Require(Win.Title(w.Hwnd).EndsWith("0|qa@example.org|Звонок|Доброго дня!"),"address + subject + body, never sent");
            var explicitSend=MessageParser.Parse("отправь Варюше я уже дома")!;
            Require(explicitSend.Person=="Варюше"&&explicitSend.Body=="я уже дома"&&explicitSend.Send,"named recipient + explicit send");
            a.Book.Remember("Discord",["Дима"]);a.Book.Remember("Telegram",["Варя"]);
            Require(a.Book.Resolve("Варюше").Single().App=="Telegram","no guessing messenger");
            Require(!MessageParser.Parse("напиши Диме в тг привет но не отправляй")!.Send,"negative send");
            Note(await a.Deliver(new("Outlook","qa@example.org","Доброго дня!","Звонок"),Controls.List(w).First(h=>h.Id=="ComposeBox"),default));
            Require(Win.Title(w.Hwnd).EndsWith("1|qa@example.org|Звонок|"),"exactly one delivery to isolated test window");
            var editor=Controls.List(w).First(h=>h.Id=="ComposeBox");
            ((System.Windows.Automation.ValuePattern)editor.Element.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)).SetValue("Проверка стрелки");
            await Task.Delay(170);Note(await a.SendOpen(w,"Telegram",default));
            Require(Win.Title(w.Hwnd).EndsWith("2|qa@example.org|Звонок|"),"manually typed draft sent via paper plane");
            Note(await a.SendOpen(w,"Telegram",default));
            Require(Win.Title(w.Hwnd).EndsWith("2|qa@example.org|Звонок|"),"empty field blocked repeat");
            Note("System pointer delta "+(before-Win.Mouse).Length);
        }
        finally{a.CloseFeed();ptr.Close();if(!target.HasExited){target.Refresh();if(!target.CloseMainWindow())target.Kill();}}
    }
}
