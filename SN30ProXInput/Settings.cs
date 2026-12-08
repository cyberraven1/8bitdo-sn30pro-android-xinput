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

    /// <summary>
    /// Button remapping: source button -> target. Target is another button name (see <see cref="Buttons.All"/>),
    /// "None" (disabled) or "Key:&lt;key&gt;" (a keyboard key, e.g. "Key:Space").
    /// </summary>
    public Dictionary<string, string> Remap { get; set; } = new();

    /// <summary>Response shaping for each stick (applied after the deadzone).</summary>
    public StickShape LeftStick { get; set; } = new();
    public StickShape RightStick { get; set; } = new();

    /// <summary>Swap the left and right sticks.</summary>
    public bool SwapSticks { get; set; }

    /// <summary>The D-pad moves the left stick instead (for games without D-pad support).</summary>
    public bool DpadToLeftStick { get; set; }

    [JsonIgnore] public bool IsDefault => Exe == null;

    public bool Matches(string processName, string title) =>
        Exe != null
        && string.Equals(Exe, processName, StringComparison.OrdinalIgnoreCase)
        && (string.IsNullOrWhiteSpace(TitleContains) || title.Contains(TitleContains, StringComparison.OrdinalIgnoreCase));
}

/// <summary>How a stick responds after its deadzone.</summary>
sealed class StickShape
{
    /// <summary>Response curve exponent: 1 = linear, &gt;1 = finer control near the centre, &lt;1 = faster start.</summary>
    public double Curve { get; set; } = 1.0;

    /// <summary>Percent: 100 = normal; above 100 reaches full output before the stick is fully pushed.</summary>
    public int Sensitivity { get; set; } = 100;

    /// <summary>Percent: the smallest movement jumps straight past the game's own deadzone.</summary>
    public int AntiDeadzone { get; set; }

    public bool InvertY { get; set; }

    [JsonIgnore] public bool IsDefault => Curve == 1.0 && Sensitivity == 100 && AntiDeadzone == 0 && !InvertY;

    public static readonly (string Label, double Value)[] Curves =
    {
        ("Linear", 1.0), ("Smooth centre", 1.5), ("Precise centre", 2.0), ("Fast start", 0.7),
    };
}

/// <summary>A recorded macro: button/stick frames with their times.</summary>
sealed class Macro
{
    public string Name { get; set; } = "";
    /// <summary>Frames as "ms,buttons,lx,ly,rx,ry,lt,rt" (see <see cref="MacroEngine"/>).</summary>
    public List<string> Frames { get; set; } = new();
}

/// <summary>User settings, changed from the tray menu / Settings window and saved to %APPDATA%\SN30ProXInput\settings.json.</summary>
sealed class Settings
{
    // ---- shortcuts ----

    /// <summary>Hold this button and press another to trigger a shortcut: "Back" (View), "Start" (Menu) or "None".</summary>
    public string ShortcutModifier { get; set; } = "Back";

    /// <summary>Shortcut action name (see <see cref="ShortcutAction"/>) -> button pressed together with the modifier.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new(DefaultShortcuts);

    public static readonly Dictionary<string, string> DefaultShortcuts = new()
    {
        [nameof(ShortcutAction.Screenshot)] = "RB",
        [nameof(ShortcutAction.RecordClip)] = "LB",
        [nameof(ShortcutAction.VolumeUp)] = "Up",
        [nameof(ShortcutAction.VolumeDown)] = "Down",
        [nameof(ShortcutAction.Mute)] = "Right",
        [nameof(ShortcutAction.ToggleDesktopMode)] = "Y",
        [nameof(ShortcutAction.ToggleTurbo)] = "X",
        [nameof(ShortcutAction.ToggleViewer)] = "A",
        [nameof(ShortcutAction.RecordMacro)] = "Start",
        [nameof(ShortcutAction.PlayMacro1)] = "B",
        [nameof(ShortcutAction.PlayMacro2)] = "LS",
        [nameof(ShortcutAction.PlayMacro3)] = "RS",
    };

    // ---- macros ----

    /// <summary>Three macro slots.</summary>
    public List<Macro> Macros { get; set; } = new() { new(), new(), new() };

    /// <summary>Slot (1-3) that "Record macro" records into.</summary>
    public int MacroRecordSlot { get; set; } = 1;

    // ---- desktop mode ----

    /// <summary>Mouse speed at full stick, in pixels per second.</summary>
    public int DesktopMouseSpeed { get; set; } = 1400;

    /// <summary>Scroll speed at full stick, in wheel notches per second.</summary>
    public int DesktopScrollSpeed { get; set; } = 12;

    /// <summary>Turn desktop mode on automatically whenever no game is in front (no game profile matches and the window isn't fullscreen).</summary>
    public bool AutoDesktopMode { get; set; }

    // ---- updates ----

    /// <summary>Check GitHub once a day for a newer release (only reads the public release info).</summary>
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheckUtc { get; set; }

    // ---- streaming overlay ----

    /// <summary>Overlay background: "Dark", "Green" (chroma key) or "Magenta" (chroma key).</summary>
    public string OverlayBackground { get; set; } = "Green";
    public int OverlayWidth { get; set; } = 420;
    public bool OverlayOnTop { get; set; } = true;
    public int OverlayX { get; set; } = -1;
    public int OverlayY { get; set; } = -1;

    /// <summary>Controller tuning used when no game profile matches.</summary>
    public ControlProfile? Default { get; set; }

    /// <summary>Per-game profiles, switched automatically by the game window in front.</summary>
    public List<ControlProfile> Games { get; set; } = new();

    /// <summary>The user said "No" to installing missing drivers at startup (the tray menu can still install them).</summary>
    public bool DriverPromptDeclined { get; set; }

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

    // SN30PROXINPUT_DATA_DIR redirects settings and the log (used by the automated tests).
    static readonly string Dir = Environment.GetEnvironmentVariable("SN30PROXINPUT_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SN30ProXInput");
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

        // fill in anything missing from older settings files
        while (s.Macros.Count < 3) s.Macros.Add(new Macro());
        foreach (var (action, button) in DefaultShortcuts)
            s.Shortcuts.TryAdd(action, button);
        s.MacroRecordSlot = Math.Clamp(s.MacroRecordSlot, 1, 3);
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
    public static (short x, short y) Stick(short x, short y, int deadzonePercent) => Stick(x, y, deadzonePercent, null);

    /// <summary>
    /// Full stick chain: radial deadzone (rescaled) -> response curve -> sensitivity -> anti-deadzone -> invert Y.
    /// Works on the stick's distance from centre, so the direction is never distorted.
    /// </summary>
    public static (short x, short y) Stick(short x, short y, int deadzonePercent, StickShape? shape)
    {
        bool plain = shape == null || shape.IsDefault;
        if (deadzonePercent <= 0 && plain) return (x, y);

        double fx = x / 32767.0, fy = y / 32767.0;
        double mag = Math.Sqrt(fx * fx + fy * fy);
        if (mag < 1e-6) return (0, 0);

        double m = Math.Min(1.0, mag);
        double dz = Math.Max(0, deadzonePercent) / 100.0;
        if (m <= dz) return (0, 0);
        if (dz > 0) m = (m - dz) / (1 - dz);

        if (shape != null)
        {
            if (shape.Curve > 0 && shape.Curve != 1.0) m = Math.Pow(m, shape.Curve);
            m = Math.Min(1.0, m * Math.Max(10, shape.Sensitivity) / 100.0);
            double anti = Math.Clamp(shape.AntiDeadzone, 0, 90) / 100.0;
            if (anti > 0 && m > 0) m = anti + m * (1 - anti);
        }

        double k = m / mag;
        double ox = fx * k, oy = fy * k;
        if (shape?.InvertY == true) oy = -oy;
        return (Clamp(ox), Clamp(oy));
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

/// <summary>Reads a profile exported by the Settings window, checking and tidying everything in it.</summary>
static class ProfileIO
{
    public static ControlProfile Parse(string json)
    {
        using (var doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Name", out _))
                throw new FormatException("not an SN30ProXInput profile");
        }
        var p = JsonSerializer.Deserialize<ControlProfile>(json) ?? throw new FormatException("empty file");

        p.Name = string.IsNullOrWhiteSpace(p.Name) ? "Imported profile" : p.Name.Trim();
        if (p.Name.Length > 60) p.Name = p.Name[..60];
        if (p.Exe != null) p.Exe = p.Exe.Trim();
        if (string.IsNullOrWhiteSpace(p.TitleContains)) p.TitleContains = null;

        p.LeftStickDeadzone = Math.Clamp(p.LeftStickDeadzone, 0, 40);
        p.RightStickDeadzone = Math.Clamp(p.RightStickDeadzone, 0, 40);
        p.TriggerDeadzone = Math.Clamp(p.TriggerDeadzone, 0, 40);
        p.TurboRate = Math.Clamp(p.TurboRate, 2, 30);
        p.Turbo = (p.Turbo ?? new()).Where(b => ControlProfile.TurboButtons.Contains(b)).Distinct().ToList();

        p.LeftStick = Tidy(p.LeftStick);
        p.RightStick = Tidy(p.RightStick);

        p.Remap = (p.Remap ?? new())
            .Where(kv => Buttons.All.Contains(kv.Key) && ValidTarget(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        return p;

        static StickShape Tidy(StickShape? s)
        {
            s ??= new StickShape();
            if (double.IsNaN(s.Curve) || s.Curve < 0.3 || s.Curve > 4) s.Curve = 1.0;
            s.Sensitivity = Math.Clamp(s.Sensitivity, 50, 200);
            s.AntiDeadzone = Math.Clamp(s.AntiDeadzone, 0, 50);
            return s;
        }

        static bool ValidTarget(string t) =>
            t == "None" || Buttons.All.Contains(t) ||
            (t.StartsWith("Key:", StringComparison.Ordinal) && Enum.TryParse<Keys>(t[4..], out var k) && Remapper.KeyTargets.Contains(k));
    }
}