using System.Globalization;

namespace SN30ProXInput;

/// <summary>
/// Records what the controller does (buttons, sticks, triggers, with timing) and plays it back
/// through the virtual Xbox controller. Recording is toggled with View+Menu, playback with
/// View+B / L3 / R3 for slots 1-3. Live input is ignored while a macro plays.
/// </summary>
sealed class MacroEngine
{
    public static readonly MacroEngine Instance = new();

    const int MaxFrames = 20000, MaxLengthMs = 120_000;

    readonly object _gate = new();
    bool _recording;
    long _recStart = -1;
    readonly List<string> _frames = new();
    string _lastFrameKey = "";

    List<(long t, XboxState s)>? _playing;
    long _playStart = -1;
    int _playIndex;

    public static bool Recording => Instance._recording;
    public static bool Playing => Instance._playing != null;

    public void ToggleRecording()
    {
        lock (_gate)
        {
            if (!_recording)
            {
                _recording = true;
                _recStart = -1;
                _frames.Clear();
                _lastFrameKey = "";
                Live.Notices.Enqueue($"Recording macro {Settings.Current.MacroRecordSlot}... press View+Menu again to stop.");
                Log.Info($"Macro recording started (slot {Settings.Current.MacroRecordSlot})");
                return;
            }
            _recording = false;
            int slot = Settings.Current.MacroRecordSlot;
            var frames = _frames.ToList();
            if (frames.Count == 0) { Live.Notices.Enqueue("Macro recording stopped - nothing was recorded."); return; }
            // finish with everything released
            long endT = long.Parse(frames[^1].Split(',')[0], CultureInfo.InvariantCulture) + 50;
            frames.Add(Encode(endT, new XboxState()));
            Settings.Update(s => s.Macros[slot - 1] = new Macro { Name = $"Macro {slot} ({endT / 1000.0:0.0} s)", Frames = frames });
            Live.Notices.Enqueue($"Macro {slot} saved ({endT / 1000.0:0.0} s). Play it with View+{PlayButton(slot)}.");
            Log.Info($"Macro {slot} saved: {frames.Count} frames, {endT} ms");
        }
    }

    public void Play(int slot)
    {
        lock (_gate)
        {
            if (_recording) return;
            var m = Settings.Current.Macros.ElementAtOrDefault(slot - 1);
            if (m == null || m.Frames.Count == 0) { Live.Notices.Enqueue($"Macro {slot} is empty - record one with View+Menu first."); return; }
            _playing = m.Frames.Select(Decode).Where(f => f.s != null).Select(f => (f.t, f.s!)).ToList();
            _playStart = -1;
            _playIndex = 0;
            Log.Info($"Playing macro {slot}");
        }
    }

    /// <summary>Records the state while recording; replaces it with the macro while playing.</summary>
    public XboxState Process(XboxState x, long now, out int wakeMs)
    {
        wakeMs = 0;
        lock (_gate)
        {
            if (_recording)
            {
                if (_recStart < 0) _recStart = now;
                long t = now - _recStart;
                string key = Encode(0, x)[2..];
                if (key != _lastFrameKey && _frames.Count < MaxFrames && t <= MaxLengthMs)
                {
                    _frames.Add(Encode(t, x));
                    _lastFrameKey = key;
                }
                if (t > MaxLengthMs) { _recording = true; ToggleRecording(); }
                return x;
            }

            if (_playing != null)
            {
                if (_playStart < 0) _playStart = now;
                long t = now - _playStart;
                while (_playIndex + 1 < _playing.Count && _playing[_playIndex + 1].t <= t) _playIndex++;
                var frame = _playing[_playIndex].s;
                if (_playIndex + 1 >= _playing.Count) { _playing = null; return frame; } // finished
                wakeMs = (int)Math.Max(1, _playing[_playIndex + 1].t - t);
                return frame;
            }
        }
        return x;
    }

    public static string PlayButton(int slot)
    {
        string action = slot switch { 1 => nameof(ShortcutAction.PlayMacro1), 2 => nameof(ShortcutAction.PlayMacro2), _ => nameof(ShortcutAction.PlayMacro3) };
        return Settings.Current.Shortcuts.TryGetValue(action, out var b) ? Buttons.Label(b) : "?";
    }

    // ---- frame format: "ms,buttons,lx,ly,rx,ry,lt,rt" ----

    static readonly string[] Bits = Buttons.All.Where(b => b is not ("LT" or "RT")).ToArray();

    static string Encode(long t, XboxState x)
    {
        int mask = 0;
        for (int i = 0; i < Bits.Length; i++) if (Buttons.Get(x, Bits[i])) mask |= 1 << i;
        return string.Join(',', t, mask, x.LX, x.LY, x.RX, x.RY, x.LT, x.RT);
    }

    static (long t, XboxState? s) Decode(string f)
    {
        try
        {
            var p = f.Split(',');
            var x = new XboxState();
            int mask = int.Parse(p[1], CultureInfo.InvariantCulture);
            for (int i = 0; i < Bits.Length; i++) if ((mask & (1 << i)) != 0) Buttons.Set(x, Bits[i], true);
            x.LX = short.Parse(p[2], CultureInfo.InvariantCulture); x.LY = short.Parse(p[3], CultureInfo.InvariantCulture);
            x.RX = short.Parse(p[4], CultureInfo.InvariantCulture); x.RY = short.Parse(p[5], CultureInfo.InvariantCulture);
            x.LT = byte.Parse(p[6], CultureInfo.InvariantCulture); x.RT = byte.Parse(p[7], CultureInfo.InvariantCulture);
            return (long.Parse(p[0], CultureInfo.InvariantCulture), x);
        }
        catch { return (0, null); }
    }
}
