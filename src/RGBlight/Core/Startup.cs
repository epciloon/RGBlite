using System.Diagnostics;

namespace RGBlight.Core;

/// <summary>
/// "Start with Windows" uses a logon task registered once by tools/install-autostart-task.ps1
/// (the per-user Run key was skipped by Windows on this machine even when enabled).
/// The task always runs "RGBlight.exe --autostart"; <see cref="AppConfig.AutoStart"/> decides whether we stay open,
/// so switching it on/off needs no admin rights.
/// </summary>
public static class Startup
{
    private static bool? _installed;

    public static bool TaskInstalled => _installed ??= Query();

    private static bool Query()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", @"/Query /TN ""\RGBlight\Autostart""")
            { UseShellExecute = false, CreateNoWindow = true });
            return p.WaitForExit(5000) && p.ExitCode == 0;
        }
        catch (Exception ex) { Log.Error("Autostart task query failed", ex); return false; }
    }
}
