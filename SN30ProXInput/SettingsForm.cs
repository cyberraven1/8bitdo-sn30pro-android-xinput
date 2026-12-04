namespace SN30ProXInput;

/// <summary>
/// Controller settings and per-game profiles. The first entry is the Default profile (used when no game
/// profile matches the window in front). Every change applies immediately and is saved.
/// </summary>
sealed class SettingsForm : Form
{
    readonly ListBox _list = new() { IntegralHeight = false };
    readonly Button _add = new() { Text = "Add game..." };
    readonly Button _remove = new() { Text = "Remove" };

    readonly TextBox _name = new();
    readonly TextBox _exe = new();
    readonly Button _browse = new() { Text = "Browse..." };
    readonly TextBox _title = new();
    readonly CheckBox _nintendo = new() { Text = "Nintendo layout (swap A/B and X/Y)", AutoSize = true };
    readonly NumericUpDown _lDz = Percent(), _rDz = Percent(), _tDz = Percent();
    readonly Dictionary<string, CheckBox> _turbo = new();
    readonly NumericUpDown _rate = new() { Minimum = 2, Maximum = 30, Value = 10, Width = 60 };
    readonly Label _active = new() { AutoSize = true };
    readonly CheckBox _notify = new() { Text = "Notify when a game profile switches on/off", AutoSize = true };
    readonly Label[] _gameOnly;

    readonly System.Windows.Forms.Timer _activeTimer = new() { Interval = 500 };
    bool _loading;

    static NumericUpDown Percent() => new() { Minimum = 0, Maximum = 40, Width = 60 };

    public SettingsForm(Icon icon)
    {
        Text = "SN30ProXInput - controller settings & game profiles";
        Icon = icon;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(700, 500);

        // ---- left: profiles ----
        Controls.Add(new Label { Text = "Profiles", Location = new Point(12, 12), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        _list.SetBounds(12, 34, 210, 380);
        _add.SetBounds(12, 422, 102, 30);
        _remove.SetBounds(120, 422, 102, 30);
        Controls.AddRange(new Control[] { _list, _add, _remove });

        // ---- right: selected profile ----
        var box = new GroupBox { Text = "Selected profile", Bounds = new Rectangle(236, 12, 452, 440) };
        Controls.Add(box);
        int y = 26;
        Label L(string text, int top) { var l = new Label { Text = text, Location = new Point(14, top + 3), AutoSize = true }; box.Controls.Add(l); return l; }

        var lName = L("Name:", y); _name.SetBounds(150, y, 285, 24); box.Controls.Add(_name); y += 34;
        var lExe = L("Program:", y); _exe.SetBounds(150, y, 195, 24); _browse.SetBounds(350, y - 1, 85, 27); box.Controls.AddRange(new Control[] { _exe, _browse }); y += 34;
        var lTitle = L("Window title contains:", y); _title.SetBounds(150, y, 285, 24); box.Controls.Add(_title); y += 28;
        var hint = new Label
        {
            Text = "Optional - for cloud games in a browser,\ne.g. program \"msedge\" + title \"Forza\".",
            Location = new Point(150, y), AutoSize = true, ForeColor = SystemColors.GrayText,
        };
        box.Controls.Add(hint); y += 44;
        _gameOnly = new[] { lName, lExe, lTitle, hint };

        _nintendo.Location = new Point(14, y); box.Controls.Add(_nintendo); y += 32;
        L("Left stick deadzone (%):", y); _lDz.Location = new Point(220, y); box.Controls.Add(_lDz); y += 30;
        L("Right stick deadzone (%):", y); _rDz.Location = new Point(220, y); box.Controls.Add(_rDz); y += 30;
        L("Trigger deadzone (%):", y); _tDz.Location = new Point(220, y); box.Controls.Add(_tDz); y += 38;

        var turboBox = new GroupBox { Text = "Turbo (held button repeats)", Bounds = new Rectangle(10, y, 430, 96) };
        box.Controls.Add(turboBox);
        int tx = 12;
        foreach (var b in ControlProfile.TurboButtons)
        {
            var cb = new CheckBox { Text = b, AutoSize = true, Location = new Point(tx, 26) };
            _turbo[b] = cb; turboBox.Controls.Add(cb);
            tx += 52;
        }
        turboBox.Controls.Add(new Label { Text = "Speed (presses per second):", Location = new Point(12, 62), AutoSize = true });
        _rate.Location = new Point(190, 59); turboBox.Controls.Add(_rate);

        // ---- bottom ----
        _active.Location = new Point(12, 466);
        _notify.Location = new Point(236, 465);
        var close = new Button { Text = "Close", Bounds = new Rectangle(608, 460, 80, 30) };
        close.Click += (_, _) => Close();
        Controls.AddRange(new Control[] { _active, _notify, close });
        CancelButton = close;

        // ---- events ----
        _list.SelectedIndexChanged += (_, _) => LoadSelected();
        _add.Click += (_, _) => AddGame();
        _remove.Click += (_, _) => RemoveSelected();
        _browse.Click += (_, _) => BrowseExe();

        _name.TextChanged += (_, _) => Edit(p => p.Name = _name.Text.Trim(), refreshList: true);
        _exe.TextChanged += (_, _) => Edit(p => p.Exe = CleanExe(_exe.Text), refreshList: true);
        _title.TextChanged += (_, _) => Edit(p => p.TitleContains = string.IsNullOrWhiteSpace(_title.Text) ? null : _title.Text.Trim());
        _nintendo.CheckedChanged += (_, _) => Edit(p => p.NintendoLayout = _nintendo.Checked);
        _lDz.ValueChanged += (_, _) => Edit(p => p.LeftStickDeadzone = (int)_lDz.Value);
        _rDz.ValueChanged += (_, _) => Edit(p => p.RightStickDeadzone = (int)_rDz.Value);
        _tDz.ValueChanged += (_, _) => Edit(p => p.TriggerDeadzone = (int)_tDz.Value);
        _rate.ValueChanged += (_, _) => Edit(p => p.TurboRate = (int)_rate.Value);
        foreach (var (b, cb) in _turbo)
            cb.CheckedChanged += (_, _) => Edit(p =>
            {
                p.Turbo.Remove(b);
                if (cb.Checked) p.Turbo.Add(b);
            });

        _notify.Checked = Settings.Current.ProfileNotifications;
        _notify.CheckedChanged += (_, _) => Settings.Update(s => s.ProfileNotifications = _notify.Checked);

        _activeTimer.Tick += (_, _) => _active.Text = "Active now: " + ProfileResolver.Active.Name;
        _activeTimer.Start();
        FormClosed += (_, _) => _activeTimer.Stop();

        RefreshList(0);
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
        foreach (var g in s.Games)
            _list.Items.Add($"{(string.IsNullOrWhiteSpace(g.Name) ? "(unnamed)" : g.Name)}  [{g.Exe}]");
        _list.EndUpdate();
        _loading = false;
        _list.SelectedIndex = Math.Clamp(select, 0, _list.Items.Count - 1);
    }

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
        foreach (var l in _gameOnly) l.Enabled = game;
        _remove.Enabled = game;

        _nintendo.Checked = p.NintendoLayout;
        _lDz.Value = Math.Clamp(p.LeftStickDeadzone, 0, 40);
        _rDz.Value = Math.Clamp(p.RightStickDeadzone, 0, 40);
        _tDz.Value = Math.Clamp(p.TriggerDeadzone, 0, 40);
        foreach (var (b, cb) in _turbo) cb.Checked = p.Turbo.Contains(b);
        _rate.Value = Math.Clamp(p.TurboRate, 2, 30);
        _loading = false;
    }

    void Edit(Action<ControlProfile> change, bool refreshList = false)
    {
        if (_loading || _list.SelectedIndex < 0) return;
        int gi = GameIndex;
        Settings.Update(s => change(Get(s, gi)));
        if (refreshList)
        {
            // update the list entry text without disturbing the text box being typed in
            _loading = true;
            var g = Get(Settings.Current, gi);
            if (!g.IsDefault) _list.Items[_list.SelectedIndex] = $"{(string.IsNullOrWhiteSpace(g.Name) ? "(unnamed)" : g.Name)}  [{g.Exe}]";
            _loading = false;
        }
    }

    static string? CleanExe(string text)
    {
        string t = text.Trim();
        if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t = t[..^4];
        return t.Length == 0 ? "" : t;   // "" (not null) so a game profile never becomes the default
    }

    void AddGame()
    {
        using var pick = new PickWindowForm(Icon!);
        if (pick.ShowDialog(this) != DialogResult.OK || pick.Chosen is not WindowInfo w) return;

        string name = w.Title.Length > 0 ? w.Title : w.ProcessName;
        string? titleFilter = null;
        if (IsBrowser(w.ProcessName))
        {
            // cloud gaming in a browser: match on the page title rather than the browser
            name = FirstTitlePart(w.Title);
            titleFilter = name;
        }
        if (name.Length > 40) name = name[..40].Trim();

        var basis = Settings.Current.Default!;
        Settings.Update(s => s.Games.Add(new ControlProfile
        {
            Name = name,
            Exe = w.ProcessName,
            TitleContains = titleFilter,
            NintendoLayout = basis.NintendoLayout,
            LeftStickDeadzone = basis.LeftStickDeadzone,
            RightStickDeadzone = basis.RightStickDeadzone,
            TriggerDeadzone = basis.TriggerDeadzone,
            TurboRate = basis.TurboRate,
        }));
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
        if (dlg.ShowDialog(this) == DialogResult.OK)
            _exe.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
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
