using System.Diagnostics;

namespace SN30ProXInput;

/// <summary>
/// Desktop mode: the controller drives Windows instead of the virtual Xbox pad.
///   Left stick  mouse            A  left click (hold to drag)   B  right click
///   Right stick scroll           X  Enter                       Y  Escape
///   D-pad       arrow keys       LB browser back                RB browser forward
///   Menu        Start menu       LT Task View (Win+Tab)         RT switch window (Alt+Tab)
///   L3          middle click     R3 on-screen keyboard
/// Toggled with the View+Y shortcut (or the tray menu).
/// </summary>
sealed class DesktopMode
{
    // Manual choice (shortcut / tray menu) and what automatic mode would pick.
    static volatile bool _manualSet, _manual, _auto;

    /// <summary>Desktop mode is on: by manual choice, or automatically when no game is in front.</summary>
    public static bool Active => _manualSet ? _manual : Settings.Current.AutoDesktopMode && _auto;

    /// <summary>Manual on/off (View+Y or the tray menu).</summary>
    public static void Toggle() => Set(!Active);

    public static void Set(bool on)
    {
        _manual = on;
        _manualSet = true;
        Log.Info($"Desktop mode {(on ? "on" : "off")} (manual)");
    }

    /// <summary>
    /// Called by the profile resolver. With automatic desktop mode on, a manual choice only lasts
    /// until a different program comes to the front.
    /// </summary>
    public static void SetContext(bool desktop, bool programChanged)
    {
        if (programChanged && Settings.Current.AutoDesktopMode) _manualSet = false;
        if (_auto != desktop && Settings.Current.AutoDesktopMode && !_manualSet)
            Log.Info($"Desktop mode {(desktop ? "on" : "off")} (automatic)");
        _auto = desktop;
    }

    readonly HashSet<string> _held = new();
    readonly KeyRelay _keys = new();
    bool _wasActive;
    long _last;
    double _remX, _remY, _remWheel, _remHWheel;

    /// <summary>When active, turns the state into mouse/keyboard input and returns a neutral pad state.</summary>
    public XboxState Process(XboxState x, long now, out int wakeMs)
    {
        wakeMs = 0;
        if (!Active)
        {
            if (_wasActive) ReleaseAll();
            _wasActive = false;
            return x;
        }
        if (!_wasActive) { _wasActive = true; _last = now; _remX = _remY = _remWheel = _remHWheel = 0; }

        double dt = Math.Clamp((now - _last) / 1000.0, 0, 0.05);
        _last = now;
        var s = Settings.Current;

        // ---- mouse from the left stick: slow start for precision, fast at full tilt ----
        var (mx, my) = Vector(x.LX, x.LY);
        double mag = Math.Sqrt(mx * mx + my * my);
        if (mag > 0)
        {
            double speed = s.DesktopMouseSpeed * Math.Pow(mag, 2.2) / mag;
            _remX += mx * speed * dt;
            _remY += -my * speed * dt;          // stick up = mouse up
            int ix = (int)_remX, iy = (int)_remY;
            _remX -= ix; _remY -= iy;
            Input.MouseMove(ix, iy);
            wakeMs = 8;
        }

        // ---- scroll from the right stick ----
        var (sx, sy) = Vector(x.RX, x.RY);
        if (sx != 0 || sy != 0)
        {
            double notches = s.DesktopScrollSpeed * dt;
            _remWheel += sy * Math.Abs(sy) * notches * 120;
            _remHWheel += sx * Math.Abs(sx) * notches * 120;
            int w = (int)_remWheel, h = (int)_remHWheel;
            _remWheel -= w; _remHWheel -= h;
            Input.Wheel(w, false);
            Input.Wheel(h, true);
            wakeMs = 8;
        }

        // ---- buttons ----
        Edge(x.A, "A", d => Input.MouseButton(Input.Button.Left, d));
        Edge(x.B, "B", d => Input.MouseButton(Input.Button.Right, d));
        Edge(x.LS, "LS", d => Input.MouseButton(Input.Button.Middle, d));
        Edge(x.X, "X", d => { if (d) Input.Combo(Keys.Enter); });
        Edge(x.Y, "Y", d => { if (d) Input.Combo(Keys.Escape); });
        Edge(x.LB, "LB", d => { if (d) Input.Combo(Keys.BrowserBack); });
        Edge(x.RB, "RB", d => { if (d) Input.Combo(Keys.BrowserForward); });
        Edge(x.Start, "Start", d => { if (d) Input.Combo(Keys.LWin); });
        Edge(x.LT > 128, "LT", d => { if (d) Input.Combo(Keys.LWin, Keys.Tab); });
        Edge(x.RT > 128, "RT", d => { if (d) Input.Combo(Keys.Menu, Keys.Tab); });
        Edge(x.RS, "RS", d => { if (d) OpenOnScreenKeyboard(); });

        // D-pad = arrow keys, held while held (so they repeat like a keyboard)
        var arrows = new HashSet<Keys>();
        if (x.Up) arrows.Add(Keys.Up);
        if (x.Down) arrows.Add(Keys.Down);
        if (x.Left) arrows.Add(Keys.Left);
        if (x.Right) arrows.Add(Keys.Right);
        _keys.Update(arrows);

        return new XboxState(); // the game/virtual pad sees nothing while in desktop mode
    }

    void Edge(bool pressed, string name, Action<bool> onChange)
    {
        bool was = _held.Contains(name);
        if (pressed == was) return;
        if (pressed) _held.Add(name); else _held.Remove(name);
        onChange(pressed);
    }

    void ReleaseAll()
    {
        if (_held.Contains("A")) Input.MouseButton(Input.Button.Left, false);
        if (_held.Contains("B")) Input.MouseButton(Input.Button.Right, false);
        if (_held.Contains("LS")) Input.MouseButton(Input.Button.Middle, false);
        _held.Clear();
        _keys.ReleaseAll();
    }

    /// <summary>Stick vector in -1..1 with a 15% radial deadzone (rescaled).</summary>
    static (double x, double y) Vector(short sx, short sy)
    {
        double fx = sx / 32767.0, fy = sy / 32767.0;
        double mag = Math.Sqrt(fx * fx + fy * fy);
        const double dz = 0.15;
        if (mag <= dz) return (0, 0);
        double m = Math.Min(1, (mag - dz) / (1 - dz));
        return (fx / mag * m, fy / mag * m);
    }

    static void OpenOnScreenKeyboard()
    {
        try { System.Diagnostics.Process.Start(new ProcessStartInfo("osk.exe") { UseShellExecute = true }); }
        catch (Exception e) { Log.Error("Couldn't open the on-screen keyboard", e); }
    }
}
