using RGBlight.UI;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace RGBlight;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\RGBlight.SingleInstance", out bool created);
        if (!created) return; // already running in the tray

        Log.Info("RGBlight starting");
        System.Windows.Forms.Application.EnableVisualStyles();

        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Dark });
        app.Resources.MergedDictionaries.Add(new ControlsDictionary());
        app.DispatcherUnhandledException += (_, e) => { Log.Error("UI error", e.Exception); e.Handled = true; };

        using var host = new AppHost(app);
        host.Start(openWindow: args.Contains("--editor"));
        app.Run();
        Log.Info("RGBlight exited");
    }
}
