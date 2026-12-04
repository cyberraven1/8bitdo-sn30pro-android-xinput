using System.Text.Json;
using System.Text.Json.Serialization;

namespace SN30ProXInput;

/// <summary>Controller tuning: used as the default, and once per game in game profiles.</summary>
sealed class ControlProfile
{
    /// <summary>Display name ("Default" for the default profile).</summary>
    public string Name { get; set; } = "Default";

    /// <summary>Game profiles only: program name without ".exe" (e.g. "msedge", "HaloInfinite").</summary>
    public string? Exe { get; set; }

    /// <summary>Game profiles only: also require this text in the window title (for cloud games in a browser).</summary>
    public string? TitleContains { get; set; }

    /// <summary>Swap A/B and X/Y.</summary>
    public bool NintendoLayout { get; set; }

    /// <summary>Radial deadzones for the sticks, in percent of full travel (0 = off).</summary>
    public int LeftStickDeadzone { get; set; }
    public int RightStickDeadzone { get; set; }

    /// <summary>Trigger deadzone in percent (0 = off): small pulls below this read as 0.</summary>
    public int TriggerDeadzone { get; set; }

    /// <summary>Buttons with turbo: any of A, B, X, Y, LB, RB, LT, RT.</summary>
    public List<string> Turbo { get; set; } = new();

    /// <summary>Turbo speed in presses per second.</summary>
    public int TurboRate { get; set; } = 10;

    public static readonly string[] TurboButtons = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT" };

    [JsonIgnore] public bool IsDefault => Exe == null;

    public bool Matches(string processName, string title) =>
        Exe != null
        && string.Equals(Exe, processName, StringComparison.OrdinalIgnoreCase)
        && (string.IsNullOrWhiteSpace(TitleContains) || title.Contains(TitleContains, StringComparison.OrdinalIgnoreCase));
}

/// <summary>User settings, changed from the tray menu / Settings window and saved to %APPDATA%\SN30ProXInput\settings.json.</summary>
sealed class Settings
{
    /// <summary>Controller tuning used when no game profile matches.</summary>
    public ControlProfile? Default { get; set; }

    /// <summary>Per-game profiles, switched automatically by the game window in front.</summary>
    public List<ControlProfile> Games { get; set; } = new();

    /// <summary>Show a notification when a game profile switches on or off.</summary>
    public bool ProfileNotifications { get; set; } = true;

    // Pre-2.2 settings (controller tuning lived at the top level). Read once and moved into Default.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool NintendoLayout { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int LeftStickDeadzone { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int RightStickDeadzone { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int TriggerDeadzone { get; set; }

    /// <summary>Remove the virtual Xbox controller from Windows while the 8BitDo is off/asleep.</summary>
    public bool HideVirtualPadWhenOff { get; set; } = true;

    /// <summary>Show a notification when the 8BitDo connects or disconnects.</summary>
    public bool ConnectionNotifications { get; set; } = true;

    /// <summary>
    /// Turn HidHide's hiding off while 8BitDo Ultimate Software / Firmware Updater is open, and back on after.
    /// Off by default: those tools only work over a USB cable, and the USB connection is never hidden.
    /// Kept as a fallback in case a tool can't find the controller.
    /// </summary>
    public bool PauseHidingFor8BitDoTools { get; set; }

    /// <summary>Set while the app has paused hiding for an 8BitDo tool, so it can be restored even after a crash.</summary>
    public bool HidingPausedByApp { get; set; }

    // ---------------- storage ----------------

    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SN30ProXInput");
    static readonly string FilePath = Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static volatile Settings _current = Load();

    /// <summary>The settings in effect. Replaced as a whole on every change, so readers never see a half-updated object.</summary>
    public static Settings Current => _current;

    /// <summary>Raised (on the thread that made the change) after every update.</summary>
    public static event Action? Changed;

    public static void Update(Action<Settings> change)
    {
        // deep copy, so profiles that other threads are reading are never modified in place
        string json = JsonSerializer.Serialize(_current, Json);
        var copy = JsonSerializer.Deserialize<Settings>(json, Json)!;
        change(copy);
        _current = copy;
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(copy, Json));
        }
        catch { /* settings still apply for this run */ }
        Changed?.Invoke();
    }

    static Settings Load()
    {
        Settings s;
        try { s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings(); }
        catch { s = new Settings(); }

        if (s.Default == null)
        {
            s.Default = new ControlProfile
            {
                NintendoLayout = s.NintendoLayout,
                LeftStickDeadzone = s.LeftStickDeadzone,
                RightStickDeadzone = s.RightStickDeadzone,
                TriggerDeadzone = s.TriggerDeadzone,
            };
            s.NintendoLayout = false;
            s.LeftStickDeadzone = s.RightStickDeadzone = s.TriggerDeadzone = 0;
        }
        s.Default.Name = "Default";
        s.Default.Exe = null;
        s.Default.TitleContains = null;
        return s;
    }

    // ---------------- Start with Windows ----------------

    static string StartupShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "SN30ProXInput.lnk");

    public static bool StartsWithWindows
    {
        get
        {
            if (!File.Exists(StartupShortcut)) return false;
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                string target = shell.CreateShortcut(StartupShortcut).TargetPath;
                return string.Equals(target, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            }
            catch { return true; }
        }
    }

    public static void SetStartWithWindows(bool enable)
    {
        if (!enable)
        {
            try { File.Delete(StartupShortcut); } catch { }
            return;
        }
        string exe = Environment.ProcessPath!;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic lnk = shell.CreateShortcut(StartupShortcut);
        lnk.TargetPath = exe;
        lnk.Arguments = "--tray";
        lnk.WorkingDirectory = Path.GetDirectoryName(exe);
        lnk.Description = "8BitDo SN30 Pro for Android -> Xbox 360 controller";
        lnk.Save();
    }

    /// <summary>If a startup shortcut exists but points at an old copy of the exe, point it here.</summary>
    public static void RepairStartupShortcut()
    {
        try
        {
            if (File.Exists(StartupShortcut) && !StartsWithWindows) SetStartWithWindows(true);
        }
        catch { }
    }
}

/// <summary>Stick and trigger shaping applied before the values go to the virtual controller.</summary>
static class Shaping
{
    /// <summary>Radial deadzone with rescaling, so the stick still reaches full deflection.</summary>
    public static (short x, short y) Stick(short x, short y, int deadzonePercent)
    {
        if (deadzonePercent <= 0) return (x, y);
        double fx = x / 32767.0, fy = y / 32767.0;
        double mag = Math.Sqrt(fx * fx + fy * fy);
        double dz = deadzonePercent / 100.0;
        if (mag <= dz) return (0, 0);
        double scaled = Math.Min(1.0, (mag - dz) / (1 - dz));
        double k = scaled / mag;
        return (Clamp(fx * k), Clamp(fy * k));
    }

    public static byte Trigger(byte v, int deadzonePercent)
    {
        if (deadzonePercent <= 0 || v == 255) return v;
        double dz = deadzonePercent / 100.0 * 255;
        if (v <= dz) return 0;
        return (byte)Math.Clamp(Math.Round((v - dz) * 255 / (255 - dz)), 0, 255);
    }

    static short Clamp(double v) => (short)Math.Clamp(Math.Round(v * 32767), short.MinValue, short.MaxValue);
}
