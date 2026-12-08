using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SN30ProXInput;

/// <summary>A top-level window: its process name (without .exe) and title.</summary>
readonly record struct WindowInfo(string ProcessName, string Title, int ProcessId)
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    const uint GW_OWNER = 4;

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder s, int max);

    /// <summary>The window covers its whole monitor (a fullscreen or borderless game, or a fullscreen browser).</summary>
    public bool Fullscreen { get; init; }

    static bool CoversMonitor(IntPtr h)
    {
        var cls = new StringBuilder(64);
        GetClassName(h, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;   // the desktop itself
        if (!GetWindowRect(h, out var r)) return false;
        var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
        return r.L <= mi.Monitor.L && r.T <= mi.Monitor.T && r.R >= mi.Monitor.R && r.B >= mi.Monitor.B;
    }

    public static WindowInfo? Foreground() => From(GetForegroundWindow());

    /// <summary>Visible, titled, top-level windows of other programs (for "Add game").</summary>
    public static List<WindowInfo> OpenWindows()
    {
        var list = new List<WindowInfo>();
        int self = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && GetWindow(h, GW_OWNER) == IntPtr.Zero && GetWindowTextLength(h) > 0
                && From(h) is WindowInfo w && w.ProcessId != self
                && w.ProcessName is not ("explorer" or "TextInputHost" or "ApplicationFrameHost" or "SystemSettings"))
                list.Add(w);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static WindowInfo? From(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        GetWindowThreadProcessId(h, out uint pid);
        int len = GetWindowTextLength(h);
        var sb = new StringBuilder(len + 1);
        GetWindowText(h, sb, sb.Capacity);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return new WindowInfo(p.ProcessName, sb.ToString(), (int)pid) { Fullscreen = CoversMonitor(h) };
        }
        catch { return null; }
    }
}

/// <summary>
/// Picks the active profile from the window in front, about twice a second.
/// While this app's own windows are in front, the previous profile stays active
/// (so you can watch the viewer / edit settings without the profile changing).
/// </summary>
static class ProfileResolver
{
    static volatile ControlProfile? _active;
    public static ControlProfile Active => _active ?? Settings.Current.Default!;

    /// <summary>Raised from the resolver thread when the active profile changes to a different game/default.</summary>
    public static event Action<ControlProfile>? Switched;

    static string? _lastProcess, _lastTitle;
    static bool _lastFullscreen;

    public static void Start(CancellationToken ct)
    {
        Settings.Changed += Resolve;
        new Thread(() =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { Resolve(); } catch { }
                ct.WaitHandle.WaitOne(500);
            }
        }) { IsBackground = true, Name = "profile-resolver" }.Start();
    }

    static readonly object Gate = new();

    static void Resolve()
    {
        lock (Gate)
        {
            var w = WindowInfo.Foreground();
            bool programChanged = false;
            if (w is WindowInfo fg && fg.ProcessId != Environment.ProcessId)
            {
                programChanged = fg.ProcessName != _lastProcess;
                _lastProcess = fg.ProcessName;
                _lastTitle = fg.Title;
                _lastFullscreen = fg.Fullscreen;
            }

            var s = Settings.Current;
            ControlProfile next = s.Default!;
            if (_lastProcess != null)
            {
                // title-specific profiles win over program-only ones
                next = s.Games.Where(g => !string.IsNullOrWhiteSpace(g.TitleContains)).FirstOrDefault(g => g.Matches(_lastProcess, _lastTitle!))
                    ?? s.Games.FirstOrDefault(g => g.Matches(_lastProcess, _lastTitle!))
                    ?? s.Default!;
            }

            // Automatic desktop mode: the controller drives the mouse unless a game is in front
            // (a game profile matches, or the window in front is fullscreen).
            bool gameInFront = !next.IsDefault || _lastFullscreen;
            DesktopMode.SetContext(desktop: _lastProcess != null && !gameInFront, programChanged);

            var prev = _active;
            _active = next;   // always take the newest object (settings edits replace profiles)
            if (prev == null || !SameProfile(prev, next)) Switched?.Invoke(next);
        }
    }

    static bool SameProfile(ControlProfile a, ControlProfile b) =>
        a.Name == b.Name && a.Exe == b.Exe && a.TitleContains == b.TitleContains;
}

/// <summary>
/// Software turbo: while a turbo button is held, it is sent as repeated presses at the profile's rate.
/// The controller only sends reports when something changes, so the caller re-sends at the
/// interval returned in <c>nextToggleMs</c> while any turbo button is held.
/// </summary>
sealed class TurboEngine
{
    readonly Dictionary<string, long> _heldSince = new();

    public XboxState Apply(XboxState x, ControlProfile p, long nowMs, out int nextToggleMs)
    {
        nextToggleMs = 0;
        if (p.Turbo.Count == 0) { _heldSince.Clear(); return x; }

        var o = x.Clone();
        int half = Math.Max(10, 500 / Math.Clamp(p.TurboRate, 1, 50)); // ms pressed, then ms released
        foreach (var b in ControlProfile.TurboButtons)
        {
            bool turbo = p.Turbo.Contains(b);
            bool held = Get(x, b);
            if (!turbo || !held) { _heldSince.Remove(b); continue; }

            if (!_heldSince.TryGetValue(b, out long since)) _heldSince[b] = since = nowMs;
            long t = nowMs - since;
            bool on = (t / half) % 2 == 0;          // starts pressed immediately
            if (!on) Release(o, b);
            int wait = (int)(half - t % half);
            nextToggleMs = nextToggleMs == 0 ? wait : Math.Min(nextToggleMs, wait);
        }
        return o;
    }

    static bool Get(XboxState x, string b) => b switch
    {
        "A" => x.A, "B" => x.B, "X" => x.X, "Y" => x.Y, "LB" => x.LB, "RB" => x.RB,
        "LT" => x.LT > 30, "RT" => x.RT > 30,
        _ => false,
    };

    static void Release(XboxState x, string b)
    {
        switch (b)
        {
            case "A": x.A = false; break;
            case "B": x.B = false; break;
            case "X": x.X = false; break;
            case "Y": x.Y = false; break;
            case "LB": x.LB = false; break;
            case "RB": x.RB = false; break;
            case "LT": x.LT = 0; break;
            case "RT": x.RT = 0; break;
        }
    }
}
