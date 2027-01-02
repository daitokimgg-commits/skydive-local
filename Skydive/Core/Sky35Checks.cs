using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Skydive;
internal static partial class Diagnostics
{
    static async Task Sky35Checks()
    {
        var hud=Agent.ReadRound([new("$4200",new(80,970)),new("4",new(880,45)),new("3",new(1030,45)),new("1:55",new(960,40)),new("$300",new(830,490)),new("Команда CT",new(150,85))],new(0,0,1920,1080));
        Require(hud is {Round:8,Left:4,Right:3,Cash:4200,CT:true,Practice:false},"read CS2 HUD without shop prices or clock");
        Require(Agent.ChooseBuy(hud).Items.Any(x=>x.Title=="M4A1-S")&&Agent.ChooseBuy(hud with{CT=false}).Items.Any(x=>x.Title=="АК-47"),"CS2 team loadouts");
        Require(Agent.ChooseBuy(hud with{Cash=800,Round=13}).Items.Single().Title=="Бронежилет"&&Agent.ChooseBuy(hud with{Cash=900}).Spend==0,"pistol and eco");
        Require(Agent.ChooseBuy(hud with{Cash=1600,Round=12}).Spend>0&&Agent.ChooseBuy(hud with{Cash=1600,Left=12}).Spend>0,"last round and match point");
        Require(Enumerable.Range(0,161).All(i=>Agent.ChooseBuy(hud with{Cash=i*100}).Spend<=i*100),"round loadout under budget");
        Require(Agent.ParseLobby("сделай закуп в кс")?.Kind=="buygame"&&Agent.ParseLobby("купи мышку в кс")==null,"CS2 auto buy vs real goods");
        var managedRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkydiveLocal",".link-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(managedRoot);
        var managedExe=Path.Combine(managedRoot,"Skydive.exe");File.WriteAllBytes(managedExe,[]);
        var managedManifest=Path.Combine(managedRoot,"host.json");
        try{
            File.WriteAllText(managedManifest,JsonSerializer.Serialize(new{name=LinkHost.Name,type="stdio",path=managedExe,allowed_origins=new[]{LinkHost.Origin}}));
            Require(LinkHost.IsManagedSkyRegistration(managedManifest),"claim stale host registered by a local Sky install");
            File.WriteAllText(managedManifest,JsonSerializer.Serialize(new{name=LinkHost.Name,type="stdio",path=managedExe,allowed_origins=new[]{"chrome-extension://other/"}}));
            Require(!LinkHost.IsManagedSkyRegistration(managedManifest),"do not claim a different extension host");
        }finally{Directory.Delete(managedRoot,true);}
        Require(LinkHost.ProtocolCompatible("3.5.0")&&LinkHost.ProtocolCompatible("3.5.2")&&LinkHost.ProtocolCompatible("3.5.3")&&
            !LinkHost.ProtocolCompatible("3.4.99")&&!LinkHost.ProtocolCompatible("3.6.0")&&LinkHost.ProtocolCompatible("3.5.4")&&LinkHost.ProtocolCompatible("3.5.5")&&LinkHost.ProtocolCompatible("3.5.6")&&LinkHost.ProtocolCompatible("3.5.7")&&LinkHost.ProtocolCompatible("3.5.8")&&LinkHost.ProtocolCompatible("3.5.9")&&LinkHost.ProtocolCompatible("3.5.10")&&LinkHost.ProtocolCompatible("3.5.11")&&!LinkHost.ProtocolCompatible("3.5.12"),"same-minor browser protocol compatibility");
        Require(LinkHost.AcceptArgs([LinkHost.Origin,"--parent-window=0"]),"registered origin");
        foreach(var args in new[]{Array.Empty<string>(),new[]{"chrome-extension://other/"},new[]{LinkHost.Origin+"x"},new[]{LinkHost.Origin,"--prepare-media"}})
            Require(!LinkHost.AcceptArgs(args),"reject unknown origin or arguments");
        foreach(int n in new[]{-1,0,1,LinkHost.Maximum+1,100}){
            bool blocked=false;
            try{await LinkHost.Read(new MemoryStream(BitConverter.GetBytes(n)),default);}
            catch(Exception e)when(e is InvalidDataException or EndOfStreamException){blocked=true;}
            Require(blocked,"malformed frame "+n);
        }
        var packet=new MemoryStream();var payload=Encoding.UTF8.GetBytes("{\"phrase\":\"Привет, мир\"}");
        await LinkHost.Write(packet,payload,default);packet.Position=0;
        Require((await LinkHost.Read(packet,default)).SequenceEqual(payload),"framing roundtrip preserves UTF-8");
        foreach(var origin in new[]{"https://localhost","http://example.org","https://127.0.0.1","https://example.org/?token=test","https://user:secret@example.com"})
            Require(!LinkBridge.Origin(origin),"reject non-origin");
        Require(BrowserCall.Parse("в браузере объясни выделенный текст") is {ReadTask:"explain",Mode:"selection"},"selected explanation route");
        Require(BrowserCall.Parse("в браузере переведи выделение на русский") is {ReadTask:"translate",Value:"русский"},"translation route");
        Require(BrowserCall.Parse("в браузере открой результат номер два") is {Action:"open",Number:2},"spoken link number");
        Require(BrowserCall.Parse("в браузере оплати заказ")==null&&!BrowserCall.IsBookmark("если запомни место в браузере"),"no purchase or indirect write");
        var key=new ActionTarget("sky-link",Guid.NewGuid().ToString(),Revision:1);
        var req=ActionRequest.Create(Guid.NewGuid(),SkyOperation.SkyLink,RiskClass.LocalWrite,key,"в браузере запомни место","в браузере запомни место");
        Require(PolicyEngine.Permit(req,key,true)&&!PolicyEngine.Permit(req with{Source=ActionSource.Web},key,true)&&
            !PolicyEngine.Permit(req,key with{Revision=2},true)&&!PolicyEngine.Permit(req,key,false),"typed action source, revision, connection");
        foreach(var phrase in new[]{"выведи окно Дискорд на главный экран","перемести Дискорд на основной монитор","перенеси Дискорд окно на главный экран"})
            Require(Agent.MoveName(phrase)=="Дискорд","window phrase "+phrase);
        Require(Agent.MoveName("не выведи окно Word на главный экран")==null,"reject negation");
        var targets=new[]{new Target(10,42001,"discord","Друзья"),new Target(11,42002,"discord","Команда"),new Target(12,42003,"keepass","Пароли")};
        Require(Agent.MatchingWindows(targets,"Discord",null).Length==2,"ambiguous process");
        Require(Agent.MatchingWindows(targets,"Команда",null).Single().Hwnd==11,"unique title");
        Require(Agent.MatchingWindows(targets,"Пароли",null).Length==0,"sensitive target excluded");
        foreach(var region in new[]{new Rect(0,0,1920,1040),new Rect(-1400,24,1366,744),new Rect(400,-1080,1100,850)})
            foreach(var initial in new[]{new Rect(5000,100,840,560),new Rect(-2200,0,3000,2160)})
                Require(region.Contains(Agent.PrimaryBounds(initial,region)),"window fits primary working area");
        var cfg=new Settings{Listen=false,Warm=false,Mode=WorkMode.Preview};
        var pointer=new SkyPointer();
        var a=new Agent(cfg,pointer);
        var studio=new Studio(cfg,a){ShowActivated=false,ShowInTaskbar=false};
        try{
            Require(studio.LinkQuickToggle.Content?.ToString()=="Sky Link · подключить браузер"&&studio.LinkQuickStatus.Text==studio.LinkStatus.Text,"homepage browser-link toggle and shared status");
            var reply=await a.Request("выведи окно Дискорд на главный экран",default);
            Require(reply.Contains("главный экран")&&a.LastStep?.Evidence.Check=="preview","safe window command preview");
            cfg.Mode=WorkMode.Background;
            foreach(var anime in new[]{false,true}){
                var seen=new HashSet<string>();
                string query=anime?"предложи аниме на вечер":"предложи фильм на вечер";
                Require(Cinema.Parse(query) is {Suggestions:true} c&&c.Anime==anime,"movie intent");
                for(int i=0;i<3;i++){
                    var picks=await a.Request(query,default);
                    Require(picks!=null&&a.Choices(picks) is {Length:3} rows&&rows.All(r=>r.Anime==anime&&seen.Add(r.Name)),"unique evening picks in 3 rounds");
                }
            }
            foreach(var name in new[]{"Достать ножи","Унесённые призраками","Интерстеллар"})a.Bookmark(Cinema.Known(name)!);
            var b=new Agent(cfg,pointer);
            Require(b.Titles.Length==3&&b.Titles.Count(x=>x.Anime)==1,"saved titles restored");
            var recent=Paths.Read<string[]>("anime-picks.json",[]).Take(6).ToArray();
            Require(b.Evening(true,"").All(x=>!recent.Contains(Cinema.Key(x.Name))),"anime rotation across restart");
            b.Project.Dispose();b.Media.Dispose();b.Link.Dispose();
            studio.RenderLibrary();
            Require(studio.LibraryRows.Children.Count==3,"library list");
            studio.LibraryQuery.Text="ножи";Require(studio.LibraryRows.Children.Count==1,"search in saved films");
            studio.LibraryQuery.Text="";
            studio.JustAnime.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(studio.LibraryRows.Children.Count==1,"anime filter");
            studio.AllFilms.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            void Render(Border card,string file){
                ((Panel)card.Parent).Children.Remove(card);
                var w=new Border{Child=card,Width=406,Padding=new Thickness(10),Background=new SolidColorBrush(Color.FromRgb(22,39,68)),UseLayoutRounding=true};
                w.Resources.MergedDictionaries.Add(studio.Resources);
                TextBlock.SetForeground(w,Brushes.White);TextBlock.SetFontFamily(w,studio.FontFamily);TextBlock.SetFontSize(w,14);
                w.Measure(new Size(406,double.PositiveInfinity));w.Arrange(new Rect(0,0,406,w.DesiredSize.Height));w.UpdateLayout();
                Snapshot(w,file);
                Require(w.ActualHeight<600&&!studio.IsVisible,"hidden card "+file);
            }
            Render(studio.LibraryCard,"saved");Render(studio.SkyLinkCard,"link");
            Require(new System.Windows.Interop.WindowInteropHelper(studio).Handle==0,"no desktop window created");
        }finally{studio.ClosingNow=true;studio.Close();a.Link.Dispose();a.Project.Dispose();a.Media.Dispose();pointer.Close();}
    }
}
