using Forms=System.Windows.Forms;
using System.Windows.Automation;
using System.Windows;

namespace Skydive;

internal static partial class Diagnostics
{
    internal static int TestFields()
    {
        Forms.Application.EnableVisualStyles();
        using var form=new Forms.Form{Text="Sky draft fixture",Width=470,Height=260,TopMost=true,StartPosition=Forms.FormStartPosition.CenterScreen};
        using var edit=new Forms.TextBox{Width=350,Top=15,Left=25,AccessibleName="Черновик",Name="Draft",MaxLength=2800};
        using var other=new Forms.TextBox{Width=350,Top=60,Left=25,AccessibleName="Другое поле",Name="Other"};
        using var secret=new Forms.TextBox{Width=350,Top=105,Left=25,AccessibleName="Закрытое поле",Name="Secret",UseSystemPasswordChar=true};
        using var send=new Forms.Button{Width=200,Height=45,Top=150,Left=25,Text="Отправить",Name="Submit"};
        edit.TextChanged+=(_,_)=>send.Text=(edit.Text==new string('Я',2498)+"аб")?"Complete":edit.Text.Length.ToString();
        send.Click+=(_,_)=>form.Text="Unexpected submit";
        form.AcceptButton=send;
        using var timeout=new Forms.Timer{Interval=30000};timeout.Tick+=(_,_)=>form.Close();timeout.Start();
        form.Controls.AddRange([edit,other,secret,send]);
        form.Shown+=(_,_)=>edit.Focus();
        Forms.Application.Run(form);
        return 0;
    }
    static async Task CheckFields()
    {
        using var fixture=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-fields"){UseShellExecute=false})!;
        try
        {
            Target? w=null;
            for(int j=0;j<60&&w==null;j++){await Task.Delay(60);w=Win.Windows().FirstOrDefault(w=>w.Pid==fixture.Id);}
            if(w==null)throw new InvalidOperationException("field fixture unavailable");
            await Task.Delay(250);
            var hits=await Task.Run(()=>Controls.List(w));
            var edit=hits.Single(x=>x.Id=="Draft");var other=hits.Single(x=>x.Id=="Other");
            Require(hits.All(x=>x.Id!="Secret"),"password field excluded from UIA choices");
            var secret=AutomationElement.FromHandle(w.Hwnd).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Secret"));
            Require(secret.Current.IsPassword,"native password flag");
            var current=new DesktopTextTarget(edit,edit.Runtime!);
            Require(!DesktopTextTarget.Valid(new string('щ',2501))&&DesktopTextTarget.Valid(new string('щ',2500)),"long dictation boundaries");
            var sample=new string('Я',2498)+"аб";
            await Task.Run(()=>Controls.Type(edit,sample,false,CancellationToken.None));
            string Value(Hit h)=>((ValuePattern)h.Element.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            bool Complete()=>hits.Single(h=>h.Id=="Submit").Element.Current.Name=="Complete";
            for(int i=0;i<30&&!Complete();i++)await Task.Delay(20);
            Note($"Readback UIA length {Value(edit).Length}, control result {hits.Single(h=>h.Id=="Submit").Element.Current.Name}, other {Value(other).Length}, matches {Value(edit)==sample}, title {Win.Title(w.Hwnd)}");
            Require(Complete()&&Value(edit)==sample&&Value(other)==""&&Win.Title(w.Hwnd)=="Sky draft fixture","2500 characters in addressed edit, no submit");
            using var cancel=new CancellationTokenSource();cancel.Cancel();
            bool cancelled=false;
            try{Controls.Type(edit,"ещё",false,cancel.Token);}catch(OperationCanceledException){cancelled=true;}
            Require(cancelled&&Complete(),"stop before text dispatch");
            Win.Activate(w);
            await Task.Delay(150);
            if(Win.GetForegroundWindow()==w.Hwnd)
            {
                await Task.Run(()=>edit.Element.SetFocus());await Task.Delay(120);
                Require(await Task.Run(()=>current.StillFocused()),"original field focus matches");
                await Task.Run(()=>other.Element.SetFocus());await Task.Delay(120);
                Require(!await Task.Run(()=>current.StillFocused()),"different field rejected");
                await Task.Run(()=>secret.SetFocus());await Task.Delay(120);
                Require(await Task.Run(DesktopTextTarget.Capture)==null,"no dictation into protected edit");
            }
            else Note("SKIP Windows kept focus outside fixture");
            using var second=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-window"){UseShellExecute=false})!;
            try
            {
                for(int j=0;j<60&&second.MainWindowHandle==0;j++){await Task.Delay(60);second.Refresh();}
                var moved=Win.Windows().First(x=>x.Pid==second.Id);
                Require(moved.Pid!=w.Pid&&moved.Hwnd!=w.Hwnd,"separate window identity");
                var stale=new DesktopTextTarget(edit with{Window=moved},edit.Runtime!);
                Require(!await Task.Run(()=>stale.StillFocused()),"window replacement rejects stored runtime");
            }finally{if(!second.HasExited)second.CloseMainWindow();}
            Require(Win.Title(w.Hwnd)=="Sky draft fixture"&&Value(other)=="","draft was never sent");
        }
        finally{if(!fixture.HasExited)fixture.CloseMainWindow();}
    }
}
