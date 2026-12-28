using System.Drawing;
using System.Drawing.Drawing2D;
using Forms=System.Windows.Forms;
namespace Skydive;
internal static partial class Diagnostics
{
    static readonly string[] exampleIcons={"search","close","plus","play","pause","send","menu","back","bookmark","fullscreen","check","favorite","settings","attach","mic","reload"};
    static void DrawIcon(Graphics g,int size,string name,bool light=false)
    {
        g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(light?Color.WhiteSmoke:Color.FromArgb(25,41,73));
        var state=g.Save();
        g.ScaleTransform(size/42f,size/42f);g.TranslateTransform(9,9);
        using var brush=new SolidBrush(light?Color.FromArgb(40,60,78):Color.White);
        using var p=new Pen(brush,2.1f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        switch(name){
            case "search":g.DrawEllipse(p,2,2,15,15);g.DrawLine(p,15,15,22,22);break;
            case "close":g.DrawLine(p,5,5,19,19);g.DrawLine(p,19,5,5,19);break;
            case "plus":g.DrawLine(p,12,4,12,20);g.DrawLine(p,4,12,20,12);break;
            case "play":g.FillPolygon(brush,new Point[]{new(4,3),new(21,12),new(4,21)});break;
            case "pause":g.FillRectangle(brush,4,2,5,20);g.FillRectangle(brush,15,2,5,20);break;
            case "send":g.FillPolygon(brush,new Point[]{new(2,2),new(23,12),new(2,22),new(2,14),new(16,12),new(2,10)});break;
            case "menu":foreach(int y in new[]{5,12,19})g.DrawLine(p,2,y,22,y);break;
            case "back":g.DrawLines(p,new Point[]{new(10,4),new(2,12),new(10,20)});g.DrawLine(p,2,12,21,12);break;
            case "bookmark":g.DrawPolygon(p,new Point[]{new(5,2),new(19,2),new(19,22),new(12,18),new(5,22)});break;
            case "fullscreen":foreach(int x in new[]{3,21})foreach(int y in new[]{3,21}){
                g.DrawLine(p,x,y,x+(x==3?6:-6),y);g.DrawLine(p,x,y,x,y+(y==3?6:-6));}break;
            case "check":g.DrawLines(p,new Point[]{new(3,12),new(10,19),new(21,5)});break;
            case "favorite":g.DrawBezier(p,3,12,-2,4,7,-1,12,6);g.DrawBezier(p,12,6,17,-1,26,4,21,12);g.DrawLines(p,new Point[]{new(3,12),new(12,21),new(21,12)});break;
            case "settings":g.DrawEllipse(p,8,8,8,8);
                var pts=Enumerable.Range(0,32).Select(i=>{double t=i*Math.PI/16,r=i%4<2?11:8.6;return new PointF((float)(12+r*Math.Cos(t)),(float)(12+r*Math.Sin(t)));}).ToArray();
                p.Width=1.6f;g.DrawPolygon(p,pts);break;
            case "attach":p.Width=1.6f;
                g.DrawLine(p,21,10,11,20);g.DrawBezier(p,11,20,5,26,-2,17,4,11);g.DrawLine(p,4,11,13,2);
                g.DrawBezier(p,13,2,18,-2,24,4,19,9);g.DrawLine(p,19,9,10,18);g.DrawBezier(p,10,18,7,21,4,17,7,14);g.DrawLine(p,7,14,16,5);break;
            case "mic":g.DrawArc(p,9,2,6,6,180,180);g.DrawLine(p,9,5,9,12);g.DrawLine(p,15,5,15,12);g.DrawArc(p,9,9,6,6,0,180);g.DrawArc(p,5,4,14,14,0,180);g.DrawLine(p,12,18,12,22);g.DrawLine(p,9,22,15,22);break;
            case "reload":g.DrawArc(p,3,3,18,18,32,315);g.DrawLines(p,new Point[]{new(21,4),new(21,10),new(15,10)});break;
            case "unknown":g.DrawRectangle(p,3,3,18,18);g.DrawEllipse(p,5,5,14,14);break;
        }
        g.Restore(state);
    }
    internal static int IconWindow()
    {
        Forms.Application.EnableVisualStyles();
        using var form=new Forms.Form{Text="Sky icon QA",Width=570,Height=245,StartPosition=Forms.FormStartPosition.CenterScreen,TopMost=true};
        int count=0;
        for(int i=0;i<exampleIcons.Length;i++){
            int at=i;
            var button=new Forms.Button{Text="",AccessibleName="",Name="UI"+(10+at),Width=54,Height=54,
                Top=26+at/8*74,Left=24+at%8*64,FlatStyle=Forms.FlatStyle.Flat,TabStop=false};
            button.FlatAppearance.BorderSize=0;
            button.Paint+=(_,args)=>DrawIcon(args.Graphics,button.ClientSize.Width,exampleIcons[at]);
            button.Click+=(_,_)=>form.Text="Sky icon QA "+(++count)+" "+exampleIcons[at];
            form.Controls.Add(button);
        }
        using var timer=new Forms.Timer{Interval=42000};timer.Tick+=(_,_)=>form.Close();timer.Start();
        form.Shown+=(_,_)=>form.Activate();Forms.Application.Run(form);return 0;
    }
    static async Task CheckIconWindow()
    {
        using var limit=new CancellationTokenSource(36000);
        var ct=limit.Token;
        using var fixture=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--test-icons"){UseShellExecute=false})!;
        var p=new SkyPointer();var cfg=new Settings{Mode=WorkMode.Background};
        var a=new Agent(cfg,p);
        try{
            Target? target=null;
            for(int i=0;i<50&&target==null;i++){await Task.Delay(80,ct);target=Win.Windows().FirstOrDefault(w=>w.Pid==fixture.Id);}
            if(target==null)throw new InvalidOperationException("icon fixture missing");
            await Agent.FocusConversation(target,ct);await Task.Delay(300,ct);
            using var feed=new ScreenFeed(Win.Center(target.Bounds));await feed.Ready(ct);await Task.Delay(330,ct);
            var menu=await Task.Run(()=>Controls.List(target,false,true),ct);
            Require(menu.Count(h=>string.IsNullOrEmpty(h.Name))>=exampleIcons.Length,"unlabeled buttons in separate program");
            int clicks=0;
            foreach(string request in new[]{"лупа","шестерёнку","самолётик","пауза","закладку","скрепка","обновить","три полоски","во весь экран","назад"}){
                string want=IconSemantics.Resolve(request)!.Key;
                var hit=await Agent.PictureButton(feed,target,request,menu,ct);
                if(hit==null){Note("declined "+request);continue;}
                int expect=Array.IndexOf(exampleIcons,want)+10;
                Require(hit.Id=="UI"+expect,"visual selection "+request);
                if(!target.Alive||target.Pid!=fixture.Id)throw new InvalidOperationException("test closed");
                await Task.Run(()=>Controls.Invoke(hit,false),ct);await Task.Delay(150,ct);
                Require(Win.Title(target.Hwnd).EndsWith(++clicks+" "+want),"clicked "+want);
            }
            Require(clicks>=8,"icon clicks "+clicks+"/10");
        }finally{if(!fixture.HasExited)fixture.CloseMainWindow();p.Close();a.Media.Dispose();}
    }
    static Task CheckSymbols()
    {
        using var sheet=new Bitmap(8*72,4*72);using var scene=Graphics.FromImage(sheet);scene.Clear(Color.FromArgb(13,20,39));
        int right=0,declined=0,wrong=0;
        foreach(int size in new[]{38,62})
        foreach(var name in exampleIcons.Append("unknown")){
            using var icon=new Bitmap(size,size);
            using(var g=Graphics.FromImage(icon))DrawIcon(g,size,name,size<48);
            int i=Array.IndexOf(exampleIcons,name);
            if(i>=0)scene.DrawImageUnscaled(icon,(i%8)*72+(72-size)/2,(i/8+(size<48?0:2))*72+(72-size)/2);
            var hit=IconShape.Identify(icon);
            if(name=="unknown"&&hit.Key==null)continue;
            if(hit.Key==name){right++;continue;}
            if(hit.Key==null)declined++;else wrong++;
            Note($"{name} {size} → {hit.Key??"?"} cost={hit.Cost:F3} margin={hit.Gap:F3}");
        }
        sheet.Save(Paths.Data("symbols.png"),System.Drawing.Imaging.ImageFormat.Png);
        Require(right==32&&wrong==0,$"32 drawings · right {right} declined {declined} wrong {wrong}");
        foreach(var (label,type) in new[]{("шестерёнку","settings"),("скрепка","attach"),("✈️","send"),("▶","play"),("пауза","pause"),("закладку","bookmark"),("btn_arrow_back","back"),("icon-refresh","reload"),("лупу","search"),("стрелку влево","back"),("уведомления","bell"),("три точки","more")})
            Require(IconSemantics.Resolve(label)?.Key==type,"alias "+label);
        return Task.CompletedTask;
    }
    static async Task CheckIconPage()
    {
        var p=new SkyPointer();var cfg=new Settings{Mode=WorkMode.Background};
        var a=new Agent(cfg,p);var desk=new SkyDesk(a){ShowActivated=false};a.Desk=desk;
        try{
            string folder=Paths.Data("public");Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"icons.html"),"""
            <html><meta charset="utf-8"><title>Проверка значков</title>
            <style>body{background:#10182b;color:white;padding:45px}button{background:#4486de;color:white;width:57px;height:53px;border:0;border-radius:22px;margin:6px;font-size:23px}</style>
            <svg width="0" height="0"><symbol id="icon-settings"><path d="M2 12 L12 2 L22 12 L12 22 Z" fill="white"/></symbol></svg>
            <button onclick="document.title='settings'"><svg width="24" height="24"><use href="#icon-settings"></use></svg></button>
            <button onclick="document.title='search'"><svg data-lucide="search" width="24" height="24"><circle cx="10" cy="10" r="7" stroke="white" fill="none"/></svg></button>
            <button onclick="document.title='favorite'">♡</button>
            <button onclick="document.title='reload'"><i class="fa-refresh"></i></button>
            <button onclick="document.title='bad'" data-testid="purchase"><svg data-icon="attach"></svg></button>
            <button onclick="document.title='bad'">⋯</button><button onclick="document.title='bad'">⋮</button></html>
            """);
            desk.FixtureDirectory=folder;desk.Show();await desk.Browse("https://sky-page.test/icons.html",true);await Task.Delay(330);
            var web=desk.Active!.CoreWebView2;
            foreach(var (req,key) in new[]{("шестерёнку","settings"),("лупу","search"),("сердечко","favorite"),("обновить","reload"),("скрепку","reload"),("три точки","reload")}){
                string result=await desk.DoOnPage("click",req,default);Note(result);await Task.Delay(130);
                Require(web.DocumentTitle==key,"website icon "+req);
            }
        }finally{desk.Close();a.Media.Dispose();p.Close();}
    }
}
