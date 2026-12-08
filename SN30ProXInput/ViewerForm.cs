using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SN30ProXInput;

/// <summary>
/// Live view of the Xbox controller state being sent to Windows, drawn as the black
/// 8BitDo SN30 Pro for Android (Xbox Cloud Gaming edition).
///
/// Geometry source: 8BitDo's own orthographic front render of this controller
/// (8bitdo.com/images/2020/sn30pro_xcloud/mapping.png, 814x762, right half shown).
/// The body outline is the traced silhouette of that render (pixel-exact edge points),
/// mirrored about the centre line x = 205; every button, ring and radius below was
/// measured on the same render. Everything is drawn in those render pixels and scaled
/// into the window as one unit, so proportions match the real controller.
/// </summary>
sealed class ViewerForm : Form
{
    const int W = 760, H = 452;

    // ---- render space -> window space ----
    const float CenterLine = 205;                 // render x of the controller's centre line
    const float DrawScale = 0.84f;
    const float RenderTop = 206, OffsetY = 72;    // render y 206 maps to window y 72

    static float M(float x) => CenterLine * 2 - x; // mirror across the centre line

    // ---- traced silhouette (right half, clockwise from the end of the flat top edge) ----
    const float TopY = 239;            // flat top edge
    const float TopFlatEnd = 440;      // the corner starts here (hidden under RB in the render)
    static readonly PointF CornerJoin = new(520, 270);
    static readonly PointF[] RightOutline =
    {
        new(520,270), new(528,276), new(536,283), new(544,291), new(552,300), new(557,306), new(561,312),
        new(565,318), new(568,324), new(571,330), new(574,336), new(577,342), new(579,348), new(581,354),
        new(583,360), new(585,366), new(586,372), new(587,378), new(588,384), new(589,390), new(589.5f,396),
        new(590,402), new(590,408), new(589.5f,414), new(589,420), new(588.5f,426), new(587,432), new(586,438),
        new(585,444), new(583,450), new(582,456), new(580,462), new(578,468), new(575.5f,474), new(572.5f,480),
        new(569,486), new(565.5f,492), new(561,498), new(557,504), new(552,511), new(546,518), new(540,524),
        new(534,530), new(528,534.5f), new(522,540), new(516,544), new(510,548), new(504,551), new(498,554),
        new(492,557), new(486,560), new(480,562), new(474,564), new(468,566), new(462,567), new(456,568),
        new(450,570), new(444,571), new(426,571), new(408,571), new(402,570), new(396,569), new(390,568),
        new(384,567), new(378,565), new(372,563), new(366,561), new(360,559), new(354,556), new(348,554),
        new(342,555), new(336,557), new(330,558), new(324,560), new(318,562), new(312,561), new(306,559),
        new(300,558), new(294,557), new(288,555), new(282,553), new(276,550), new(270,546), new(264,542),
        new(258,536), new(252,534),
    };
    const float CenterBottomY = 534;   // underside between the sticks

    // ---- measured parts (render pixels) ----
    static readonly PointF XboxC = new(205, 326.5f); const float XboxR = 31;
    static readonly PointF LedC = new(205, 279);
    static readonly PointF ViewC = new(150, 369.5f), MenuC = new(260, 369.5f); const float SmallR = 17;
    static readonly PointF YC = new(430.5f, 316), XC = new(358.5f, 368.5f), BC = new(503, 368.5f), AC = new(430.5f, 423.5f);
    const float FaceR = 27.5f;
    static readonly PointF RStick = new(316, 476.5f), LStick = new(M(316), 476.5f);
    const float RingR = 69, GapR = 49.5f, CapR = 34, DishR = 25.5f, StickTravel = 12;
    static readonly PointF HeartC = new(431, 503); const float HeartR = 23;
    static readonly PointF StarC = new(M(431), 503); const float StarR = 19.5f;
    static readonly PointF DPadC = new(M(430.5f), 369); const float DPadHalf = 66, DPadArmHalf = 24.3f;
    static readonly PointF LogoC = new(205, 418);
    // shoulders wrap the top corners: RB covers x >= 344 down to y 266; RT sits just behind it
    const float BumperFromX = 344, BumperMaxY = 266, BumperOut = 7;
    const float TriggerFromX = 356, TriggerToX = 500, TriggerMaxY = 258, TriggerOut = 15;

    // ---- colours ----
    static readonly Color BgTop = Color.FromArgb(50, 53, 61);
    static readonly Color BgBottom = Color.FromArgb(28, 30, 35);
    static readonly Color TextMain = Color.FromArgb(235, 237, 242);
    static readonly Color TextDim = Color.FromArgb(160, 165, 178);

    static readonly Color ShellTop = Color.FromArgb(70, 71, 76);
    static readonly Color ShellBottom = Color.FromArgb(36, 37, 41);
    static readonly Color EdgeLight = Color.FromArgb(120, 122, 128);
    static readonly Color PartDark = Color.FromArgb(24, 25, 28);
    static readonly Color Rim = Color.FromArgb(92, 94, 100);
    static readonly Color IconColor = Color.FromArgb(165, 168, 175);

    static readonly Color Glow = Color.FromArgb(82, 210, 115);   // pressed highlight (Xbox green)
    static readonly Color LetterA = Color.FromArgb(134, 208, 45);
    static readonly Color LetterB = Color.FromArgb(240, 90, 74);
    static readonly Color LetterX = Color.FromArgb(61, 183, 240);
    static readonly Color LetterY = Color.FromArgb(232, 210, 58);
    static readonly Color StatusGreen = Color.FromArgb(70, 200, 95);
    static readonly Color StatusYellow = Color.FromArgb(240, 195, 50);

    readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    object? _lastDrawn;
    string _lastKey = "";
    readonly Font _small = new("Segoe UI", 8.5f);
    readonly Font _status = new("Segoe UI Semibold", 11f);
    readonly Font _mono = new("Consolas", 9.5f);
    // fonts used inside the scaled controller drawing (sizes in render pixels)
    static readonly Font _face = new("Segoe UI", 27f, FontStyle.Regular, GraphicsUnit.Pixel);
    static readonly Font _shoulder = new("Segoe UI Semibold", 17f, FontStyle.Regular, GraphicsUnit.Pixel);
    static readonly Font _logo = new("Georgia", 21f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
    bool _allowClose;

    /// <summary>Raised when the user closes the window (it is hidden, not closed).</summary>
    public event EventHandler? HiddenToTray;

    public ViewerForm()
    {
        Text = "SN30ProXInput - live controller view";
        BackColor = BgBottom;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        float s = DeviceDpi / 96f;
        ClientSize = new Size((int)(W * s), (int)(H * s));

        // Redraw only when something on screen changed (each controller update creates a new state object).
        _timer.Tick += (_, _) =>
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            var cur = Live.Current;
            string key = $"{Live.Status}|{Live.Connected}|{Live.VirtualPad}|{Live.VigemAvailable}|{Live.Stats}|{Live.Player2Connected}|" +
                         $"{Live.TurboPaused}|{DesktopMode.Active}|{MacroEngine.Recording}|{MacroEngine.Playing}|" +
                         $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(ProfileResolver.Active)}";
            if (ReferenceEquals(cur, _lastDrawn) && key == _lastKey) return;
            _lastDrawn = cur;
            _lastKey = key;
            Invalidate();
        };
        _timer.Start();

        // Closing the window only hides it; the controller keeps working in the background.
        FormClosing += (_, e) =>
        {
            if (_allowClose || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Close for real (used when exiting the app).</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        _timer.Stop();
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float dpi = DeviceDpi / 96f;
        g.ScaleTransform(dpi, dpi);

        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, W, H), BgTop, BgBottom, 90f))
            g.FillRectangle(bg, 0, 0, W, H);

        var x = Live.Current ?? new XboxState();

        // ---- status (window space) ----
        using (var dot = new SolidBrush(Live.Connected ? StatusGreen : StatusYellow))
            g.FillEllipse(dot, 20, 17, 12, 12);
        Label(g, Live.Status, _status, TextMain, 40, 12);
        string virt = Live.DriverProblem != null ? "Virtual Xbox 360 controller: OFF - ViGEmBus stopped working (tray menu > Install / check drivers)"
                    : !Live.VigemAvailable ? "Virtual Xbox 360 controller: OFF (ViGEmBus not installed - view only)"
                    : Live.VirtualPad ? "Virtual Xbox 360 controller: ACTIVE"
                    : "Virtual Xbox 360 controller: unplugged until the 8BitDo turns on";
        Label(g, virt, _small, Live.VirtualPad ? StatusGreen : StatusYellow, 40, 34);

        var st = ProfileResolver.Active;
        var tweaks = new List<string> { $"Profile: {st.Name}" };
        if (st.NintendoLayout) tweaks.Add("Nintendo");
        if (st.LeftStickDeadzone > 0) tweaks.Add($"L dz {st.LeftStickDeadzone}%");
        if (st.RightStickDeadzone > 0) tweaks.Add($"R dz {st.RightStickDeadzone}%");
        if (st.TriggerDeadzone > 0) tweaks.Add($"trig dz {st.TriggerDeadzone}%");
        if (st.Turbo.Count > 0) tweaks.Add($"turbo {st.TurboRate}/s");
        Label(g, string.Join("  ·  ", tweaks), _small, TextDim, 470, 34);
        Label(g, "Closing this window keeps it running in the tray", _small, TextDim, 470, 14);
        // connection stats + mode badges
        if (Live.Connected) Label(g, Live.Stats, _small, TextDim, 20, H - 52);
        var badges = new List<(string text, Color color)>();
        if (Live.Player2Connected) badges.Add(("PLAYER 2 CONNECTED", Color.FromArgb(90, 160, 240)));
        if (DesktopMode.Active) badges.Add(("DESKTOP MODE", Color.FromArgb(245, 158, 40)));
        if (MacroEngine.Recording) badges.Add(("● RECORDING MACRO", Color.FromArgb(235, 70, 70)));
        if (MacroEngine.Playing) badges.Add(("▶ PLAYING MACRO", Color.FromArgb(82, 210, 115)));
        if (Live.TurboPaused) badges.Add(("TURBO PAUSED", Color.FromArgb(200, 200, 200)));
        float bx = W - 20;
        foreach (var (text, color) in badges)
        {
            var size = g.MeasureString(text, _small);
            bx -= size.Width + 12;
            using (var path = Rounded(new RectangleF(bx, H - 55, size.Width + 8, size.Height + 4), 6))
            using (var b = new SolidBrush(Color.FromArgb(60, color)))
            using (var pen = new Pen(color, 1.2f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            Label(g, text, _small, color, bx + 4, H - 53);
        }

        string nums = $"LX {x.LX,6}  LY {x.LY,6}   RX {x.RX,6}  RY {x.RY,6}   LT {x.LT,3}  RT {x.RT,3}";
        Label(g, nums, _mono, TextDim, 118, H - 28);

        // ---- controller (render space) ----
        var state = g.Save();
        g.TranslateTransform(W / 2f, OffsetY);
        g.ScaleTransform(DrawScale, DrawScale);
        g.TranslateTransform(-CenterLine, -RenderTop);
        RenderController(g, x);
        g.Restore(state);
    }

    /// <summary>Draws the controller in render coordinates (also used by the verification overlay).</summary>
    internal static void RenderController(Graphics g, XboxState x)
    {
        var outline = CachedOutline;
        DrawShoulders(g, outline, x);
        DrawBody(g, outline);
        DrawDPad(g, x);
        DrawStar(g);
        DrawXbox(g, x.Guide);
        DrawSmallButton(g, ViewC, x.Back, ViewIcon);
        DrawSmallButton(g, MenuC, x.Start, MenuIcon);
        DrawFace(g, YC, "Y", LetterY, x.Y);
        DrawFace(g, XC, "X", LetterX, x.X);
        DrawFace(g, BC, "B", LetterB, x.B);
        DrawFace(g, AC, "A", LetterA, x.A);
        DrawHeart(g);
        DrawLogo(g);
        DrawStick(g, LStick, x.LX, x.LY, x.LS);
        DrawStick(g, RStick, x.RX, x.RY, x.RS);
    }

    // ================= Body =================

    /// <summary>Closed silhouette: traced right half + its mirror image.</summary>
    static GraphicsPath Outline()
    {
        var p = new GraphicsPath();
        // top edge, left corner end -> right corner start
        p.AddLine(M(TopFlatEnd), TopY, TopFlatEnd, TopY);
        // right top corner (under RB in the render): smooth join into the traced curve
        p.AddBezier(TopFlatEnd, TopY, TopFlatEnd + 27, TopY, CornerJoin.X - 27, CornerJoin.Y - 20, CornerJoin.X, CornerJoin.Y);
        // traced right end + right half of the underside
        p.AddCurve(RightOutline, 0.35f);
        // flat underside between the sticks
        p.AddLine(RightOutline[^1].X, CenterBottomY, M(RightOutline[^1].X), CenterBottomY);
        // mirrored left half, walked in reverse so the outline stays clockwise
        var left = RightOutline.Reverse().Select(pt => new PointF(M(pt.X), pt.Y)).ToArray();
        p.AddCurve(left, 0.35f);
        p.AddBezier(M(CornerJoin.X), CornerJoin.Y, M(CornerJoin.X - 27), CornerJoin.Y - 20, M(TopFlatEnd + 27), TopY, M(TopFlatEnd), TopY);
        p.CloseFigure();
        return p;
    }

    static void DrawBody(Graphics g, GraphicsPath outline)
    {
        var bounds = outline.GetBounds();

        using (var shadow = (GraphicsPath)outline.Clone())
        using (var sb = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
        {
            using var m = new Matrix(); m.Translate(0, 7); shadow.Transform(m);
            g.FillPath(sb, shadow);
        }

        using (var fill = new LinearGradientBrush(bounds, ShellTop, ShellBottom, 90f))
        {
            // light at the top, darkening downward
            fill.Blend = new Blend { Factors = new[] { 0f, 0.25f, 0.7f, 1f }, Positions = new[] { 0f, 0.35f, 0.75f, 1f } };
            g.FillPath(fill, outline);
        }

        // soft sheen across the upper face
        using (var sheenPath = new GraphicsPath())
        {
            sheenPath.AddEllipse(bounds.X + 90, bounds.Y - 110, bounds.Width - 180, 300);
            using var sheen = new PathGradientBrush(sheenPath)
            {
                CenterColor = Color.FromArgb(30, 255, 255, 255),
                SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) },
            };
            var st = g.Save();
            g.SetClip(outline, CombineMode.Intersect);
            g.FillPath(sheen, sheenPath);
            g.Restore(st);
        }

        // thin light rim around the edge, as on the real shell (stronger along the top)
        using (var rimBrush = new LinearGradientBrush(bounds, Color.FromArgb(150, EdgeLight), Color.FromArgb(70, EdgeLight), 90f))
        using (var rim = new Pen(rimBrush, 1.6f) { LineJoin = LineJoin.Round })
            g.DrawPath(rim, outline);
    }

    // ================= Shoulders =================

    static void DrawShoulders(Graphics g, GraphicsPath outline, XboxState x)
    {
        // Triggers: a band just behind the bumpers, following the top corners.
        ShoulderBand(g, outline, TriggerOut, new RectangleF(TriggerFromX, 150, TriggerToX - TriggerFromX, TriggerMaxY - 150), x.RT, true);
        ShoulderBand(g, outline, TriggerOut, new RectangleF(M(TriggerToX), 150, TriggerToX - TriggerFromX, TriggerMaxY - 150), x.LT, true);
        // Bumpers: band hugging the top edge, wrapping around each corner.
        ShoulderBand(g, outline, BumperOut, new RectangleF(BumperFromX, 150, 700 - BumperFromX, BumperMaxY - 150), x.RB ? (byte)255 : (byte)0, false);
        ShoulderBand(g, outline, BumperOut, new RectangleF(-290, 150, M(BumperFromX) + 290, BumperMaxY - 150), x.LB ? (byte)255 : (byte)0, false);

        // labels
        var turbo = ProfileResolver.Active.Turbo;
        string T(string b) => turbo.Contains(b) ? " TURBO" : "";
        Centered(g, $"RT {x.RT}{T("RT")}", _shoulder, x.RT > 0 ? Glow : TextDim, (TriggerFromX + TriggerToX) / 2, TopY - TriggerOut - 16);
        Centered(g, $"LT {x.LT}{T("LT")}", _shoulder, x.LT > 0 ? Glow : TextDim, M((TriggerFromX + TriggerToX) / 2), TopY - TriggerOut - 16);
        Centered(g, turbo.Contains("RB") ? "RB\nTURBO" : "RB", _shoulder, x.RB ? Glow : TextDim, 572, turbo.Contains("RB") ? 268 : 262);
        Centered(g, turbo.Contains("LB") ? "LB\nTURBO" : "LB", _shoulder, x.LB ? Glow : TextDim, M(572), turbo.Contains("LB") ? 268 : 262);
    }

    // The controller's shapes never change, so they're built once and reused (drawing happens on the UI thread only).
    static GraphicsPath? _outlineCache;
    static GraphicsPath CachedOutline => _outlineCache ??= Outline();
    static readonly Dictionary<(float, RectangleF), Region> BandCache = new();

    static void ShoulderBand(Graphics g, GraphicsPath outline, float outset, RectangleF clip, byte value, bool analog)
    {
        if (!BandCache.TryGetValue((outset, clip), out var region))
        {
            using var band = (GraphicsPath)outline.Clone();
            using (var pen = new Pen(Color.Black, outset * 2) { LineJoin = LineJoin.Round })
                band.Widen(pen);
            region = new Region(band);
            region.Intersect(clip);
            using (var bodyRegion = new Region(outline)) region.Exclude(bodyRegion);
            BandCache[(outset, clip)] = region;
        }

        using (var b = new SolidBrush(analog ? PartDark : Color.FromArgb(52, 53, 58)))
            g.FillRegion(b, region);

        if (value > 0)
        {
            var st = g.Save();
            g.SetClip(region, CombineMode.Intersect);
            using var gb = new SolidBrush(Glow);
            if (analog)
            {
                // fill from the centre side outward in proportion to how far the trigger is pulled
                bool right = clip.X > CenterLine;
                float w = clip.Width * value / 255f;
                g.FillRectangle(gb, right ? clip.X : clip.Right - w, clip.Y, w, clip.Height);
            }
            else g.FillRegion(gb, region);
            g.Restore(st);
        }
    }

    // ================= D-pad =================

    static void DrawDPad(Graphics g, XboxState x)
    {
        float cx = DPadC.X, cy = DPadC.Y, h = DPadHalf, a = DPadArmHalf;

        using var cross = CrossPath(cx, cy, h, a, 5);
        using var recess = CrossPath(cx, cy, h + 3.5f, a + 3.5f, 8);

        using (var rb = new SolidBrush(Color.FromArgb(170, 10, 10, 12))) g.FillPath(rb, recess);
        using (var fill = new LinearGradientBrush(new RectangleF(cx - h, cy - h, h * 2, h * 2), Color.FromArgb(56, 57, 62), PartDark, 90f))
            g.FillPath(fill, cross);

        void Arm(bool on, RectangleF r)
        {
            if (!on) return;
            var st = g.Save();
            g.SetClip(cross, CombineMode.Intersect);
            using var gb = new SolidBrush(Glow);
            g.FillRectangle(gb, r);
            g.Restore(st);
        }
        Arm(x.Up, new RectangleF(cx - a, cy - h, a * 2, h - a));
        Arm(x.Down, new RectangleF(cx - a, cy + a, a * 2, h - a));
        Arm(x.Left, new RectangleF(cx - h, cy - a, h - a, a * 2));
        Arm(x.Right, new RectangleF(cx + a, cy - a, h - a, a * 2));

        using (var edge = new Pen(Color.FromArgb(70, 255, 255, 255), 1.3f)) g.DrawPath(edge, cross);

        // embossed arrows: base 31 from centre, tip 56.5 from centre, 22 tall (measured)
        Arrow(g, cx, cy, 0, x.Up);
        Arrow(g, cx, cy, 180, x.Down);
        Arrow(g, cx, cy, 270, x.Left);
        Arrow(g, cx, cy, 90, x.Right);

        using var dimplePath = new GraphicsPath();
        dimplePath.AddEllipse(cx - 13, cy - 13, 26, 26);
        using var db = new PathGradientBrush(dimplePath)
        {
            CenterColor = Color.FromArgb(16, 16, 18),
            SurroundColors = new[] { Color.FromArgb(62, 63, 68) },
        };
        g.FillPath(db, dimplePath);
    }

    static GraphicsPath CrossPath(float cx, float cy, float h, float a, float r)
    {
        var p = new GraphicsPath { FillMode = FillMode.Winding };
        p.AddPath(Rounded(new RectangleF(cx - a, cy - h, a * 2, h * 2), r), false);
        p.AddPath(Rounded(new RectangleF(cx - h, cy - a, h * 2, a * 2), r), false);
        return p;
    }

    static void Arrow(Graphics g, float cx, float cy, float angle, bool on)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(angle);
        var pts = new[] { new PointF(0, -56.5f), new PointF(11, -31), new PointF(-11, -31) };
        using var b = new SolidBrush(on ? Color.FromArgb(30, 90, 45) : Color.FromArgb(74, 76, 82));
        g.FillPolygon(b, pts);
        using var pen = new Pen(Color.FromArgb(on ? 60 : 110, 0, 0, 0), 1.2f);
        g.DrawPolygon(pen, pts);
        g.Restore(st);
    }

    // ================= Centre =================

    static void DrawXbox(Graphics g, bool on)
    {
        float cx = XboxC.X, cy = XboxC.Y, r = XboxR;

        Circle(g, LedC.X, LedC.Y, 3.4f, Live.Connected ? Color.FromArgb(240, 244, 248) : Color.FromArgb(72, 74, 80));
        if (Live.Connected)
            using (var halo = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
                g.FillEllipse(halo, LedC.X - 8, LedC.Y - 8, 16, 16);

        if (on)
            using (var halo = new SolidBrush(Color.FromArgb(90, Glow)))
                g.FillEllipse(halo, cx - r - 9, cy - r - 9, (r + 9) * 2, (r + 9) * 2);

        Circle(g, cx, cy + 3, r, Color.FromArgb(120, 0, 0, 0));
        using var sphere = new GraphicsPath();
        sphere.AddEllipse(cx - r, cy - r, r * 2, r * 2);
        using (var sb = new PathGradientBrush(sphere)
        {
            CenterPoint = new PointF(cx - 8, cy - 11),
            CenterColor = on ? Color.FromArgb(210, 255, 220) : Color.White,
            SurroundColors = new[] { on ? Glow : Color.FromArgb(150, 154, 162) },
        })
            g.FillPath(sb, sphere);
        using (var edge = new Pen(Color.FromArgb(90, 0, 0, 0), 1.2f)) g.DrawPath(edge, sphere);

        // the sphere's X: two curved arms crossing above centre, clipped to the sphere
        var st = g.Save();
        g.SetClip(sphere, CombineMode.Intersect);
        using var pen = new Pen(Color.FromArgb(32, 33, 36), 9f);
        g.DrawBezier(pen, cx - 28, cy - 30, cx - 10, cy - 18, cx + 6, cy + 2, cx + 20, cy + 34);
        g.DrawBezier(pen, cx + 28, cy - 30, cx + 10, cy - 18, cx - 6, cy + 2, cx - 20, cy + 34);
        g.Restore(st);
    }

    delegate void IconDrawer(Graphics g, float cx, float cy, Color c);

    static void DrawSmallButton(Graphics g, PointF c, bool on, IconDrawer icon)
    {
        float r = SmallR;
        Circle(g, c.X, c.Y + 2.5f, r, Color.FromArgb(120, 0, 0, 0));
        Circle(g, c.X, c.Y, r, on ? Glow : Color.FromArgb(14, 14, 16));
        using (var capPath = new GraphicsPath())
        {
            capPath.AddEllipse(c.X - r + 2, c.Y - r + 2, (r - 2) * 2, (r - 2) * 2);
            using var cb = new PathGradientBrush(capPath)
            {
                CenterPoint = new PointF(c.X - r * 0.25f, c.Y - r * 0.45f),
                CenterColor = on ? Color.FromArgb(160, 245, 180) : Color.FromArgb(96, 98, 104),
                SurroundColors = new[] { on ? Glow : Color.FromArgb(26, 26, 29) },
            };
            g.FillPath(cb, capPath);
        }
        icon(g, c.X, c.Y + 1, on ? Color.FromArgb(20, 60, 30) : IconColor);
    }

    static void ViewIcon(Graphics g, float cx, float cy, Color c)
    {
        using var pen = new Pen(c, 2.2f);
        g.DrawLines(pen, new[] { new PointF(cx - 2, cy - 7), new PointF(cx - 8, cy - 7), new PointF(cx - 8, cy + 1), new PointF(cx - 4, cy + 1) });
        g.DrawRectangle(pen, cx - 4, cy - 3, 11, 9);
    }

    static void MenuIcon(Graphics g, float cx, float cy, Color c)
    {
        using var pen = new Pen(c, 2.6f);
        for (int i = -1; i <= 1; i++) g.DrawLine(pen, cx - 8, cy + i * 5f, cx + 8, cy + i * 5f);
    }

    static void DrawStar(Graphics g)
    {
        float cx = StarC.X, cy = StarC.Y, r = StarR;
        Circle(g, cx, cy + 2, r, Color.FromArgb(110, 0, 0, 0));
        using (var ring = new Pen(Color.FromArgb(14, 14, 16), 2.4f)) g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);
        Circle(g, cx, cy, r - 1.2f, Color.FromArgb(44, 45, 49));
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double ang = -Math.PI / 2 + i * Math.PI / 5;
            float rr = i % 2 == 0 ? 11f : 4.6f;
            pts[i] = new PointF(cx + (float)(Math.Cos(ang) * rr), cy + 0.8f + (float)(Math.Sin(ang) * rr));
        }
        using var pen = new Pen(Color.FromArgb(20, 20, 22), 2.2f) { LineJoin = LineJoin.Round };
        g.DrawPolygon(pen, pts);
    }

    static void DrawHeart(Graphics g)
    {
        // round button below the face buttons: thin double ring and a dithered pixel heart (not mapped)
        float cx = HeartC.X, cy = HeartC.Y, r = HeartR;
        using (var outer = new Pen(Color.FromArgb(18, 18, 20), 2f)) g.DrawEllipse(outer, cx - r, cy - r, r * 2, r * 2);
        Circle(g, cx, cy, r - 1, Color.FromArgb(52, 53, 58));
        using (var inner = new Pen(Color.FromArgb(18, 18, 20), 1.6f)) g.DrawEllipse(inner, cx - 16, cy - 16, 32, 32);

        string[] heart = { ".XX.XX.", "XXXXXXX", "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };
        const float p = 3.3f;
        float ox = cx - p * 3.5f, oy = cy - p * 3f + 1;
        using var b = new SolidBrush(Color.FromArgb(16, 16, 18));
        for (int row = 0; row < heart.Length; row++)
            for (int col = 0; col < heart[row].Length; col++)
                if (heart[row][col] == 'X' && (row + col) % 2 == 0)
                    g.FillRectangle(b, ox + col * p, oy + row * p, p, p);
    }

    static void DrawLogo(Graphics g)
    {
        Centered(g, "8BitDo", _logo, Color.FromArgb(110, 0, 0, 0), LogoC.X, LogoC.Y + 1.3f);
        Centered(g, "8BitDo", _logo, Color.FromArgb(96, 98, 104), LogoC.X, LogoC.Y);
    }

    // ================= Face buttons =================

    static void DrawFace(Graphics g, PointF c, string letter, Color color, bool on)
    {
        float r = FaceR;
        if (on)
            using (var halo = new SolidBrush(Color.FromArgb(85, color)))
                g.FillEllipse(halo, c.X - r - 9, c.Y - r - 9, (r + 9) * 2, (r + 9) * 2);

        Circle(g, c.X + 1, c.Y + 3.5f, r, Color.FromArgb(140, 0, 0, 0));   // shadow
        Circle(g, c.X, c.Y, r, Color.FromArgb(10, 10, 12));                 // dark outer ring
        using (var capPath = new GraphicsPath())
        {
            float cr = r - 3.5f;
            capPath.AddEllipse(c.X - cr, c.Y - cr, cr * 2, cr * 2);
            using var cb = new PathGradientBrush(capPath)
            {
                CenterPoint = new PointF(c.X - 6, c.Y - 10),
                CenterColor = on ? Lighten(color, 0.4f) : Color.FromArgb(86, 87, 92),
                SurroundColors = new[] { on ? color : Color.FromArgb(22, 22, 25) },
            };
            g.FillPath(cb, capPath);
        }
        // glossy highlight
        using (var hl = new SolidBrush(Color.FromArgb(on ? 70 : 38, 255, 255, 255)))
            g.FillEllipse(hl, c.X - 14, c.Y - r + 6, 28, 12);
        Centered(g, letter, _face, on ? Color.White : color, c.X + 0.5f, c.Y + 1);

        // turbo badge
        if (ProfileResolver.Active.Turbo.Contains(letter))
        {
            float bx = c.X + r * 0.72f, by = c.Y - r * 0.72f;
            Circle(g, bx, by, 10, Color.FromArgb(245, 158, 40));
            using var tf = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Centered(g, "T", tf, Color.Black, bx + 0.3f, by + 0.5f);
        }
    }

    // ================= Sticks =================

    static void DrawStick(Graphics g, PointF c, short sx, short sy, bool click)
    {
        // raised outer ring
        Circle(g, c.X, c.Y + 4, RingR, Color.FromArgb(110, 0, 0, 0));
        using (var ring = new LinearGradientBrush(new RectangleF(c.X - RingR, c.Y - RingR, RingR * 2, RingR * 2),
                   Color.FromArgb(128, 130, 136), Color.FromArgb(30, 31, 34), 90f))
            g.FillEllipse(ring, c.X - RingR, c.Y - RingR, RingR * 2, RingR * 2);
        using (var face = new LinearGradientBrush(new RectangleF(c.X - RingR, c.Y - RingR, RingR * 2, RingR * 2),
                   Color.FromArgb(78, 79, 85), Color.FromArgb(42, 43, 47), 90f))
            g.FillEllipse(face, c.X - RingR + 4, c.Y - RingR + 4, (RingR - 4) * 2, (RingR - 4) * 2);

        // dark gap around the stick
        using (var gapPath = new GraphicsPath())
        {
            gapPath.AddEllipse(c.X - GapR, c.Y - GapR, GapR * 2, GapR * 2);
            using var gb = new PathGradientBrush(gapPath)
            {
                CenterColor = Color.FromArgb(6, 6, 8),
                SurroundColors = new[] { Color.FromArgb(20, 20, 23) },
            };
            g.FillPath(gb, gapPath);
        }

        // cap (XInput Y is up-positive, screen Y is down-positive)
        float kx = c.X + sx / 32767f * StickTravel, ky = c.Y - sy / 32767f * StickTravel;
        bool moved = Math.Abs((int)sx) > 3000 || Math.Abs((int)sy) > 3000;

        Circle(g, kx, ky + 4, CapR, Color.FromArgb(160, 0, 0, 0));
        using (var capPath = new GraphicsPath())
        {
            capPath.AddEllipse(kx - CapR, ky - CapR, CapR * 2, CapR * 2);
            using var cb = new PathGradientBrush(capPath)
            {
                CenterPoint = new PointF(kx - 8, ky - 12),
                CenterColor = click ? Lighten(Glow, 0.3f) : Color.FromArgb(118, 120, 126),
                SurroundColors = new[] { click ? Color.FromArgb(30, 110, 55) : Color.FromArgb(40, 41, 45) },
            };
            g.FillPath(cb, capPath);
        }
        // concave thumb rest
        using (var dish = new LinearGradientBrush(new RectangleF(kx - DishR, ky - DishR, DishR * 2, DishR * 2),
                   click ? Color.FromArgb(40, 140, 70) : Color.FromArgb(44, 45, 49),
                   click ? Lighten(Glow, 0.2f) : Color.FromArgb(92, 94, 100), 90f))
            g.FillEllipse(dish, kx - DishR, ky - DishR, DishR * 2, DishR * 2);
        using (var lip = new Pen(Color.FromArgb(click ? 150 : 70, 255, 255, 255), 1.4f))
            g.DrawEllipse(lip, kx - DishR, ky - DishR, DishR * 2, DishR * 2);

        if (moved && !click)
            using (var glow = new Pen(Glow, 3.5f))
                g.DrawEllipse(glow, kx - CapR, ky - CapR, CapR * 2, CapR * 2);
    }

    // ================= Helpers =================

    static Color Lighten(Color c, float amount) => Color.FromArgb(c.A,
        (int)(c.R + (255 - c.R) * amount), (int)(c.G + (255 - c.G) * amount), (int)(c.B + (255 - c.B) * amount));

    static void Circle(Graphics g, float cx, float cy, float r, Color c)
    {
        using var b = new SolidBrush(c);
        g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
    }

    static void Label(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using var b = new SolidBrush(c);
        g.DrawString(s, f, b, x, y);
    }

    static void Centered(Graphics g, string s, Font f, Color c, float cx, float cy)
    {
        using var b = new SolidBrush(c);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(s, f, b, new PointF(cx, cy), fmt);
    }

    internal static GraphicsPath Rounded(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _small.Dispose(); _status.Dispose(); _mono.Dispose();

        }
        base.Dispose(disposing);
    }
}
