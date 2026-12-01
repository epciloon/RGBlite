using RGBlight.UI;

namespace RGBlight;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\RGBlight.SingleInstance", out bool created);
        if (!created) return; // already running in the tray

        ApplicationConfiguration.Initialize();
        Log.Info("RGBlight starting");
        bool openEditor = args.Contains("--editor");
        Application.Run(new TrayApp(openEditor));
        Log.Info("RGBlight exited");
    }
}
