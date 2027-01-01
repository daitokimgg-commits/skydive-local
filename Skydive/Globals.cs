global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Threading;
global using System.Threading.Tasks;

namespace Skydive;

internal static class Paths
{
    internal static bool Trial;
    internal static bool Recovery;
    internal static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkydiveLocal");
    internal static string Models = Path.Combine(AppContext.BaseDirectory, "Models");
    internal static string Data(string name) => Path.Combine(Home, name);
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal static void Save<T>(string name, T value) => SaveBytes(name, JsonSerializer.SerializeToUtf8Bytes(value, Json));
    internal static void SaveBytes(string name, byte[] bytes)
    {
        Directory.CreateDirectory(Home);
        var file = Data(name);
        string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(tmp, bytes); File.Move(tmp, file, true); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static T Read<T>(string name, T fallback)
    {
        try
        {
            var f = new FileInfo(Data(name));
            if (f.Exists && f.Length < 2_500_000)
                return JsonSerializer.Deserialize<T>(File.ReadAllBytes(f.FullName), Json) ?? fallback;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return fallback;
    }
    internal static void Log(string scope, Exception e)
    {
        // Diagnostic metadata only. Never log utterances, personal file names or screen data.
        try
        {
            var file = Data("diagnostic.log");
            if (File.Exists(file) && new FileInfo(file).Length > 100_000) File.Delete(file);
            File.AppendAllText(file, $"{DateTime.Now:s} {scope} {e.GetType().Name} {e.HResult:x} {e.TargetSite?.Name}\r\n");
        }
        catch { }
    }
}

public enum WorkMode { Background, Drive, Guide, Preview, Shared }

internal sealed class Settings
{
    public bool ProjectConnected {get;set;}
    internal volatile bool SessionPaused;
    public int ConsentVersion {get;set;}
    internal static Settings Load()
    {
        if(Paths.Recovery)return new Settings{Listen=false,Speak=false,Glass=false,Follow=false,ReducedMotion=true,DockEnabled=false,DockReplacesBar=false,ShowWeather=false,TravelWeather=false,Warm=false};
        var settings=Paths.Read("sky-settings.json",Paths.Trial?new Settings{Listen=false,Warm=false,ShowWeather=false}:new Settings());
        // Prior versions enabled monitoring by default. A stored true flag is not an opt-in.
        if(settings.ConsentVersion<1)
        {
            settings.ChatAlerts=settings.WatchButtons=settings.ChatOcr=settings.IndexVisibleChats=false;
            settings.ConsentVersion=1;
        }
        return settings;
    }
    public bool AllowDesktopCommands {get;set;}=true;
    public bool AllowFileSearch {get;set;}=true;
    public bool AllowAudioCommands {get;set;}=true;
    public bool AllowVisualFallback {get;set;}
    public bool IndexVisibleChats {get;set;}
    public bool ChatOcr {get;set;}
    public double PointerSpeed {get;set;}=1;
    public bool Listen { get; set; } = true;
    public string Microphone { get; set; } = "fifine";
    public bool Speak { get; set; } = false;
    public bool Glass { get; set; } = true;
    public bool DockEnabled { get; set; } = !Paths.Trial;
    public bool DockReplacesBar { get; set; } = !Paths.Trial;
    public bool DockAutoHide {get;set;}
    public bool DockMagnify { get; set; } = true;
    public string[]? DockPins { get; set; }
    public bool Follow { get; set; } = true;
    public bool Warm { get; set; }
    public bool DeskEnabled {get;set;}=true;
    public bool WatchButtons { get; set; }
    public double Transparency { get; set; } = .72;
    public bool Compact { get; set; }
    public OfficeLook? SampleLook {get;set;}
    public bool EditWriting {get;set;}=true;
    public Dictionary<string,string> AppNames {get;set;}=new();
    public int SkyVariant {get;set;}
    public bool Quiet {get;set;}
    public bool AutoQuiet {get;set;}=true;
    public bool Duck {get;set;}
    public bool TravelWeather { get; set; }
    public bool ShowClock { get; set; } = true;
    public bool ShowWeather { get; set; } = true;
    public bool TwelveHour { get; set; }
    public bool ShowWeekday { get; set; }
    internal bool UsesLocation => TravelWeather && (ShowWeather || ShowClock);
    public bool ChatAlerts { get; set; }
    public bool PrivateAlerts { get; set; }
    public bool Winter { get; set; }
    public bool ReducedMotion { get; set; }
    public int? Left { get; set; }
    public int? Top { get; set; }
    public WorkMode Mode { get; set; }
    public string VoiceLanguage { get; set; } = "ru";
    internal void Save()
    {
        if(Paths.Recovery)return;
        try { Paths.Save("sky-settings.json", this); }
        catch (Exception ex) { Paths.Log("save-settings", ex); }
    }
}
