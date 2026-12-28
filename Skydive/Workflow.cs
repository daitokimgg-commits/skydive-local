using Forms=System.Windows.Forms;
using System.Windows;
using System.Drawing;
using Point=System.Windows.Point;

namespace Skydive;
internal static partial class Diagnostics
{
    internal static int TestWindow()
    {
        Forms.Application.EnableVisualStyles();
        using var form=new Forms.Form{Text="Sky UI test",Width=440,Height=260,StartPosition=Forms.FormStartPosition.CenterScreen,Font=new Font("Segoe UI",13),TopMost=true};
        using var input=new Forms.TextBox{Width=344,Top=38,Left=38,Name="Editor",AccessibleName="Поиск"};
        using var button=new Forms.Button{Text="Плюс",Width=155,Height=56,Left=140,Top=100,Name="Add"};
        int clicks=0;
        void Update()=>form.Text="Sky UI test "+clicks+" "+input.Text;
        input.TextChanged+=(_,_)=>Update();
        button.Click+=(_,_)=>{clicks++;Update();};
        using var timer=new Forms.Timer{Interval=30000};timer.Tick+=(_,_)=>form.Close();timer.Start();
        form.Controls.AddRange([input,button]);Forms.Application.Run(form);return 0;
    }

    private static async Task Workflow()
    {
        using var target=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-window"){UseShellExecute=false})!;
        var ptr=new SkyPointer();
        try
        {
            Target? w=null;
            for(int j=0;j<40&&w==null;j++){await Task.Delay(80);w=Win.Windows().FirstOrDefault(w=>w.Pid==target.Id);}
            if(w==null)throw new InvalidOperationException("fixture");
            await Task.Delay(250);
            var prefs=new Settings();
            var agent=new Agent(prefs,ptr){Selected=w,Origin=()=>new Point(w.Bounds.Left+40,w.Bounds.Top+26)};
            string? captured=null;
            using(var models=new SpeechModels())
            {
                var ss=new StreamingVoice(models){Final=(s,v,ms,b)=>captured=Wake.Split(s)};
                var pcm=VoiceOut.TestAudio("Скай, нажми плюс");
                ss.Push(new float[16000]);ss.Push(pcm);ss.Push(new float[16000]);ss.Flush();
                Note("Wake → "+captured);
                var identity=new VoiceIdentity();
                identity.Remove();
                foreach(string phrase in new[]{"Пора приступать к работе за моим компьютером","Сегодня прекрасный день и отличная погода","Давай запустим несколько приложений вместе"})
                {
                    var v=models.Signature(VoiceOut.TestAudio(phrase))!;
                    Require(identity.Enroll(v),"sample");
                }
                var restored=new VoiceIdentity();
                Require(restored.HasProfile && restored.Accepts(models.Signature(pcm)),"encrypted synthetic profile + new command");
                Require(!restored.Accepts(new float[256]),"unknown vector rejected");
                restored.Remove();
            }
            Require(captured!=null&&captured.Contains("плюс",StringComparison.OrdinalIgnoreCase),"spoken command");
            var before=Win.Mouse;
            Note(await agent.Request(captured!,default));
            Require(Win.Title(w.Hwnd).Contains("test 1"),"real button invoked by ASR");
            Note(await agent.Request("Напечатай Привет Скай",default));
            Require(Win.Title(w.Hwnd).EndsWith("Привет Скай"),"Russian text inserted");
            prefs.Mode=WorkMode.Guide;
            Note(await agent.Request("Покажи где плюс",default));
            Require(Win.Title(w.Hwnd).Contains("test 1"),"guide didn't click");
            Note("Mouse delta "+(before-Win.Mouse).Length);
            prefs.Mode=WorkMode.Background;
            using var cancel=new CancellationTokenSource(32);
            try{await agent.Request("Нажми плюс",cancel.Token);}catch(OperationCanceledException){}
            Require(Win.Title(w.Hwnd).Contains("test 1"),"cancel before click");
        }
        finally
        {
            ptr.Close();
            if(!target.HasExited)target.CloseMainWindow();
        }
    }
}
