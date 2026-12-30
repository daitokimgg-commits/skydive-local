using System.Windows;

namespace Skydive;

internal sealed class DockVisibility
{
    long retreatAt,invokedUntil;
    bool invoked;
    internal void Reset(){retreatAt=0;invoked=false;}
    internal void Invoke(long now){invoked=true;invokedUntil=retreatAt=now+1000;}
    internal bool Visible(long now,bool autoHide,bool game,bool edge,bool inside,bool menu)
    {
        if(invoked&&menu)invokedUntil=now+220;
        if(invoked&&now>=invokedUntil)invoked=false;
        if(game){
            if(invoked)return true;
            Reset();return false;
        }
        if(!autoHide)return true;
        if(edge||inside||menu)retreatAt=now+680;
        return retreatAt>now;
    }
    internal static bool AtEdge(Point at)
    {
        if(System.Windows.Forms.Screen.PrimaryScreen is not {} screen)return false;
        var b=screen.Bounds;
        return at.Y>=b.Bottom-4&&at.Y<b.Bottom&&Math.Abs(at.X-(b.Left+b.Width*.5))<=b.Width*.30;
    }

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
