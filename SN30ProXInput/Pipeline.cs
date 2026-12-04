namespace SN30ProXInput;

/// <summary>Read/write Xbox buttons by name ("A", "LB", "Up", "Back", "LT", ...).</summary>
static class Buttons
{
    public static readonly string[] All =
        { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "LS", "RS", "Back", "Start", "Guide", "Up", "Down", "Left", "Right" };

    /// <summary>Friendly names for the UI (Back = View, Start = Menu, Guide = Xbox button).</summary>
    public static string Label(string b) => b switch
    {
        "Back" => "View", "Start" => "Menu", "Guide" => "Xbox button",
        "LS" => "Left stick click", "RS" => "Right stick click",
        "Up" => "D-pad Up", "Down" => "D-pad Down", "Left" => "D-pad Left", "Right" => "D-pad Right",
        _ => b,
    };

    public static bool Get(XboxState x, string b) => b switch
    {
        "A" => x.A, "B" => x.B, "X" => x.X, "Y" => x.Y, "LB" => x.LB, "RB" => x.RB,
        "LT" => x.LT > 30, "RT" => x.RT > 30, "LS" => x.LS, "RS" => x.RS,
        "Back" => x.Back, "Start" => x.Start, "Guide" => x.Guide,
        "Up" => x.Up, "Down" => x.Down, "Left" => x.Left, "Right" => x.Right,
        _ => false,
    };

    public static void Set(XboxState x, string b, bool on)
    {
        switch (b)
        {
            case "A": x.A = on; break;
            case "B": x.B = on; break;
            case "X": x.X = on; break;
            case "Y": x.Y = on; break;
            case "LB": x.LB = on; break;
            case "RB": x.RB = on; break;
            case "LT": x.LT = on ? (byte)255 : (byte)0; break;
            case "RT": x.RT = on ? (byte)255 : (byte)0; break;
            case "LS": x.LS = on; break;
            case "RS": x.RS = on; break;
            case "Back": x.Back = on; break;
            case "Start": x.Start = on; break;
            case "Guide": x.Guide = on; break;
            case "Up": x.Up = on; break;
            case "Down": x.Down = on; break;
            case "Left": x.Left = on; break;
            case "Right": x.Right = on; break;
        }
    }

    public static bool AnyPressed(XboxState x) => All.Any(b => Get(x, b));
}

/// <summary>Per-profile button remapping, including buttons the controller's own swap can't change.</summary>
static class Remapper
{
    /// <summary>Applies the profile's remaps. Keyboard targets are added to <paramref name="keysDown"/>.</summary>
    public static XboxState Apply(XboxState x, ControlProfile p, HashSet<Keys> keysDown)
    {
        if (p.Remap.Count == 0) return x;
        var o = x.Clone();

        // remapped sources stop doing their original job...
        foreach (var src in p.Remap.Keys) Buttons.Set(o, src, false);

        // ...and do the target's job instead
        foreach (var (src, dst) in p.Remap)
        {
            if (!Buttons.Get(x, src) || dst == "None") continue;
            if (dst.StartsWith("Key:", StringComparison.Ordinal))
            {
                if (Enum.TryParse<Keys>(dst[4..], out var key)) keysDown.Add(key);
            }
            else if ((src is "LT" or "RT") && (dst is "LT" or "RT"))
            {
                // trigger to trigger keeps the analog value
                byte v = src == "LT" ? x.LT : x.RT;
                if (dst == "LT") o.LT = Math.Max(o.LT, v); else o.RT = Math.Max(o.RT, v);
            }
            else Buttons.Set(o, dst, true);
        }
        return o;
    }

    /// <summary>Keyboard keys offered as remap targets.</summary>
    public static readonly Keys[] KeyTargets =
    {
        Keys.Space, Keys.Enter, Keys.Escape, Keys.Tab, Keys.Back, Keys.ShiftKey, Keys.ControlKey, Keys.Menu,
        Keys.W, Keys.A, Keys.S, Keys.D, Keys.E, Keys.Q, Keys.R, Keys.F, Keys.G, Keys.C, Keys.V, Keys.Z, Keys.X,
        Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5,
        Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.F1, Keys.F5, Keys.F11, Keys.PrintScreen,
    };

    public static string KeyLabel(Keys k) => k switch
    {
        Keys.ShiftKey => "Shift", Keys.ControlKey => "Ctrl", Keys.Menu => "Alt", Keys.Back => "Backspace",
        Keys.D1 => "1", Keys.D2 => "2", Keys.D3 => "3", Keys.D4 => "4", Keys.D5 => "5",
        _ => k.ToString(),
    };
}

/// <summary>Sends keyboard key changes for keyboard remaps (only on press/release transitions).</summary>
sealed class KeyRelay
{
    readonly HashSet<Keys> _down = new();

    public void Update(HashSet<Keys> wanted)
    {
        foreach (var k in _down.Where(k => !wanted.Contains(k)).ToList()) { Input.Key(k, false); _down.Remove(k); }
        foreach (var k in wanted.Where(k => !_down.Contains(k)).ToList()) { Input.Key(k, true); _down.Add(k); }
    }

    public void ReleaseAll() => Update(new HashSet<Keys>());
}
