using System.Drawing.Drawing2D;

namespace SN30ProXInput;

/// <summary>
/// Runs the app from a system tray icon. The viewer window can be opened and closed freely;
/// only "Exit" in the tray menu stops the virtual controller.
/// </summary>
sealed class TrayContext : ApplicationContext
{
    readonly NotifyIcon _tray;
    readonly ViewerForm _viewer;
    readonly CancellationTokenSource _cts;
    readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 500 };
    readonly Icon _icon;
    bool _hintShown, _exiting;
    int _ticks;

    readonly VirtualPad _pad;

    public TrayContext(CancellationTokenSource cts, bool startHidden, VirtualPad pad)
    {
        _cts = cts;
        _pad = pad;
        _icon = CreateIcon();

        _viewer = new ViewerForm { Icon = _icon };
        _ = _viewer.Handle; // create the window handle now so other threads can BeginInvoke on it
        _viewer.HiddenToTray += (_, _) =>
        {
            if (_hintShown) return;
            _hintShown = true;
            _tray!.ShowBalloonTip(4000, "SN30ProXInput is still running",
                "Your controller keeps working. Click the tray icon to reopen the view, right-click > Exit to stop.",
                ToolTipIcon.Info);
        };

        var menu = new ContextMenuStrip { ShowItemToolTips = true };
        var show = menu.Items.Add("Show controller view", null, (_, _) => ShowViewer());
        show.Font = new Font(show.Font, FontStyle.Bold);

        var overlay = new ToolStripMenuItem("Streaming overlay (for OBS)")
        {
            ToolTipText = "A small always-on-top controller display. Right-click it for size and background.",
        };
        overlay.Click += (_, _) => ToggleOverlay();
        menu.Items.Add(overlay);

        var desktop = new ToolStripMenuItem("Desktop mode (controller drives the mouse)")
        {
            ToolTipText = "Left stick = mouse, A = click, B = right-click, right stick = scroll.\nShortcut: View+Y.",
        };
        desktop.Click += (_, _) => ShortcutRunner.Run(ShortcutAction.ToggleDesktopMode);
        menu.Items.Add(desktop);

        menu.Opening += (_, _) =>
        {
            overlay.Checked = _overlay is { IsDisposed: false, Visible: true };
            desktop.Checked = DesktopMode.Active;
        };

        menu.Items.Add(new ToolStripSeparator());
        BuildSettingsMenu(menu);
        menu.Items.Add(new ToolStripSeparator());
        var powerFix = new ToolStripMenuItem("Fix Bluetooth power settings...")
        {
            ToolTipText = "Stops Windows from putting the Bluetooth radio / controller link to sleep,\n" +
                          "which can make the controller stop responding. Needs admin (one prompt).",
        };
        powerFix.Click += (_, _) =>
        {
            if (!PowerCheck.RunFix())
                MessageBox.Show("Couldn't find tools\\fix-bluetooth-power.ps1 next to the app.", "SN30ProXInput");
        };
        menu.Items.Add(powerFix);
        menu.Items.Add("Install / check drivers (ViGEmBus, HidHide)...", null, (_, _) =>
        {
            Settings.Update(x => x.DriverPromptDeclined = false);
            if (DriverSetup.OfferInstall(null, firstRun: false))
            {
                ExitApp();
                DriverSetup.RestartApp(tray: false);
            }
        });
        var update = new ToolStripMenuItem("Check for updates");
        update.Click += async (_, _) =>
        {
            if (UpdateCheck.Available == null)
            {
                string result = await UpdateCheck.CheckNow(notifyIfCurrent: false);
                if (UpdateCheck.Available == null) { MessageBox.Show(result, "SN30ProXInput"); return; }
            }
            if (MessageBox.Show($"SN30ProXInput {UpdateCheck.Available} is available (you have {Program.AppVersion}).\n\nOpen the download page?",
                    "SN30ProXInput - update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                UpdateCheck.OpenDownloadPage();
        };
        var autoUpdate = new ToolStripMenuItem("Check for updates automatically (once a day)") { CheckOnClick = true, Checked = Settings.Current.CheckForUpdates };
        autoUpdate.CheckedChanged += (_, _) => Settings.Update(x => x.CheckForUpdates = autoUpdate.Checked);
        menu.Opening += (_, _) => update.Text = UpdateCheck.Available != null ? $"Download update ({UpdateCheck.Available})..." : "Check for updates";
        menu.Items.Add(update);
        menu.Items.Add(autoUpdate);
        menu.Items.Add("Open troubleshooting log", null, (_, _) => OpenLog());
        menu.Items.Add("Exit (stop virtual controller)", null, (_, _) => ExitApp());

        _tray = new NotifyIcon { Icon = _icon, Text = "SN30ProXInput", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowViewer(); };

        _statusTimer.Tick += (_, _) =>
        {
            if (_cts.IsCancellationRequested) { ExitApp(); return; }
            string state = Live.Connected ? "connected" : "waiting for 8BitDo";
            string virt = !Live.VigemAvailable ? " (view only)" : Live.VirtualPad ? "" : " (Xbox pad unplugged)";
            string mode = DesktopMode.Active ? " - DESKTOP MODE" : MacroEngine.Recording ? " - RECORDING MACRO" : "";
            string t = $"SN30ProXInput - {state}{virt}{mode}";
            _tray.Text = t.Length > 63 ? t[..63] : t;

            while (Live.Requests.TryDequeue(out var req))
            {
                if (req == UiRequest.ToggleViewer)
                {
                    if (_viewer.Visible) _viewer.Hide(); else ShowViewer();
                }
            }

            if (++_ticks % 4 == 0) CheckEightBitDoTools();   // every ~2 s

            if (Live.Notices.TryDequeue(out var notice))
                _tray.ShowBalloonTip(3000, "SN30ProXInput", notice, ToolTipIcon.Info);
        };

        // Tell the user when a game profile takes over (or hands back to Default).
        ProfileResolver.Switched += p =>
        {
            Log.Info($"Profile: {p.Name}");
            if (!Settings.Current.ProfileNotifications) return;
            string turbo = p.Turbo.Count > 0 ? $" - turbo on {string.Join(", ", p.Turbo)}" : "";
            Live.Notices.Enqueue(p.IsDefault ? "Default profile active." : $"Game profile active: {p.Name}{turbo}");
        };

        // If hiding was paused for an 8BitDo tool when the app last stopped, put it back.
        if (Settings.Current.HidingPausedByApp && !EightBitDoToolRunning())
        {
            HidHideHelper.SetHiding(true);
            Settings.Update(x => x.HidingPausedByApp = false);
        }
        _statusTimer.Start();

        if (!startHidden) ShowViewer();
    }

    void BuildSettingsMenu(ContextMenuStrip menu)
    {
        var s = Settings.Current;

        menu.Items.Add("Controller settings && game profiles...", null, (_, _) => ShowSettings());
        var activeItem = new ToolStripMenuItem("Active profile: Default") { Enabled = false };
        menu.Items.Add(activeItem);
        menu.Opening += (_, _) =>
        {
            var p = ProfileResolver.Active;
            string turbo = p.Turbo.Count > 0 ? $" (turbo: {string.Join(", ", p.Turbo)})" : "";
            activeItem.Text = $"Active profile: {p.Name}{turbo}";
        };

        menu.Items.Add(new ToolStripSeparator());

        var hidePad = new ToolStripMenuItem("Unplug Xbox controller while 8BitDo is off") { Checked = s.HideVirtualPadWhenOff, CheckOnClick = true };
        hidePad.CheckedChanged += (_, _) =>
        {
            Settings.Update(x => x.HideVirtualPadWhenOff = hidePad.Checked);
            if (!Live.Connected)
            {
                if (hidePad.Checked) _pad.Unplug(); else _pad.Plug();
            }
        };
        menu.Items.Add(hidePad);

        var notify = new ToolStripMenuItem("Connect / disconnect notifications") { Checked = s.ConnectionNotifications, CheckOnClick = true };
        notify.CheckedChanged += (_, _) => Settings.Update(x => x.ConnectionNotifications = notify.Checked);
        menu.Items.Add(notify);

        menu.Items.Add(new ToolStripSeparator());

        // ---- HidHide ----
        var hiding = new ToolStripMenuItem("Hide real 8BitDo from games (HidHide)")
        {
            ToolTipText = "When on, games only see the Xbox controller (no double input).\nTurn off to let other programs see the 8BitDo directly.",
        };
        hiding.Click += (_, _) =>
        {
            bool turnOn = !hiding.Checked;
            if (!HidHideHelper.SetHiding(turnOn))
            {
                MessageBox.Show("Couldn't change HidHide's setting.", "SN30ProXInput");
                return;
            }
            hiding.Checked = turnOn;
            // a manual choice overrides any automatic pause
            if (Settings.Current.HidingPausedByApp) Settings.Update(x => x.HidingPausedByApp = false);
            Live.Notices.Enqueue(turnOn
                ? "Hiding on: games only see the Xbox controller. Restart a game if it still sees the 8BitDo."
                : "Hiding off: other programs can see the real 8BitDo again (some games may get double input).");
        };
        menu.Items.Add(hiding);

        var pauseForTools = new ToolStripMenuItem("Pause hiding while 8BitDo software is open")
        {
            Checked = s.PauseHidingFor8BitDoTools,
            CheckOnClick = true,
            ToolTipText = "Turns hiding off while 8BitDo Ultimate Software or the Firmware Updater is running, and back on when it closes.",
        };
        pauseForTools.CheckedChanged += (_, _) => Settings.Update(x => x.PauseHidingFor8BitDoTools = pauseForTools.Checked);
        menu.Items.Add(pauseForTools);

        menu.Opening += (_, _) =>
        {
            bool? on = HidHideHelper.IsHiding();
            hiding.Enabled = pauseForTools.Enabled = on != null;
            hiding.Checked = on == true;
            hiding.Text = on == null ? "Hide real 8BitDo from games (HidHide not installed)" : "Hide real 8BitDo from games (HidHide)";
        };

        var startup = new ToolStripMenuItem("Start with Windows") { Checked = Settings.StartsWithWindows, CheckOnClick = true };
        startup.CheckedChanged += (_, _) =>
        {
            try { Settings.SetStartWithWindows(startup.Checked); }
            catch (Exception e) { MessageBox.Show("Couldn't change the startup setting: " + e.Message, "SN30ProXInput"); }
        };
        menu.Opening += (_, _) => startup.Checked = Settings.StartsWithWindows;
        menu.Items.Add(startup);
    }

    OverlayForm? _overlay;

    void ToggleOverlay()
    {
        if (_overlay is { IsDisposed: false, Visible: true }) { _overlay.Close(); return; }
        _overlay = new OverlayForm(_icon);
        _overlay.Show();
    }

    static void OpenLog()
    {
        try
        {
            if (!File.Exists(Log.FilePath)) Log.Info("Log opened");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Log.FilePath) { UseShellExecute = true });
        }
        catch (Exception e) { MessageBox.Show("Couldn't open the log: " + e.Message, "SN30ProXInput"); }
    }

    SettingsForm? _settings;

    void ShowSettings()
    {
        if (_settings == null || _settings.IsDisposed)
        {
            _settings = new SettingsForm(_icon);
            _settings.Show();
        }
        else
        {
            if (_settings.WindowState == FormWindowState.Minimized) _settings.WindowState = FormWindowState.Normal;
            _settings.Activate();
        }
    }

    static bool EightBitDoToolRunning() =>
        HidHideHelper.EightBitDoTools.Any(name =>
        {
            var procs = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (var p in procs) p.Dispose();
            return procs.Length > 0;
        });

    /// <summary>Pause HidHide's hiding while an 8BitDo tool is open, and restore it when the tool closes.</summary>
    void CheckEightBitDoTools()
    {
        var s = Settings.Current;
        bool running = EightBitDoToolRunning();

        if (running && !s.HidingPausedByApp && s.PauseHidingFor8BitDoTools)
        {
            if (HidHideHelper.IsHiding() == true && HidHideHelper.SetHiding(false))
            {
                Settings.Update(x => x.HidingPausedByApp = true);
                Live.Notices.Enqueue("8BitDo software opened: hiding paused so it can find your controller.");
            }
        }
        else if (!running && s.HidingPausedByApp)
        {
            HidHideHelper.SetHiding(true);
            Settings.Update(x => x.HidingPausedByApp = false);
            Live.Notices.Enqueue("8BitDo software closed: hiding is back on.");
        }
    }

    /// <summary>Show the viewer. Safe to call from any thread.</summary>
    public void ShowViewer()
    {
        if (_exiting) return;
        if (_viewer.InvokeRequired) { _viewer.BeginInvoke(new Action(ShowViewer)); return; }
        _viewer.Show();
        if (_viewer.WindowState == FormWindowState.Minimized) _viewer.WindowState = FormWindowState.Normal;
        _viewer.Activate();
    }

    void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        _statusTimer.Stop();
        // don't leave hiding switched off because of an 8BitDo tool
        if (Settings.Current.HidingPausedByApp)
        {
            HidHideHelper.SetHiding(true);
            Settings.Update(x => x.HidingPausedByApp = false);
        }
        _cts.Cancel();
        _tray.Visible = false;
        _settings?.Close();
        _overlay?.Close();
        DesktopMode.Set(false);
        _viewer.CloseForExit();
        ExitThread();
    }

    static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            // small black SN30 Pro with a white Xbox-style button and green highlight
            using var body = ViewerForm.Rounded(new RectangleF(1, 7, 30, 18), 9);
            using var shell = new SolidBrush(Color.FromArgb(48, 49, 54));
            using var edge = new Pen(Color.FromArgb(82, 210, 115), 1.6f);
            using var white = new SolidBrush(Color.White);
            using var green = new SolidBrush(Color.FromArgb(82, 210, 115));
            g.FillPath(shell, body);
            g.DrawPath(edge, body);
            g.FillRectangle(white, 5, 14.5f, 8, 2.6f);   // d-pad
            g.FillRectangle(white, 7.7f, 11.8f, 2.6f, 8);
            g.FillEllipse(white, 13.5f, 9.5f, 5, 5);      // Xbox button
            g.FillEllipse(green, 21, 10.5f, 3.6f, 3.6f);  // face buttons
            g.FillEllipse(green, 24.5f, 14, 3.6f, 3.6f);
            g.FillEllipse(green, 21, 17.5f, 3.6f, 3.6f);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _statusTimer.Dispose();
            _tray.Dispose();
            _viewer.Dispose();
        }
        base.Dispose(disposing);
    }
}
