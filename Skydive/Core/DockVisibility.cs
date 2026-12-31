using System.Windows;

namespace Skydive;

internal sealed class DockVisibility
{
    long retreatAt,invokedUntil;
    bool invoked;
    long edgeSince=-1;
    internal void Reset(){retreatAt=0;invoked=false;edgeSince=-1;}
    internal void Invoke(long now){invoked=true;invokedUntil=retreatAt=now+1000;}
    internal bool Visible(long now,bool autoHide,bool game,bool edge,bool inside,bool menu)
    {
        if(!game||!edge)edgeSince=-1;
        else{
            if(edgeSince<0)edgeSince=now;
            if(now-edgeSince>=220)Invoke(now);
        }
        if(invoked&&game&&(inside||menu||edge))invokedUntil=now+780;
        else if(invoked&&menu)invokedUntil=now+220;
        if(invoked&&now>=invokedUntil)invoked=false;
        if(game){
            if(invoked)return true;
            retreatAt=0;return false;
        }
        if(!autoHide)return true;
        if(edge||inside||menu)retreatAt=now+680;
        return retreatAt>now;
    }
    internal static bool AtEdge(Point at,bool game=false)
    {
        if(System.Windows.Forms.Screen.PrimaryScreen is not {} screen)return false;
        var b=screen.Bounds;
        if(game)return GameEdge(at,b);
        return DesktopEdge(at,b);
    }

    internal static bool DesktopEdge(Point at,System.Drawing.Rectangle b)=>
        at.X>=b.Left&&at.X<b.Right&&at.Y>=b.Bottom-5&&at.Y<b.Bottom;
    internal static bool GameEdge(Point at,System.Drawing.Rectangle b)=>
        at.X>=b.Left&&at.X<b.Right&&at.Y>=b.Bottom-2&&at.Y<b.Bottom;

    internal static bool GameName(string exe,AppEntry[] installed)
    {
        string name=exe.ToLowerInvariant();
        if(name is "explorer" or "startmenuexperiencehost" or "shellexperiencehost" or "steam" or
            "steamwebhelper" or "epicgameslauncher" or "discord" or "chrome" or "msedge" or "firefox")return false;
        if(name is "cs2" or "csgo" or "robloxplayerbeta" or "dota2" or "valorant-win64-shipping" or
            "fortniteclient-win64-shipping" or "gta5" or "gta5_enhanced" or "rustclient" or "r5apex" or
            "overwatch" or "minecraft.windows" or "league of legends" or "tslgame" or "hl2"||
            name.EndsWith("-win64-shipping",StringComparison.Ordinal))return true;
        string key=Catalog.Key(name);
        return key.Length>1&&installed.Any(a=>a.Source is SourceKind.Steam or SourceKind.Epic&&a.ProcessKey==key);
    }
    internal static bool Game(nint hwnd,AppEntry[] installed)
    {
        if(hwnd==0||Win.IsIconic(hwnd))return false;
        try{
            using var p=Process.GetProcessById(Win.Pid(hwnd));
            if(!System.Windows.Forms.Screen.FromHandle(hwnd).Primary)return false;
            var name=p.ProcessName;
            if(GameName(name,installed))return true;
            if(name.Equals("javaw",StringComparison.OrdinalIgnoreCase)&&Win.Title(hwnd).Contains("Minecraft",StringComparison.OrdinalIgnoreCase))return true;
            // Many Steam shortcuts contain only a game ID and no executable.
            if(name.ToLowerInvariant() is "steam" or "steamwebhelper" or "explorer" or "epicgameslauncher")return false;
            var path=p.MainModule?.FileName;
            return path?.Contains(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase)==true||
                path?.Contains(@"\Epic Games\",StringComparison.OrdinalIgnoreCase)==true&&
                !path.Contains(@"\Launcher\",StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
}
