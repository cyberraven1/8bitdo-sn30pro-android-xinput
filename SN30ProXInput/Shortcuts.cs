namespace SN30ProXInput;

enum ShortcutAction
{
    Screenshot, RecordClip, VolumeUp, VolumeDown, Mute,
    ToggleDesktopMode, ToggleTurbo, ToggleViewer,
    RecordMacro, PlayMacro1, PlayMacro2, PlayMacro3,
}

static class ShortcutInfo
{
    public static string Label(ShortcutAction a) => a switch
    {
        ShortcutAction.Screenshot => "Screenshot (Game Bar: Win+Alt+PrtScn)",
        ShortcutAction.RecordClip => "Save last 30 s of gameplay (Game Bar: Win+Alt+G)",
        ShortcutAction.VolumeUp => "Volume up",
        ShortcutAction.VolumeDown => "Volume down",
        ShortcutAction.Mute => "Mute / unmute",
        ShortcutAction.ToggleDesktopMode => "Desktop mode on/off (controller drives the mouse)",
        ShortcutAction.ToggleTurbo => "Pause / resume turbo",
        ShortcutAction.ToggleViewer => "Show / hide the controller view",
        ShortcutAction.RecordMacro => "Start / stop recording a macro",
        ShortcutAction.PlayMacro1 => "Play macro 1",
        ShortcutAction.PlayMacro2 => "Play macro 2",
        ShortcutAction.PlayMacro3 => "Play macro 3",
        _ => a.ToString(),
    };
}

/// <summary>
/// Hold the modifier (View by default) and press a bound button to fire a shortcut.
/// The modifier and the bound button are kept from the game while used as a shortcut.
/// A quick tap of the modifier on its own is passed to the game on release; holding it
/// on its own for longer than <see cref="HoldPassThroughMs"/> passes it through as a normal hold.
/// </summary>
sealed class ShortcutEngine
{
    const int HoldPassThroughMs = 700, TapMs = 60;

    bool _modDown, _comboUsed, _passThrough;
    long _modSince, _tapUntil;
    readonly HashSet<string> _prev = new();      // buttons pressed last time (for press edges)
    readonly HashSet<string> _consumed = new();  // buttons used in a shortcut, kept from the game until released

    public XboxState Process(XboxState x, long now, List<ShortcutAction> fired, out int wakeMs)
    {
        wakeMs = 0;
        var s = Settings.Current;
        string mod = s.ShortcutModifier;
        if (mod is not ("Back" or "Start")) { _modDown = false; return x; }

        var o = x.Clone();
        bool modNow = Buttons.Get(x, mod);

        if (modNow && !_modDown) { _modDown = true; _modSince = now; _comboUsed = false; _passThrough = false; }

        if (_modDown && modNow && !_passThrough)
        {
            foreach (var (action, button) in s.Shortcuts)
            {
                if (button == mod || button == "None" || !Buttons.Get(x, button) || _prev.Contains(button)) continue;
                if (!Enum.TryParse<ShortcutAction>(action, out var a)) continue;
                fired.Add(a);
                _consumed.Add(button);
                _comboUsed = true;
            }
            if (!_comboUsed && now - _modSince >= HoldPassThroughMs) _passThrough = true;
            else if (!_comboUsed) wakeMs = (int)(HoldPassThroughMs - (now - _modSince)); // wake to start pass-through
        }

        if (!modNow && _modDown)
        {
            _modDown = false;
            if (!_comboUsed && !_passThrough) _tapUntil = now + TapMs;   // a plain tap: send it now
        }

        // output
        bool showMod = (_modDown && _passThrough) || now < _tapUntil;
        Buttons.Set(o, mod, showMod);
        if (now < _tapUntil) wakeMs = wakeMs == 0 ? (int)(_tapUntil - now) : Math.Min(wakeMs, (int)(_tapUntil - now));

        foreach (var b in _consumed.ToList())
        {
            if (!Buttons.Get(x, b)) _consumed.Remove(b);
            else Buttons.Set(o, b, false);
        }

        _prev.Clear();
        foreach (var b in Buttons.All) if (Buttons.Get(x, b)) _prev.Add(b);
        return o;
    }
}

/// <summary>Carries out shortcut actions.</summary>
static class ShortcutRunner
{
    public static void Run(ShortcutAction a)
    {
        Log.Info($"Shortcut: {a}");
        switch (a)
        {
            case ShortcutAction.Screenshot: Input.Combo(Keys.LWin, Keys.Menu, Keys.PrintScreen); break;
            case ShortcutAction.RecordClip: Input.Combo(Keys.LWin, Keys.Menu, Keys.G); break;
            case ShortcutAction.VolumeUp: Input.Combo(Keys.VolumeUp); break;
            case ShortcutAction.VolumeDown: Input.Combo(Keys.VolumeDown); break;
            case ShortcutAction.Mute: Input.Combo(Keys.VolumeMute); break;
            case ShortcutAction.ToggleDesktopMode:
                DesktopMode.Active = !DesktopMode.Active;
                Live.Notices.Enqueue(DesktopMode.Active
                    ? "Desktop mode ON: left stick = mouse, A = click, B = right-click, right stick = scroll. View+Y to exit."
                    : "Desktop mode off: back to the Xbox controller.");
                break;
            case ShortcutAction.ToggleTurbo:
                Live.TurboPaused = !Live.TurboPaused;
                Live.Notices.Enqueue(Live.TurboPaused ? "Turbo paused." : "Turbo resumed.");
                break;
            case ShortcutAction.ToggleViewer: Live.Requests.Enqueue(UiRequest.ToggleViewer); break;
            case ShortcutAction.RecordMacro: MacroEngine.Instance.ToggleRecording(); break;
            case ShortcutAction.PlayMacro1: MacroEngine.Instance.Play(1); break;
            case ShortcutAction.PlayMacro2: MacroEngine.Instance.Play(2); break;
            case ShortcutAction.PlayMacro3: MacroEngine.Instance.Play(3); break;
        }
    }
}

enum UiRequest { ToggleViewer }
