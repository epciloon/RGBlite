namespace RGBlight;

/// <summary>Tiny file logger (.rgblight/rgblight.log in the user profile), truncated when it grows past 1 MB.</summary>
public static class Log
{
    private static readonly object Gate = new();
    // Deliberately outside AppData: processes started from a packaged (MSIX) app get a private copy of AppData,
    // which gave us two diverging configs depending on who launched RGBlight.
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rgblight");
    public static readonly string LegacyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RGBlight");
    private static readonly string FilePath = Path.Combine(Dir, "rgblight.log");

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg, Exception ex = null) => Write("ERROR", ex == null ? msg : $"{msg}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
    }
}
