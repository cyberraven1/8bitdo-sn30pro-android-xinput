using System.Diagnostics;
using System.Security.Cryptography;

namespace SN30ProXInput;

/// <summary>
/// Installs and checks the two drivers the app needs, so users only have to download the app:
///   ViGEmBus - creates the virtual Xbox 360 controller
///   HidHide  - hides the real 8BitDo from games (no double input)
///
/// ViGEmBus is no longer developed, so the app doesn't depend on its download staying online:
/// the official signed installer (v1.22.0) ships with the app in drivers\ and is checked against
/// a pinned SHA-256 before it runs. HidHide (still maintained) comes from Windows Package Manager.
/// If ViGEmBus is installed but stops loading (for example after a Windows update), the app says
/// so and offers to reinstall it from the bundled copy.
/// </summary>
static class DriverSetup
{
    public sealed record Driver(string Name, string WingetId, string Purpose, string DownloadPage, Func<bool> IsInstalled);

    public static readonly Driver ViGEmBus = new("ViGEmBus", "ViGEm.ViGEmBus",
        "creates the virtual Xbox controller that games see",
        "https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0",
        () => Live.VigemAvailable || ServiceExists("ViGEmBus"));

    public static readonly Driver HidHide = new("HidHide", "Nefarius.HidHide",
        "hides the real 8BitDo from games so they don't get double input",
        "https://github.com/nefarius/HidHide/releases/latest",
        () => HidHideHelper.Installed);

    public static Driver[] All => new[] { ViGEmBus, HidHide };
    public static List<Driver> Missing() => All.Where(d => !d.IsInstalled()).ToList();

    // ---- bundled ViGEmBus installer ----
    public const string BundledViGEmFile = "ViGEmBus_1.22.0_x64_x86_arm64.exe";
    public const string BundledViGEmSha256 = "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A";

    /// <summary>The bundled installer, if present and its SHA-256 matches the pinned value.</summary>
    public static string? BundledViGEmInstaller()
    {
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "drivers"), Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "drivers")) })
        {
            string path = Path.Combine(dir, BundledViGEmFile);
            if (!File.Exists(path)) continue;
            try
            {
                using var stream = File.OpenRead(path);
                string hash = Convert.ToHexString(SHA256.HashData(stream));
                if (hash.Equals(BundledViGEmSha256, StringComparison.OrdinalIgnoreCase)) return path;
                Log.Error($"Bundled ViGEmBus installer has an unexpected SHA-256 ({hash}) - not using it");
            }
            catch (Exception e) { Log.Error("Couldn't read the bundled ViGEmBus installer", e); }
        }
        return null;
    }

    static bool ServiceExists(string name)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
            return key != null;
        }
        catch { return false; }
    }

    /// <summary>
    /// Why the virtual controller driver isn't usable, when that is NOT simply "not installed yet":
    /// the driver is installed but won't load. Null when it just isn't installed.
    /// </summary>
    public static string? DescribeBackendProblem(string? backendError)
    {
        if (!ServiceExists("ViGEmBus")) return null;
        string detail = backendError is null or "not installed" ? "its device isn't running" : backendError;
        return $"ViGEmBus is installed but isn't working ({detail}). A Windows update may have blocked or removed it.";
    }

    /// <summary>
    /// If a driver is missing or broken, ask and install/repair. Returns true if the app should restart.
    /// </summary>
    public static bool OfferInstall(IWin32Window? owner, bool firstRun)
    {
        var missing = Missing();
        bool repairViGEm = Live.DriverProblem != null;
        if (missing.Count == 0 && !repairViGEm)
        {
            if (!firstRun) MessageBox.Show(owner, "ViGEmBus and HidHide are both installed and working.", "SN30ProXInput", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        var lines = missing.Select(d => $"  •  {d.Name} - {d.Purpose}").ToList();
        if (repairViGEm) lines.Insert(0, "  •  ViGEmBus - installed but not working; it will be reinstalled");
        var answer = MessageBox.Show(owner,
            (repairViGEm ? Live.DriverProblem + "\n\n" : "") +
            $"SN30ProXInput needs {(lines.Count == 1 ? "this free driver" : "these free drivers")}:\n\n{string.Join("\n", lines)}\n\n" +
            "Install now? Windows will ask for admin permission.",
            "SN30ProXInput - setup", MessageBoxButtons.YesNo, repairViGEm ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;

        var work = new List<Driver>(missing);
        if (repairViGEm) work.Insert(0, ViGEmBus);

        var failed = new List<string>();
        using (var wait = new SetupProgressForm())
        {
            wait.Show(owner);
            foreach (var d in work)
            {
                wait.SetText($"Installing {d.Name}... (approve the admin prompt if Windows asks)");
                bool ok = d == ViGEmBus ? InstallViGEm(repairViGEm) : InstallWithWinget(d.WingetId);
                bool present = d == ViGEmBus ? ViGEmWorks() : d.IsInstalled();
                Log.Info($"Driver install {d.Name}: {(ok ? "ok" : "failed")}, working: {present}");
                if (!ok || !present) failed.Add(d.Name);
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
            MessageBox.Show(owner, $"Couldn't install: {string.Join(", ", failed)}.\n" +
                                   "The download page(s) will open so you can install manually. If ViGEmBus still won't work after that, " +
                                   "restart the PC; the troubleshooting log (tray menu) has the details.",
                "SN30ProXInput - setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            foreach (var d in All.Where(x => failed.Contains(x.Name))) OpenPage(d.DownloadPage);
            return false;
        }

        MessageBox.Show(owner, "Drivers installed. SN30ProXInput will restart to use them.\n\n" +
                               "If your controller was already connected, turn it off and on once so HidHide can hide it from games.",
            "SN30ProXInput - setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return true;
    }

    static bool ViGEmWorks()
    {
        using var b = PadBackends.Create(out _);
        return b != null;
    }

    /// <summary>ViGEmBus: bundled signed installer first, then winget.</summary>
    static bool InstallViGEm(bool repair)
    {
        string? bundled = BundledViGEmInstaller();
        if (bundled != null)
        {
            // Advanced Installer bootstrapper: /exenoui = no bootstrapper UI, the rest goes to Windows Installer
            string args = "/exenoui /qn /norestart" + (repair ? " REINSTALL=ALL REINSTALLMODE=vomus" : "");
            int? code = RunElevated(bundled, args);
            Log.Info($"Bundled ViGEmBus installer ({(repair ? "repair" : "install")}): exit {code?.ToString() ?? "not started"}");
            if (code is 0 or 3010) return true;         // 3010 = success, restart recommended
            if (repair && code != null)
            {
                // repair refused (e.g. Windows thinks it isn't installed any more): try a plain install
                code = RunElevated(bundled, "/exenoui /qn /norestart");
                Log.Info($"Bundled ViGEmBus installer (install after failed repair): exit {code?.ToString() ?? "not started"}");
                if (code is 0 or 3010) return true;
            }
        }
        return WingetAvailable() && InstallWithWinget(ViGEmBus.WingetId);
    }

    /// <summary>Runs a program as administrator (UAC prompt) and waits. Null if it couldn't start or was declined.</summary>
    static int? RunElevated(string file, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, Verb = "runas" });
            if (p == null) return null;
            while (!p.WaitForExit(100)) Application.DoEvents();
            return p.ExitCode;
        }
        catch (Exception e) { Log.Error($"Couldn't run {Path.GetFileName(file)} as administrator", e); return null; }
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
        if (!WingetAvailable()) return false;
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
            var output = p.StandardOutput.ReadToEndAsync();   // keep the UI responsive while winget works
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
