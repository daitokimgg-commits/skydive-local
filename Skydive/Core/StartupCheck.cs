namespace Skydive;

// Called by Setup before any optional downloads. No mutex, microphone, taskbar or profile writes.
internal static class StartupCheck
{
    internal static readonly string[] CoreFiles = ["Skydive.dll","Skydive.runtimeconfig.json",
        "coreclr.dll","hostpolicy.dll","PresentationFramework.dll","wpfgfx_cor3.dll","SkyLink/manifest.json"];
    internal static readonly string[] VoiceFiles = ["sherpa-onnx-c-api.dll","onnxruntime.dll",
        "Models/model.int8.onnx","Models/tokens.txt","Models/silero.onnx","Models/speaker.onnx","Assets/intent.onnx"];
    internal static int Check(string? directory=null)
    {
        try{
            var folder=directory??AppContext.BaseDirectory;
            bool Present(string name)=>new FileInfo(Path.Combine(folder,name)) is { Exists:true,Length:>0 };
            if(!Environment.Is64BitProcess || !OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))return 2;
            if(!CoreFiles.All(Present))return 3;
            if(!VoiceFiles.All(Present))return 4;
            return 0;
        }catch{return 5;}
    }

    internal static void Optional(string step,Action start)
    {
        try{ start(); }catch(Exception ex){Paths.Log("boot-"+step,ex);}
    }

    internal static void Failure(Exception error)
    {
        var e=error.GetBaseException();
        var advice=Paths.Recovery ? "Проверь целостность установщика и установи Sky повторно." :
            "В меню «Пуск» открой «Sky — диагностика». Настройки останутся на месте.";
        var title=$"Sky {LinkHost.Version} · ошибка запуска";
        var text=$"Не удалось открыть Sky.\n{e.GetType().Name} · 0x{e.HResult:X8}\n\n{advice}\n\nЖурнал ошибок\n{Paths.Data("diagnostic.log")}";
        try{System.Windows.Forms.MessageBox.Show(text,title,System.Windows.Forms.MessageBoxButtons.OK,
            System.Windows.Forms.MessageBoxIcon.Warning);}catch{ /* no interactive session */ }
    }
}
