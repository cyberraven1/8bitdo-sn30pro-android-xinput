using System.Diagnostics;

namespace SN30ProXInput;

/// <summary>
/// Installs the two drivers the app needs, from their official packages, so users only have to
/// download the app:
///   ViGEmBus - creates the virtual Xbox 360 controller           (winget id ViGEm.ViGEmBus)
///   HidHide  - hides the real 8BitDo from games (no double input) (winget id Nefarius.HidHide)
/// Uses Windows Package Manager (winget), which downloads the official installers, checks their
/// hashes and shows the admin prompt. Without winget it opens the official download pages.
/// </summary>
static class DriverSetup
{
    public sealed record Driver(string Name, string WingetId, string Purpose, string DownloadPage, Func<bool> IsInstalled);

    public static readonly Driver ViGEmBus = new("ViGEmBus", "ViGEm.ViGEmBus",
        "creates the virtual Xbox controller that games see",
        "https://github.com/nefarius/ViGEmBus/releases/latest",
        () => Live.VigemAvailable || ServiceExists("ViGEmBus"));

    public static readonly Driver HidHide = new("HidHide", "Nefarius.HidHide",
        "hides the real 8BitDo from games so they don't get double input",
        "https://github.com/nefarius/HidHide/releases/latest",
        () => HidHideHelper.Installed);

    public static Driver[] All => new[] { ViGEmBus, HidHide };
    public static List<Driver> Missing() => All.Where(d => !d.IsInstalled()).ToList();

    static bool ServiceExists(string name)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
            return key != null;
        }
        catch { return false; }
    }

    /// <summary>First run: if a driver is missing, ask and install. Returns true if the app should restart.</summary>
    public static bool OfferInstall(IWin32Window? owner, bool firstRun)
    {
        var missing = Missing();
        if (missing.Count == 0)
        {
            if (!firstRun) MessageBox.Show(owner, "ViGEmBus and HidHide are both installed.", "SN30ProXInput", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        string list = string.Join("\n", missing.Select(d => $"  •  {d.Name} - {d.Purpose}"));
        var answer = MessageBox.Show(owner,
            $"SN30ProXInput needs {(missing.Count == 1 ? "this free driver" : "these free drivers")}:\n\n{list}\n\n" +
            "Install now? They're downloaded from their official packages, and Windows will ask for admin permission.",
            "SN30ProXInput - setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;

        if (!WingetAvailable())
        {
            foreach (var d in missing) OpenPage(d.DownloadPage);
            MessageBox.Show(owner, "Windows Package Manager (winget) isn't available, so the official download pages were opened.\n" +
                                   "Install the driver(s), then start SN30ProXInput again.", "SN30ProXInput - setup");
            return false;
        }

        var failed = new List<string>();
        using (var wait = new SetupProgressForm())
        {
            wait.Show(owner);
            foreach (var d in missing)
            {
                wait.SetText($"Installing {d.Name}... (approve the admin prompt if Windows asks)");
                bool ok = InstallWithWinget(d.WingetId);
                Log.Info($"Driver install {d.Name}: {(ok ? "ok" : "failed")}");
                if (!ok || !d.IsInstalled()) failed.Add(d.Name);
            }
            if (!failed.Contains(HidHide.Name) && missing.Contains(HidHide))
            {
                wait.SetText("Setting up HidHide...");
                HidHideHelper.EnsureAppAllowed();
                HidHideHelper.SetHiding(true);
            }
        }

        if (failed.Count > 0)
        {
            MessageBox.Show(owner, $"Couldn't install: {string.Join(", ", failed)}.\nThe download page(s) will open so you can install manually.",
                "SN30ProXInput - setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            foreach (var d in All.Where(x => failed.Contains(x.Name))) OpenPage(d.DownloadPage);
            return false;
        }

        MessageBox.Show(owner, "Drivers installed. SN30ProXInput will restart to use them.\n\n" +
                               "If your controller was already connected, turn it off and on once so HidHide can hide it from games.",
            "SN30ProXInput - setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return true;
    }

    static bool WingetAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget", "--version") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
            p!.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    static bool InstallWithWinget(string id)
    {
        try
        {
            var psi = new ProcessStartInfo("winget",
                $"install --id {id} --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = Process.Start(psi)!;
            // keep the UI responsive while winget works
            var output = p.StandardOutput.ReadToEndAsync();
            while (!p.WaitForExit(100)) Application.DoEvents();
            Log.Info($"winget {id}: exit {p.ExitCode}: " + string.Join(" / ", output.Result.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 3 && !l.Contains('█')).TakeLast(3)));
            return p.ExitCode == 0 || output.Result.Contains("already installed", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) { Log.Error($"winget install {id} failed", e); return false; }
    }

    static void OpenPage(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Start a new copy of the app that waits for this one to exit first.</summary>
    public static void RestartApp(bool tray)
    {
        try
        {
            var args = $"--after {Environment.ProcessId}" + (tray ? " --tray" : "");
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false });
        }
        catch (Exception e) { Log.Error("Restart failed", e); }
    }

    sealed class SetupProgressForm : Form
    {
        readonly Label _text = new() { AutoSize = false, Bounds = new Rectangle(16, 16, 400, 40) };
        public SetupProgressForm()
        {
            Text = "SN30ProXInput - setup";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(432, 100);
            Font = new Font("Segoe UI", 9f);
            var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Bounds = new Rectangle(16, 62, 400, 18) };
            Controls.AddRange(new Control[] { _text, bar });
        }
        public void SetText(string t) { _text.Text = t; Application.DoEvents(); }
    }
}
