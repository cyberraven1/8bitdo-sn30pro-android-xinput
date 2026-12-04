using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SN30ProXInput;

/// <summary>
/// Compact, borderless, always-on-top controller display for streaming.
/// In OBS add a "Window Capture" of "SN30ProXInput overlay", then a Chroma Key filter
/// (green or magenta background), or use the dark background as-is.
/// Drag it to move it; right-click it for size, background and always-on-top.
/// </summary>
sealed class OverlayForm : Form
{
    // area of the controller drawing (render pixels) to show, including the shoulder labels
    const float Left0 = -205, Top0 = 196, Right0 = 615, Bottom0 = 582;

    readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2;

    public OverlayForm(Icon icon)
    {
        Text = "SN30ProXInput overlay";
        Icon = icon;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;

        var s = Settings.Current;
        TopMost = s.OverlayOnTop;
        ApplySize(s.OverlayWidth);
        ApplyBackground(s.OverlayBackground);
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = s.OverlayX >= 0 && s.OverlayY >= 0 && SystemInformation.VirtualScreen.Contains(new Point(s.OverlayX + 20, s.OverlayY + 20))
            ? new Point(s.OverlayX, s.OverlayY)
            : new Point(wa.Right - Width - 20, wa.Bottom - Height - 20);

        MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            Settings.Update(x => { x.OverlayX = Left; x.OverlayY = Top; });
        };

        ContextMenuStrip = BuildMenu();
        // redraw only when the controller state changed
        object? lastDrawn = null; bool lastConnected = false;
        _timer.Tick += (_, _) =>
        {
            var cur = Live.Current;
            if (ReferenceEquals(cur, lastDrawn) && lastConnected == Live.Connected) return;
            lastDrawn = cur; lastConnected = Live.Connected;
            Invalidate();
        };
        _timer.Start();
        FormClosed += (_, _) => _timer.Stop();
    }

    ContextMenuStrip BuildMenu()
    {
        var m = new ContextMenuStrip();

        var size = new ToolStripMenuItem("Size");
        foreach (var (label, w) in new[] { ("Small", 300), ("Medium", 420), ("Large", 600), ("Extra large", 820) })
            size.DropDownItems.Add(label, null, (_, _) => { ApplySize(w); Settings.Update(x => x.OverlayWidth = w); });
        m.Items.Add(size);

        var bg = new ToolStripMenuItem("Background");
        foreach (var (label, key) in new[] { ("Green (chroma key)", "Green"), ("Magenta (chroma key)", "Magenta"), ("Dark", "Dark") })
            bg.DropDownItems.Add(label, null, (_, _) => { ApplyBackground(key); Settings.Update(x => x.OverlayBackground = key); });
        m.Items.Add(bg);

        var top = new ToolStripMenuItem("Always on top") { CheckOnClick = true, Checked = TopMost };
        top.CheckedChanged += (_, _) => { TopMost = top.Checked; Settings.Update(x => x.OverlayOnTop = top.Checked); };
        m.Items.Add(top);

        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Close overlay", null, (_, _) => Close());
        return m;
    }

    void ApplySize(int width)
    {
        width = Math.Clamp(width, 200, 1600);
        ClientSize = new Size(width, (int)Math.Round(width * (Bottom0 - Top0) / (Right0 - Left0)));
    }

    void ApplyBackground(string key) => BackColor = key switch
    {
        "Magenta" => Color.FromArgb(255, 0, 255),
        "Dark" => Color.FromArgb(24, 25, 30),
        _ => Color.FromArgb(0, 255, 0),
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float scale = ClientSize.Width / (Right0 - Left0);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-Left0, -Top0);
        ViewerForm.RenderController(g, Live.Current ?? new XboxState());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
