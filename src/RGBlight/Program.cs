using RGBlight.Core;
using RGBlight.UI;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace RGBlight;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessShutdownParameters(uint level, uint flags);

    [STAThread]
    private static void Main(string[] args)
    {
        // Developer aids: write the logo files (RGBlite.exe --write-logo <file.ico|file.png>).
        if (args.Length == 2 && args[0] == "--write-logo")
        {
            if (args[1].EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) Logo.SaveIco(args[1]);
            else using (var b = Logo.Draw(512, withText: true)) b.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
            return;
        }
        using var mutex = new Mutex(true, @"Local\RGBlite.SingleInstance", out bool created);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\RGBlite.Show");
        // Language restart (tray menu): wait until the old instance has exited.
        if (!created && args.Contains("--restart"))
        {
            try { created = mutex.WaitOne(15000); } catch (AbandonedMutexException) { created = true; }
        }
        if (!created)
        {
            if (!args.Contains("--autostart")) show.Set(); // already running: ask that instance to open its window
            return;
        }

        bool autostart = args.Contains("--autostart");
        L.Init("auto"); // default names in a fresh config follow the Windows language
        var startConfig = AppConfig.Load();
        L.Init(startConfig.Language);
        int lang = Array.IndexOf(args, "--lang"); // developer aid: try a language without saving it
        if (lang >= 0 && lang + 1 < args.Length) L.Init(args[lang + 1]);
        if (autostart && !startConfig.AutoStart) return;

        // Get told about shutdown before OpenRGB (default level 0x280) is closed, so we can still turn the lights off.
        SetProcessShutdownParameters(0x3FF, 0);

        Log.Info(autostart ? "RGBlite starting (autostart)" : "RGBlite starting");
        System.Windows.Forms.Application.EnableVisualStyles();

        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Dark });
        app.Resources.MergedDictionaries.Add(new ControlsDictionary());
        app.DispatcherUnhandledException += (_, e) => { Log.Error("UI error", e.Exception); e.Handled = true; };

        using var host = new AppHost(app);
        host.Start(openWindow: args.Contains("--editor"));
        app.SessionEnding += (_, e) =>
        {
            Log.Info($"Session ending ({e.ReasonSessionEnding}), turning lights off");
            host.Engine.Blackout();
        };
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) host.Engine.Blackout();
            else if (e.Mode == Microsoft.Win32.PowerModes.Resume) host.Engine.EndBlackout();
        };
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(host.OpenWindow), null, -1, false);
        if (args.Contains("--all"))
            _ = Task.Delay(12000).ContinueWith(_ => app.Dispatcher.BeginInvoke(host.OpenAllDevices));
        app.Run();
        Log.Info("RGBlite exited");
    }
}
