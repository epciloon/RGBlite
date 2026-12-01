using Microsoft.Win32;

namespace RGBlight.Core;

/// <summary>
/// "Start with Windows" via the per-user Run key (no admin rights needed).
/// Recent Windows 11 builds only launch Run entries that are also marked enabled under
/// Explorer\StartupApproved\Run (the list Task Manager's "Startup apps" edits), so both are written.
/// </summary>
public static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "RGBlight";

    // First byte 0x02 = enabled, 0x03 = disabled (rest is a timestamp, zero is fine).
    private static readonly byte[] Enabled = { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(ValueName) is not string s || s != Command) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(ValueName) is not byte[] b || b.Length == 0 || b[0] == 0x02;
        }
    }

    public static void Set(bool enabled)
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(ApprovedKey);
        if (enabled)
        {
            run.SetValue(ValueName, Command);
            approved.SetValue(ValueName, Enabled, RegistryValueKind.Binary);
        }
        else
        {
            run.DeleteValue(ValueName, throwOnMissingValue: false);
            approved.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
