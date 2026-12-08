namespace SN30ProXInput;

/// <summary>
/// Small troubleshooting log at %LOCALAPPDATA%\SN30ProXInput\log.txt (rolled over to log.old.txt at 1 MB).
/// Records connections, profile switches, shortcuts, HidHide fixes and errors.
/// </summary>
static class Log
{
    public static readonly string Dir = Environment.GetEnvironmentVariable("SN30PROXINPUT_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SN30ProXInput");
    public static readonly string FilePath = Path.Combine(Dir, "log.txt");
    static readonly object Gate = new();

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(string message, Exception? e = null) => Write("ERROR", e == null ? message : $"{message}: {e.GetType().Name}: {e.Message}");

    static void Write(string level, string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000)
                {
                    string old = Path.Combine(Dir, "log.old.txt");
                    File.Delete(old);
                    fi.MoveTo(old);
                }
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
            catch { /* logging must never break the app */ }
        }
    }
}
