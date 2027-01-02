using System.Windows;
namespace Skydive;
internal static partial class Diagnostics
{
    static async Task PilotChecks(){
        Paths.Trial=true;Require(IsolatedDockDesktop(),"isolated desktop");
        using var cts=new CancellationTokenSource(90000);var ct=cts.Token;
        const string goal="найди в отчетах данные и составь сводную таблицу по отделам";
        Require(Agent.ReportGoal(goal),"natural report request");
        var root=Paths.Data("Отчёты");Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"январь.csv"),"Отдел;Сумма;Номер\nСевер;123,45;100\nЮг;100;101\nИтого;223,45;201");
        File.WriteAllText(Path.Combine(root,"февраль.tsv"),"Отдел\tСумма\tНомер\nСевер\t76.55\t102\nЮг\t75\t103");
        var files=ReportSource.Find([root],goal,ct).ToArray();
        Require(files.Length==2,"reports discovered in folder");
        var (summary,data,skipped)=ReportBook.Summarize(files.SelectMany(p=>ReportSource.Tables(p,ct)),goal,ct);
        Require(summary.Count==3&&data.Count==5&&skipped==0&&(decimal)summary[1][2]==200m&&(decimal)summary[2][2]==175m,"no duplicate totals and accurate decimals");
        string path=Paths.Data("Сводка Sky пример.xlsx");
        ReportBook.Save(path,summary,data,ct);
        var read=ReportSource.Tables(path,ct).ToList();
        Require(read.Count==2&&read[0].Rows.Count==2&&read[0].Rows[0][0]=="Север"&&read[1].Rows.Count==4,"XLSX read back and references");
        var q=ShopQuery.Parse("найди в магазине самые дешёвые белые наушники с доставкой завтра");
        Note($"Query {q?.Text} {q?.Arrival}");
        Require(q is {Arrival:"завтра",ByPrice:true,Delivery:false,Basket:false}&&q.Sources.Length==3&&q.Text=="белые наушники","delivery is a filter, not an order");
        var pair=new ShopItem("https://www.ozon.ru/product/42","Белые наушники",2500,false,true,arrival:"завтра");
        var sorted=Agent.Rank(q!,new[]{pair,pair with{price=1200,arrival=""},pair with{title="Чёрные наушники",price=500},pair with{price=400,arrival="послезавтра"}}
            .Select((v,i)=>new Agent.Offer(ShopSite.Ozon,v with{url=v.url+i})));
        Require(sorted.Length==1&&sorted[0].Product.price==2500,"reject wrong color and unknown date");
        Require(Agent.ShoppingGroups("подбери мне товары по категориям мышь, наушники и клавиатура и выбери лучший").Length==3,"three product categories");
        Require(!Agent.ScreenGoal("объясни как открыть меню")&&Agent.ScreenGoal("помоги здесь открыть настройки"),"request routing");
        Require(PilotTurn.Protected("Оплатить")&&PilotTurn.Protected("пароль")&&!PilotTurn.Protected("Поиск"),"protected controls");
        Require(PilotTurn.At(new Rect(300,120,600,300),500,200)==new Point(600,180),"coordinates relative to target");
        using(var frame=new System.Drawing.Bitmap(480,240)){
            using var brush=System.Drawing.Graphics.FromImage(frame);
            brush.FillRectangle(System.Drawing.Brushes.Red,180,118,20,20);
            brush.FillEllipse(System.Drawing.Brushes.Red,294,92,20,20);
            Require(Agent.FindBall(frame,"красн",null) is {} pos&&(pos-new Point(304,102)).Length<3,"track round target, reject rectangle");
        }
        var invalid=await Agent.CheckSource(".py","","def nope(",ct);
        var valid=await Agent.CheckSource(".py","","print(3+4)",ct);
        Require(valid.ok&&!invalid.ok,"parse Python without executing");
        using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-window-isolated"){UseShellExecute=false,CreateNoWindow=true})!;
        using var ctrl=new Controller(true);
        Target? t=null;
        try{
            for(int i=0;i<100&&t==null;i++){
                await Task.Delay(50,ct);
                t=DockInventory.Windows().FirstOrDefault(w=>w.Pid==child.Id&&w.Title.StartsWith("Sky UI test"));
            }
            Require(t!=null,"real window available");
            var view=await Task.Run(()=>PilotView.Read(t!,t!.Bounds),ct);
            var fast=view.Fast("нажми плюс");
            Require(fast is {Op:"click",Id:>0},"direct UI path");
            var plan=await ctrl.Agent.DecidePilot("Увеличь счётчик на один", "",view,[],false,ct);
            Note($"Local model chose {plan.Op} {plan.Id}");
            Require(plan.Op=="click"&&plan.Id==fast!.Id,"local model grounds indirect request");
            var button=view.Hits[plan.Id-1];
            await Task.Run(()=>Controls.Invoke(button,false,ct),ct);
            await Task.Delay(200,ct);
            var after=await Task.Run(()=>PilotView.Read(t!,t!.Bounds),ct);
            Require(after.Changed(view)&&after.Title.Contains("test 1"),"real button changed observed state once");
        }finally{
            if(t is {Alive:true})DockInventory.RequestClose(t);
            else if(!child.HasExited)child.CloseMainWindow();
        }
    }
}
