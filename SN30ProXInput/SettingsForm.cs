namespace SN30ProXInput;

/// <summary>
/// Settings window. Tabs:
///   Game profiles - Default + per-game profiles (General / Sticks / Remap pages for the selected profile)
///   Shortcuts     - the View+button shortcuts
///   Macros        - macro slots
///   Desktop mode  - mouse/scroll speed and the button layout
/// Every change applies immediately and is saved.
/// </summary>
sealed class SettingsForm : Form
{
    // ---- profiles tab ----
    readonly ListBox _list = new() { IntegralHeight = false };
    readonly Button _add = new() { Text = "Add game..." };
    readonly Button _remove = new() { Text = "Remove" };

    readonly TextBox _name = new(), _exe = new(), _title = new();
    readonly Button _browse = new() { Text = "Browse..." };
    readonly CheckBox _nintendo = new() { Text = "Nintendo layout (swap A/B and X/Y)", AutoSize = true };
    readonly NumericUpDown _lDz = Num(0, 40), _rDz = Num(0, 40), _tDz = Num(0, 40);
    readonly Dictionary<string, CheckBox> _turbo = new();
    readonly NumericUpDown _rate = Num(2, 30);
    readonly List<Control> _gameOnly = new();

    // sticks page
    readonly ComboBox _lCurve = Combo(), _rCurve = Combo();
    readonly NumericUpDown _lSens = Num(50, 200), _rSens = Num(50, 200), _lAnti = Num(0, 50), _rAnti = Num(0, 50);
    readonly CheckBox _lInv = new() { Text = "Invert up/down", AutoSize = true }, _rInv = new() { Text = "Invert up/down", AutoSize = true };
    readonly CheckBox _swap = new() { Text = "Swap left and right sticks", AutoSize = true };
    readonly CheckBox _dpadStick = new() { Text = "D-pad moves the left stick (for games without D-pad support)", AutoSize = true };

    // remap page
    readonly Dictionary<string, ComboBox> _remap = new();

    // ---- other tabs ----
    readonly ComboBox _modifier = Combo();
    readonly Dictionary<ShortcutAction, ComboBox> _shortcut = new();
    readonly ComboBox _recordSlot = Combo();
    readonly Label[] _macroInfo = { new() { AutoSize = true }, new() { AutoSize = true }, new() { AutoSize = true } };
    readonly NumericUpDown _mouseSpeed = Num(200, 4000), _scrollSpeed = Num(2, 40);

    readonly Label _active = new() { AutoSize = true };
    readonly CheckBox _notify = new() { Text = "Notify when a game profile switches on/off", AutoSize = true };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    bool _loading;

    static NumericUpDown Num(int min, int max) => new() { Minimum = min, Maximum = max, Width = 64 };
    static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList };

    sealed record Item(string Text, string Value) { public override string ToString() => Text; }

    public SettingsForm(Icon icon)
    {
        Text = $"SN30ProXInput {Program.AppVersion} - settings";
        Icon = icon;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(760, 560);

        var tabs = new TabControl { Bounds = new Rectangle(8, 8, 744, 506) };
        tabs.TabPages.Add(BuildProfilesTab());
        tabs.TabPages.Add(BuildShortcutsTab());
        tabs.TabPages.Add(BuildMacrosTab());
        tabs.TabPages.Add(BuildDesktopTab());
        Controls.Add(tabs);

        _active.Location = new Point(12, 528);
        _notify.Location = new Point(250, 527);
        var close = new Button { Text = "Close", Bounds = new Rectangle(672, 522, 80, 30) };
        close.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { _active, _notify, close });
        CancelButton = close;

        _notify.Checked = Settings.Current.ProfileNotifications;
        _notify.CheckedChanged += (_, _) => Settings.Update(s => s.ProfileNotifications = _notify.Checked);

        _timer.Tick += (_, _) => { _active.Text = "Active profile now: " + ProfileResolver.Active.Name; RefreshMacroInfo(); };
        _timer.Start();
        FormClosed += (_, _) => _timer.Stop();

        RefreshList(0);
        RefreshMacroInfo();
    }

    // ===================================================================== profiles tab

    TabPage BuildProfilesTab()
    {
        var page = new TabPage("Game profiles");
        page.Controls.Add(new Label { Text = "Profiles", Location = new Point(8, 8), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _list.SetBounds(8, 30, 200, 366);
        _add.SetBounds(8, 404, 96, 30);
        _remove.SetBounds(112, 404, 96, 30);
        var import = new Button { Text = "Import...", Bounds = new Rectangle(8, 438, 96, 30) };
        var export = new Button { Text = "Export...", Bounds = new Rectangle(112, 438, 96, 30) };
        import.Click += (_, _) => ImportProfile();
        export.Click += (_, _) => ExportProfile();
        page.Controls.AddRange(new Control[] { _list, _add, _remove, import, export });

        var inner = new TabControl { Bounds = new Rectangle(218, 8, 512, 462) };
        inner.TabPages.Add(BuildGeneralPage());
        inner.TabPages.Add(BuildSticksPage());
        inner.TabPages.Add(BuildRemapPage());
        page.Controls.Add(inner);

        _list.SelectedIndexChanged += (_, _) => LoadSelected();
        _add.Click += (_, _) => AddGame();
        _remove.Click += (_, _) => RemoveSelected();
        return page;
    }

    TabPage BuildGeneralPage()
    {
        var p = new TabPage("General");
        int y = 12;
        Label L(string text, int top) { var l = new Label { Text = text, Location = new Point(10, top + 3), AutoSize = true }; p.Controls.Add(l); return l; }

        _gameOnly.Add(L("Name:", y)); _name.SetBounds(150, y, 330, 24); p.Controls.Add(_name); y += 32;
        _gameOnly.Add(L("Program:", y)); _exe.SetBounds(150, y, 240, 24); _browse.SetBounds(396, y - 1, 84, 27); p.Controls.AddRange(new Control[] { _exe, _browse }); y += 32;
        _gameOnly.Add(L("Window title contains:", y)); _title.SetBounds(150, y, 330, 24); p.Controls.Add(_title); y += 26;
        var hint = new Label { Text = "Optional - for cloud games in a browser, e.g. program \"msedge\" + title \"Forza\".", Location = new Point(150, y), AutoSize = true, MaximumSize = new Size(330, 0), ForeColor = SystemColors.GrayText };
        p.Controls.Add(hint); _gameOnly.Add(hint); y += 30;

        _nintendo.Location = new Point(10, y); p.Controls.Add(_nintendo); y += 30;
        L("Left stick deadzone (%):", y); _lDz.Location = new Point(220, y); p.Controls.Add(_lDz); y += 30;
        L("Right stick deadzone (%):", y); _rDz.Location = new Point(220, y); p.Controls.Add(_rDz); y += 30;
        L("Trigger deadzone (%):", y); _tDz.Location = new Point(220, y); p.Controls.Add(_tDz); y += 36;

        var turboBox = new GroupBox { Text = "Turbo (held button repeats)", Bounds = new Rectangle(8, y, 480, 96) };
        p.Controls.Add(turboBox);
        int tx = 12;
        foreach (var b in ControlProfile.TurboButtons)
        {
            var cb = new CheckBox { Text = b, AutoSize = true, Location = new Point(tx, 26) };
            _turbo[b] = cb; turboBox.Controls.Add(cb);
            tx += 56;
        }
        turboBox.Controls.Add(new Label { Text = "Speed (presses per second):", Location = new Point(12, 62), AutoSize = true });
        _rate.Location = new Point(190, 59); turboBox.Controls.Add(_rate);

        var calibrate = new Button { Text = "Calibrate sticks...", Bounds = new Rectangle(8, y + 106, 150, 30) };
        calibrate.Click += (_, _) => Calibrate();
        p.Controls.Add(calibrate);
        p.Controls.Add(new Label { Text = "Measures drift and reach, then sets the deadzones and sensitivity.", Location = new Point(166, y + 113), AutoSize = true, ForeColor = SystemColors.GrayText });

        _browse.Click += (_, _) => BrowseExe();
        _name.TextChanged += (_, _) => Edit(q => q.Name = _name.Text.Trim(), refreshList: true);
        _exe.TextChanged += (_, _) => Edit(q => q.Exe = CleanExe(_exe.Text), refreshList: true);
        _title.TextChanged += (_, _) => Edit(q => q.TitleContains = string.IsNullOrWhiteSpace(_title.Text) ? null : _title.Text.Trim());
        _nintendo.CheckedChanged += (_, _) => Edit(q => q.NintendoLayout = _nintendo.Checked);
        _lDz.ValueChanged += (_, _) => Edit(q => q.LeftStickDeadzone = (int)_lDz.Value);
        _rDz.ValueChanged += (_, _) => Edit(q => q.RightStickDeadzone = (int)_rDz.Value);
        _tDz.ValueChanged += (_, _) => Edit(q => q.TriggerDeadzone = (int)_tDz.Value);
        _rate.ValueChanged += (_, _) => Edit(q => q.TurboRate = (int)_rate.Value);
        foreach (var (b, cb) in _turbo)
            cb.CheckedChanged += (_, _) => Edit(q => { q.Turbo.Remove(b); if (cb.Checked) q.Turbo.Add(b); });
        return p;
    }

    TabPage BuildSticksPage()
    {
        var p = new TabPage("Sticks");
        GroupBox StickBox(string title, int top, ComboBox curve, NumericUpDown sens, NumericUpDown anti, CheckBox inv)
        {
            var g = new GroupBox { Text = title, Bounds = new Rectangle(8, top, 480, 140) };
            g.Controls.Add(new Label { Text = "Response curve:", Location = new Point(12, 28), AutoSize = true });
            curve.SetBounds(190, 25, 170, 24);
            foreach (var (label, value) in StickShape.Curves) curve.Items.Add(new Item(label, value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            g.Controls.Add(curve);
            g.Controls.Add(new Label { Text = "Sensitivity (%):", Location = new Point(12, 60), AutoSize = true });
            sens.Location = new Point(190, 57); g.Controls.Add(sens);
            g.Controls.Add(new Label { Text = "Anti-deadzone (%):", Location = new Point(12, 92), AutoSize = true });
            anti.Location = new Point(190, 89); g.Controls.Add(anti);
            inv.Location = new Point(12, 112); g.Controls.Add(inv);
            p.Controls.Add(g);
            return g;
        }
        StickBox("Left stick", 8, _lCurve, _lSens, _lAnti, _lInv);
        StickBox("Right stick", 152, _rCurve, _rSens, _rAnti, _rInv);
        _swap.Location = new Point(12, 298); p.Controls.Add(_swap);
        _dpadStick.Location = new Point(12, 322); p.Controls.Add(_dpadStick);
        p.Controls.Add(new Label
        {
            Text = "Curve: \"Smooth/Precise centre\" give finer aiming near the middle; \"Fast start\" reacts sooner.\n" +
                   "Sensitivity above 100% reaches full speed before the stick is all the way out.\n" +
                   "Anti-deadzone: for games with a big built-in deadzone - tiny movements jump past it.",
            Location = new Point(12, 350), AutoSize = true, MaximumSize = new Size(476, 0), ForeColor = SystemColors.GrayText,
        });

        _lCurve.SelectedIndexChanged += (_, _) => Edit(q => q.LeftStick.Curve = CurveValue(_lCurve));
        _rCurve.SelectedIndexChanged += (_, _) => Edit(q => q.RightStick.Curve = CurveValue(_rCurve));
        _lSens.ValueChanged += (_, _) => Edit(q => q.LeftStick.Sensitivity = (int)_lSens.Value);
        _rSens.ValueChanged += (_, _) => Edit(q => q.RightStick.Sensitivity = (int)_rSens.Value);
        _lAnti.ValueChanged += (_, _) => Edit(q => q.LeftStick.AntiDeadzone = (int)_lAnti.Value);
        _rAnti.ValueChanged += (_, _) => Edit(q => q.RightStick.AntiDeadzone = (int)_rAnti.Value);
        _lInv.CheckedChanged += (_, _) => Edit(q => q.LeftStick.InvertY = _lInv.Checked);
        _rInv.CheckedChanged += (_, _) => Edit(q => q.RightStick.InvertY = _rInv.Checked);
        _swap.CheckedChanged += (_, _) => Edit(q => q.SwapSticks = _swap.Checked);
        _dpadStick.CheckedChanged += (_, _) => Edit(q => q.DpadToLeftStick = _dpadStick.Checked);
        return p;
    }

    static double CurveValue(ComboBox c) =>
        c.SelectedItem is Item i ? double.Parse(i.Value, System.Globalization.CultureInfo.InvariantCulture) : 1.0;

    TabPage BuildRemapPage()
    {
        var p = new TabPage("Remap");
        p.Controls.Add(new Label
        {
            Text = "Make a button act as another button or a keyboard key. Works for every button, including the\nD-pad, View, Menu, triggers and the Xbox button (which the controller's own swap can't change).",
            Location = new Point(8, 8), AutoSize = true, MaximumSize = new Size(484, 0), ForeColor = SystemColors.GrayText,
        });
        var panel = new Panel { Bounds = new Rectangle(4, 52, 496, 378), AutoScroll = true };
        p.Controls.Add(panel);

        var targets = new List<Item> { new("(normal)", "") };
        targets.AddRange(Buttons.All.Select(b => new Item("Button: " + Buttons.Label(b), b)));
        targets.Add(new Item("Disabled", "None"));
        targets.AddRange(Remapper.KeyTargets.Select(k => new Item("Key: " + Remapper.KeyLabel(k), "Key:" + k)));

        int y = 4;
        foreach (var b in Buttons.All)
        {
            panel.Controls.Add(new Label { Text = Buttons.Label(b), Location = new Point(6, y + 3), AutoSize = true });
            var c = Combo();
            c.SetBounds(160, y, 290, 24);
            c.Items.AddRange(targets.Cast<object>().ToArray());
            string src = b;
            c.SelectedIndexChanged += (_, _) => Edit(q =>
            {
                string v = (c.SelectedItem as Item)?.Value ?? "";
                if (v == "" || v == src) q.Remap.Remove(src); else q.Remap[src] = v;
            });
            _remap[b] = c;
            panel.Controls.Add(c);
            y += 30;
        }
        var reset = new Button { Text = "Reset all to normal", Bounds = new Rectangle(160, y + 4, 160, 28) };
        reset.Click += (_, _) => { Edit(q => q.Remap.Clear()); LoadSelected(); };
        panel.Controls.Add(reset);
        return p;
    }

    // index 0 = Default, 1.. = Games[index-1]
    int GameIndex => _list.SelectedIndex - 1;
    static ControlProfile Get(Settings s, int gameIndex) => gameIndex < 0 ? s.Default! : s.Games[gameIndex];

    void RefreshList(int select)
    {
        _loading = true;
        var s = Settings.Current;
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.Add("Default (everything else)");
        foreach (var g in s.Games) _list.Items.Add(ListText(g));
        _list.EndUpdate();
        _loading = false;
        _list.SelectedIndex = Math.Clamp(select, 0, _list.Items.Count - 1);
    }

    static string ListText(ControlProfile g) => $"{(string.IsNullOrWhiteSpace(g.Name) ? "(unnamed)" : g.Name)}  [{g.Exe}]";

    void LoadSelected()
    {
        if (_list.SelectedIndex < 0) return;
        _loading = true;
        var p = Get(Settings.Current, GameIndex);
        bool game = !p.IsDefault;

        _name.Text = game ? p.Name : "Default";
        _exe.Text = p.Exe ?? "";
        _title.Text = p.TitleContains ?? "";
        foreach (var c in new Control[] { _name, _exe, _browse, _title }) c.Enabled = game;
        foreach (var c in _gameOnly) c.Enabled = game;
        _remove.Enabled = game;

        _nintendo.Checked = p.NintendoLayout;
        _lDz.Value = Math.Clamp(p.LeftStickDeadzone, 0, 40);
        _rDz.Value = Math.Clamp(p.RightStickDeadzone, 0, 40);
        _tDz.Value = Math.Clamp(p.TriggerDeadzone, 0, 40);
        foreach (var (b, cb) in _turbo) cb.Checked = p.Turbo.Contains(b);
        _rate.Value = Math.Clamp(p.TurboRate, 2, 30);

        SelectCurve(_lCurve, p.LeftStick.Curve); SelectCurve(_rCurve, p.RightStick.Curve);
        _lSens.Value = Math.Clamp(p.LeftStick.Sensitivity, 50, 200); _rSens.Value = Math.Clamp(p.RightStick.Sensitivity, 50, 200);
        _lAnti.Value = Math.Clamp(p.LeftStick.AntiDeadzone, 0, 50); _rAnti.Value = Math.Clamp(p.RightStick.AntiDeadzone, 0, 50);
        _lInv.Checked = p.LeftStick.InvertY; _rInv.Checked = p.RightStick.InvertY;
        _swap.Checked = p.SwapSticks; _dpadStick.Checked = p.DpadToLeftStick;

        foreach (var (b, c) in _remap)
        {
            string v = p.Remap.TryGetValue(b, out var t) ? t : "";
            c.SelectedItem = c.Items.Cast<Item>().FirstOrDefault(i => i.Value == v) ?? c.Items[0];
        }
        _loading = false;
    }

    static void SelectCurve(ComboBox c, double v)
    {
        int best = 0; double bestDiff = double.MaxValue;
        for (int i = 0; i < StickShape.Curves.Length; i++)
        {
            double d = Math.Abs(StickShape.Curves[i].Value - v);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }
        c.SelectedIndex = best;
    }

    void Edit(Action<ControlProfile> change, bool refreshList = false)
    {
        if (_loading || _list.SelectedIndex < 0) return;
        int gi = GameIndex;
        Settings.Update(s => change(Get(s, gi)));
        if (refreshList)
        {
            _loading = true;
            var g = Get(Settings.Current, gi);
            if (!g.IsDefault) _list.Items[_list.SelectedIndex] = ListText(g);
            _loading = false;
        }
    }

    static string? CleanExe(string text)
    {
        string t = text.Trim();
        if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t = t[..^4];
        return t;   // "" (not null) so a game profile never becomes the default
    }

    void AddGame()
    {
        using var pick = new PickWindowForm(Icon!);
        if (pick.ShowDialog(this) != DialogResult.OK || pick.Chosen is not WindowInfo w) return;

        string name = w.Title.Length > 0 ? w.Title : w.ProcessName;
        string? titleFilter = null;
        if (IsBrowser(w.ProcessName))
        {
            name = FirstTitlePart(w.Title);   // cloud gaming in a browser: match the page title
            titleFilter = name;
        }
        if (name.Length > 40) name = name[..40].Trim();

        // start from a copy of the Default profile's settings
        Settings.Update(s =>
        {
            var json = System.Text.Json.JsonSerializer.Serialize(s.Default);
            var copy = System.Text.Json.JsonSerializer.Deserialize<ControlProfile>(json)!;
            copy.Name = name; copy.Exe = w.ProcessName; copy.TitleContains = titleFilter;
            s.Games.Add(copy);
        });
        RefreshList(Settings.Current.Games.Count);
    }

    void RemoveSelected()
    {
        int gi = GameIndex;
        if (gi < 0) return;
        var g = Settings.Current.Games[gi];
        if (MessageBox.Show(this, $"Remove the profile \"{g.Name}\"?", "Remove profile", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Settings.Update(s => s.Games.RemoveAt(gi));
        RefreshList(gi);
    }

    void BrowseExe()
    {
        using var dlg = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Choose the game's program" };
        if (dlg.ShowDialog(this) == DialogResult.OK) _exe.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
    }

    void Calibrate()
    {
        if (_list.SelectedIndex < 0) return;
        using var dlg = new CalibrationForm(Icon!, Get(Settings.Current, GameIndex).Name);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is not CalibrationResult r) return;
        Edit(q =>
        {
            q.LeftStickDeadzone = r.LeftDeadzone;
            q.RightStickDeadzone = r.RightDeadzone;
            q.TriggerDeadzone = r.TriggerDeadzone;
            q.LeftStick.Sensitivity = r.LeftSensitivity;
            q.RightStick.Sensitivity = r.RightSensitivity;
        });
        LoadSelected();
    }

    static readonly System.Text.Json.JsonSerializerOptions ProfileJson = new() { WriteIndented = true };

    void ExportProfile()
    {
        if (_list.SelectedIndex < 0) return;
        var p = Get(Settings.Current, GameIndex);
        using var dlg = new SaveFileDialog
        {
            Filter = "SN30ProXInput profile (*.json)|*.json",
            FileName = string.Concat(p.Name.Split(Path.GetInvalidFileNameChars())) + ".json",
            Title = "Export profile",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dlg.FileName, System.Text.Json.JsonSerializer.Serialize(p, ProfileJson)); }
        catch (Exception e) { MessageBox.Show(this, "Couldn't save the profile: " + e.Message, "Export profile"); }
    }

    void ImportProfile()
    {
        using var dlg = new OpenFileDialog { Filter = "SN30ProXInput profile (*.json)|*.json", Title = "Import profile" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        ControlProfile? p;
        try { p = ProfileIO.Parse(File.ReadAllText(dlg.FileName)); }
        catch (Exception e) { MessageBox.Show(this, "That file isn't a valid profile: " + e.Message, "Import profile"); return; }

        if (p.IsDefault)
        {
            // exported from a Default profile: its settings replace this PC's Default
            if (MessageBox.Show(this, "This file is a Default profile. Replace your Default profile's settings with it?", "Import profile",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Settings.Update(s => { p.Name = "Default"; s.Default = p; });
            RefreshList(0);
        }
        else
        {
            Settings.Update(s => s.Games.Add(p));
            RefreshList(Settings.Current.Games.Count);
        }
    }

    static bool IsBrowser(string process) =>
        process.ToLowerInvariant() is "msedge" or "chrome" or "firefox" or "brave" or "opera" or "vivaldi";

    static string FirstTitlePart(string title)
    {
        foreach (var sep in new[] { " | ", " - " })
        {
            int i = title.IndexOf(sep, StringComparison.Ordinal);
            if (i > 0) return title[..i].Trim();
        }
        return title.Trim();
    }

    // ===================================================================== shortcuts tab

    TabPage BuildShortcutsTab()
    {
        var p = new TabPage("Shortcuts");
        p.Controls.Add(new Label
        {
            Text = "Hold the shortcut button and press another button. The game doesn't see shortcut presses.\n" +
                   "A quick tap of the shortcut button on its own still reaches the game (when you let go), and\n" +
                   "holding it on its own for 0.7 s passes it through as a normal hold.",
            Location = new Point(10, 10), AutoSize = true, ForeColor = SystemColors.GrayText,
        });
        p.Controls.Add(new Label { Text = "Shortcut button:", Location = new Point(10, 68), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _modifier.SetBounds(140, 65, 200, 24);
        _modifier.Items.AddRange(new object[] { new Item("View", "Back"), new Item("Menu", "Start"), new Item("Off (no shortcuts)", "None") });
        p.Controls.Add(_modifier);

        var buttonChoices = new List<Item> { new("(none)", "None") };
        buttonChoices.AddRange(Buttons.All.Where(b => b != "Guide").Select(b => new Item(Buttons.Label(b), b)));

        int y = 104;
        foreach (var a in Enum.GetValues<ShortcutAction>())
        {
            p.Controls.Add(new Label { Text = ShortcutInfo.Label(a), Location = new Point(10, y + 3), AutoSize = true });
            var c = Combo();
            c.SetBounds(440, y, 180, 24);
            c.Items.AddRange(buttonChoices.Cast<object>().ToArray());
            var action = a;
            c.SelectedIndexChanged += (_, _) =>
            {
                if (_loading) return;
                string v = (c.SelectedItem as Item)?.Value ?? "None";
                Settings.Update(s => s.Shortcuts[action.ToString()] = v);
            };
            _shortcut[a] = c;
            p.Controls.Add(c);
            y += 27;
        }

        var reset = new Button { Text = "Reset to defaults", Bounds = new Rectangle(440, y + 6, 180, 28) };
        reset.Click += (_, _) =>
        {
            Settings.Update(s => { s.Shortcuts = new(Settings.DefaultShortcuts); s.ShortcutModifier = "Back"; });
            LoadShortcuts();
        };
        p.Controls.Add(reset);

        _modifier.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            string v = (_modifier.SelectedItem as Item)?.Value ?? "Back";
            Settings.Update(s => s.ShortcutModifier = v);
        };
        LoadShortcuts();
        return p;
    }

    void LoadShortcuts()
    {
        _loading = true;
        var s = Settings.Current;
        _modifier.SelectedItem = _modifier.Items.Cast<Item>().FirstOrDefault(i => i.Value == s.ShortcutModifier) ?? _modifier.Items[0];
        foreach (var (a, c) in _shortcut)
        {
            string v = s.Shortcuts.TryGetValue(a.ToString(), out var b) ? b : "None";
            c.SelectedItem = c.Items.Cast<Item>().FirstOrDefault(i => i.Value == v) ?? c.Items[0];
        }
        _loading = false;
    }

    // ===================================================================== macros tab

    TabPage BuildMacrosTab()
    {
        var p = new TabPage("Macros");
        p.Controls.Add(new Label
        {
            Text = "A macro records everything you do on the controller (buttons, sticks, triggers, timing) and plays it\n" +
                   "back through the Xbox controller. Record and play them with the shortcuts (see the Shortcuts tab):\n" +
                   "by default View+Menu starts/stops recording, and View+B / View+L3 / View+R3 play macros 1 / 2 / 3.\n" +
                   "Live input is ignored while a macro plays. Up to 2 minutes per macro.",
            Location = new Point(10, 10), AutoSize = true, ForeColor = SystemColors.GrayText,
        });
        p.Controls.Add(new Label { Text = "Record into:", Location = new Point(10, 92), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _recordSlot.SetBounds(120, 89, 120, 24);
        _recordSlot.Items.AddRange(new object[] { "Macro 1", "Macro 2", "Macro 3" });
        _recordSlot.SelectedIndex = Settings.Current.MacroRecordSlot - 1;
        _recordSlot.SelectedIndexChanged += (_, _) => Settings.Update(s => s.MacroRecordSlot = _recordSlot.SelectedIndex + 1);
        p.Controls.Add(_recordSlot);

        int y = 136;
        for (int i = 0; i < 3; i++)
        {
            int slot = i + 1;
            p.Controls.Add(new Label { Text = $"Macro {slot}:", Location = new Point(10, y + 4), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
            _macroInfo[i].Location = new Point(90, y + 4);
            p.Controls.Add(_macroInfo[i]);
            var play = new Button { Text = "Play", Bounds = new Rectangle(470, y, 70, 28) };
            play.Click += (_, _) => MacroEngine.Instance.Play(slot);
            var clear = new Button { Text = "Clear", Bounds = new Rectangle(546, y, 70, 28) };
            clear.Click += (_, _) => { Settings.Update(s => s.Macros[slot - 1] = new Macro()); RefreshMacroInfo(); };
            p.Controls.AddRange(new Control[] { play, clear });
            y += 40;
        }
        return p;
    }

    void RefreshMacroInfo()
    {
        var s = Settings.Current;
        for (int i = 0; i < 3; i++)
        {
            var m = s.Macros.ElementAtOrDefault(i);
            string text = m == null || m.Frames.Count == 0 ? "(empty)" : m.Name;
            if (MacroEngine.Recording && s.MacroRecordSlot == i + 1) text = "● recording...";
            text += $"   - play: View+{MacroEngine.PlayButton(i + 1)}";
            if (_macroInfo[i].Text != text) _macroInfo[i].Text = text;
        }
    }

    // ===================================================================== desktop tab

    TabPage BuildDesktopTab()
    {
        var p = new TabPage("Desktop mode");
        p.Controls.Add(new Label
        {
            Text = "Desktop mode lets the controller drive Windows (browsing, launching games, the Xbox Cloud Gaming\n" +
                   "website). Turn it on/off with View+Y or from the tray menu. While it's on, games don't see the\n" +
                   "controller.",
            Location = new Point(10, 10), AutoSize = true, ForeColor = SystemColors.GrayText,
        });
        p.Controls.Add(new Label { Text = "Mouse speed (pixels per second at full tilt):", Location = new Point(10, 76), AutoSize = true });
        _mouseSpeed.Location = new Point(310, 73); _mouseSpeed.Value = Math.Clamp(Settings.Current.DesktopMouseSpeed, 200, 4000); _mouseSpeed.Increment = 100;
        p.Controls.Add(_mouseSpeed);
        p.Controls.Add(new Label { Text = "Scroll speed (notches per second at full tilt):", Location = new Point(10, 108), AutoSize = true });
        _scrollSpeed.Location = new Point(310, 105); _scrollSpeed.Value = Math.Clamp(Settings.Current.DesktopScrollSpeed, 2, 40);
        p.Controls.Add(_scrollSpeed);
        var auto = new CheckBox
        {
            Text = "Automatic: on whenever no game is in front (no game profile matches and the window isn't fullscreen)",
            Location = new Point(10, 136), AutoSize = true, Checked = Settings.Current.AutoDesktopMode,
        };
        auto.CheckedChanged += (_, _) => Settings.Update(s => s.AutoDesktopMode = auto.Checked);
        p.Controls.Add(auto);
        _mouseSpeed.ValueChanged += (_, _) => Settings.Update(s => s.DesktopMouseSpeed = (int)_mouseSpeed.Value);
        _scrollSpeed.ValueChanged += (_, _) => Settings.Update(s => s.DesktopScrollSpeed = (int)_scrollSpeed.Value);

        var layout = new Label
        {
            Text =
                "Left stick      move the mouse (slow near the centre, fast at full tilt)\n" +
                "Right stick     scroll (up/down and sideways)\n" +
                "A               left click (hold to drag)\n" +
                "B               right click\n" +
                "X               Enter\n" +
                "Y               Escape\n" +
                "D-pad           arrow keys\n" +
                "LB / RB         back / forward (browser)\n" +
                "LT              Task View (Win+Tab)\n" +
                "RT              switch to the last window (Alt+Tab)\n" +
                "Menu            Start menu\n" +
                "L3              middle click\n" +
                "R3              on-screen keyboard",
            Location = new Point(10, 172), AutoSize = true, Font = new Font("Consolas", 9.5f),
        };
        p.Controls.Add(layout);
        return p;
    }
}

/// <summary>"Add game": choose one of the currently open windows.</summary>
sealed class PickWindowForm : Form
{
    readonly ListView _view = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
    readonly List<WindowInfo> _windows;
    public WindowInfo? Chosen { get; private set; }

    public PickWindowForm(Icon icon)
    {
        Text = "Add game - pick the game's window";
        Icon = icon;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 420);

        Controls.Add(new Label
        {
            Text = "Start the game first (for cloud games: open the game's page in the browser), then pick its window:",
            Location = new Point(12, 12), AutoSize = true,
        });
        _view.SetBounds(12, 36, 596, 330);
        _view.Columns.Add("Program", 140);
        _view.Columns.Add("Window title", 430);
        _windows = WindowInfo.OpenWindows().OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var w in _windows) _view.Items.Add(new ListViewItem(new[] { w.ProcessName, w.Title }));
        Controls.Add(_view);

        var ok = new Button { Text = "Add", Bounds = new Rectangle(442, 378, 80, 30), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", Bounds = new Rectangle(528, 378, 80, 30), DialogResult = DialogResult.Cancel };
        Controls.AddRange(new Control[] { ok, cancel });
        AcceptButton = ok; CancelButton = cancel;

        _view.DoubleClick += (_, _) => { if (_view.SelectedIndices.Count > 0) { DialogResult = DialogResult.OK; Close(); } };
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (_view.SelectedIndices.Count == 0) { e.Cancel = true; MessageBox.Show(this, "Pick a window first."); return; }
            Chosen = _windows[_view.SelectedIndices[0]];
        };
    }
}
