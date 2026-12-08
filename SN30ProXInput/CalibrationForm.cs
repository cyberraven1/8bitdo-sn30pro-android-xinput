using System.Drawing.Drawing2D;

namespace SN30ProXInput;

/// <summary>Unshaped stick and trigger readings straight from the controller (before deadzones, curves, remaps).</summary>
sealed record RawSticks(short LX, short LY, short RX, short RY, byte LT, byte RT);

/// <summary>What the calibration measured, turned into settings.</summary>
sealed record CalibrationResult(int LeftDeadzone, int RightDeadzone, int TriggerDeadzone, int LeftSensitivity, int RightSensitivity);

/// <summary>The measuring logic, separate from the window so it can be tested.</summary>
sealed class CalibrationMeter
{
    public const int Sectors = 16;
    double _restL, _restR, _restT;
    readonly double[] _reachL = new double[Sectors], _reachR = new double[Sectors];

    static (double mag, double angle) Polar(short x, short y)
    {
        double fx = x / 32767.0, fy = y / 32767.0;
        return (Math.Min(1.0, Math.Sqrt(fx * fx + fy * fy)), Math.Atan2(fy, fx));
    }

    /// <summary>Sample while the sticks and triggers are untouched.</summary>
    public void AddRest(RawSticks s)
    {
        _restL = Math.Max(_restL, Polar(s.LX, s.LY).mag);
        _restR = Math.Max(_restR, Polar(s.RX, s.RY).mag);
        _restT = Math.Max(_restT, Math.Max(s.LT, s.RT) / 255.0);
    }

    /// <summary>Sample while the sticks are being rotated around their edges.</summary>
    public void AddRotation(RawSticks s)
    {
        Add(_reachL, s.LX, s.LY);
        Add(_reachR, s.RX, s.RY);

        static void Add(double[] reach, short x, short y)
        {
            var (mag, angle) = Polar(x, y);
            if (mag < 0.5) return;   // only count deliberate pushes
            int sector = (int)Math.Floor((angle + Math.PI) / (2 * Math.PI) * Sectors) % Sectors;
            reach[sector] = Math.Max(reach[sector], mag);
        }
    }

    public int LeftCovered => _reachL.Count(v => v > 0);
    public int RightCovered => _reachR.Count(v => v > 0);
    public bool RotationComplete => LeftCovered == Sectors && RightCovered == Sectors;
    public double ReachAt(bool left, int sector) => (left ? _reachL : _reachR)[sector];

    public CalibrationResult Result() => new(
        Deadzone(_restL), Deadzone(_restR), Deadzone(_restT),
        Sensitivity(_reachL), Sensitivity(_reachR));

    /// <summary>Resting drift plus a 2% margin; nothing if the stick rests dead centre.</summary>
    static int Deadzone(double rest) => rest < 0.005 ? 0 : Math.Min(40, (int)Math.Ceiling(rest * 100) + 2);

    /// <summary>If the stick can't reach full output in some direction, boost it so its weakest direction does.</summary>
    static int Sensitivity(double[] reach)
    {
        var visited = reach.Where(v => v > 0).ToList();
        if (visited.Count < Sectors) return 100;          // not fully rotated: don't guess
        double weakest = visited.Min();
        return weakest >= 0.97 ? 100 : Math.Min(200, (int)Math.Ceiling(100 / weakest));
    }
}

/// <summary>
/// Stick calibration: 1) leave the sticks alone to measure drift, 2) rotate them to measure reach,
/// then set the profile's deadzones and sensitivity from what was measured.
/// </summary>
sealed class CalibrationForm : Form
{
    enum Phase { Intro, Rest, Rotate, Done }

    readonly Label _text = new() { Bounds = new Rectangle(16, 12, 468, 58) };
    readonly Panel _view = new DoubleBufferedPanel { Bounds = new Rectangle(16, 74, 468, 200) };
    readonly ProgressBar _bar = new() { Bounds = new Rectangle(16, 282, 468, 14) };
    readonly Button _next = new() { Text = "Start", Bounds = new Rectangle(318, 306, 80, 30) };
    readonly Button _cancel = new() { Text = "Cancel", Bounds = new Rectangle(404, 306, 80, 30), DialogResult = DialogResult.Cancel };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    readonly CalibrationMeter _meter = new();
    readonly string _profileName;
    Phase _phase = Phase.Intro;
    DateTime _phaseStart;

    const double RestSeconds = 3, RotateTimeoutSeconds = 30;

    public CalibrationResult? Result { get; private set; }

    sealed class DoubleBufferedPanel : Panel { public DoubleBufferedPanel() { DoubleBuffered = true; } }

    public CalibrationForm(Icon icon, string profileName)
    {
        _profileName = profileName;
        Text = "Calibrate sticks";
        Icon = icon;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(500, 348);
        Controls.AddRange(new Control[] { _text, _view, _bar, _next, _cancel });
        CancelButton = _cancel;

        _view.Paint += (_, e) => PaintSticks(e.Graphics);
        _next.Click += (_, _) => Advance();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        FormClosed += (_, _) => _timer.Stop();
        ShowPhase();
    }

    void Advance()
    {
        switch (_phase)
        {
            case Phase.Intro: _phase = Phase.Rest; break;
            case Phase.Rotate: _phase = Phase.Done; Result = _meter.Result(); break;   // "Finish now"
            case Phase.Done: DialogResult = DialogResult.OK; Close(); return;
        }
        _phaseStart = DateTime.UtcNow;
        ShowPhase();
    }

    void ShowPhase()
    {
        _bar.Value = 0;
        switch (_phase)
        {
            case Phase.Intro:
                _text.Text = Live.Connected
                    ? "This measures stick drift and reach, then sets the deadzones and sensitivity for the profile \"" + _profileName + "\".\n\nPut the controller down, hands off the sticks and triggers, then click Start."
                    : "The controller isn't connected. Turn it on, then click Start.";
                _next.Text = "Start"; _next.Enabled = true;
                break;
            case Phase.Rest:
                _text.Text = "Step 1 of 2: don't touch the sticks or triggers...";
                _next.Enabled = false;
                break;
            case Phase.Rotate:
                _text.Text = "Step 2 of 2: slowly roll BOTH sticks around their outer edge, a few full circles each, until both rings are complete.";
                _next.Text = "Finish now"; _next.Enabled = true;
                break;
            case Phase.Done:
                var r = Result!;
                string Dz(int v) => v == 0 ? "none needed" : v + "%";
                string Sens(int v, int covered) => covered < CalibrationMeter.Sectors ? "not measured (ring incomplete)" : v == 100 ? "full reach, no change" : v + "%";
                _text.Text = $"Left stick:  deadzone {Dz(r.LeftDeadzone)}, sensitivity {Sens(r.LeftSensitivity, _meter.LeftCovered)}\n" +
                             $"Right stick: deadzone {Dz(r.RightDeadzone)}, sensitivity {Sens(r.RightSensitivity, _meter.RightCovered)}\n" +
                             $"Triggers:    deadzone {Dz(r.TriggerDeadzone)}";
                _next.Text = "Apply"; _next.Enabled = true;
                _bar.Value = 100;
                break;
        }
    }

    void Tick()
    {
        var raw = Live.Raw;
        double elapsed = (DateTime.UtcNow - _phaseStart).TotalSeconds;
        if (_phase == Phase.Rest)
        {
            if (raw != null) _meter.AddRest(raw);
            _bar.Value = (int)Math.Min(100, elapsed / RestSeconds * 100);
            if (elapsed >= RestSeconds) { _phase = Phase.Rotate; _phaseStart = DateTime.UtcNow; ShowPhase(); }
        }
        else if (_phase == Phase.Rotate)
        {
            if (raw != null) _meter.AddRotation(raw);
            _bar.Value = (_meter.LeftCovered + _meter.RightCovered) * 100 / (CalibrationMeter.Sectors * 2);
            if (_meter.RotationComplete || elapsed >= RotateTimeoutSeconds) { _phase = Phase.Done; Result = _meter.Result(); ShowPhase(); }
        }
        _view.Invalidate();
    }

    void PaintSticks(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(30, 32, 37));
        var raw = Live.Raw;
        DrawStick(g, 120, 100, "Left stick", true, raw?.LX ?? 0, raw?.LY ?? 0);
        DrawStick(g, 348, 100, "Right stick", false, raw?.RX ?? 0, raw?.RY ?? 0);
    }

    void DrawStick(Graphics g, float cx, float cy, string label, bool left, short x, short y)
    {
        const float r = 70;
        using var ring = new Pen(Color.FromArgb(90, 94, 104), 2);
        g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);

        // sectors reached so far
        using var done = new Pen(Color.FromArgb(82, 210, 115), 6);
        for (int i = 0; i < CalibrationMeter.Sectors; i++)
        {
            if (_meter.ReachAt(left, i) <= 0) continue;
            float sweep = 360f / CalibrationMeter.Sectors;
            float start = -180 + i * sweep;       // meter angles are atan2(y up, x); screen y is down
            g.DrawArc(done, cx - r - 6, cy - r - 6, (r + 6) * 2, (r + 6) * 2, -(start + sweep), sweep);
        }

        float px = cx + x / 32767f * r, py = cy - y / 32767f * r;
        using var dot = new SolidBrush(Color.FromArgb(235, 237, 242));
        g.FillEllipse(dot, px - 7, py - 7, 14, 14);
        using var text = new SolidBrush(Color.FromArgb(160, 165, 178));
        using var fmt = new StringFormat { Alignment = StringAlignment.Center };
        g.DrawString(label, Font, text, cx, cy + r + 12, fmt);
    }
}
