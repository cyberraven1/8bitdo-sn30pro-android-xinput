using System.Diagnostics;
using System.Management;

namespace SN30ProXInput;

/// <summary>
/// Checks whether Windows is allowed to power down the Bluetooth path to the controller
/// (the radio, its USB hub, or the controller's Bluetooth HID link). When it is, the controller
/// can go silent while still "connected". The fix (tools\fix-bluetooth-power.ps1) needs admin,
/// so the app only detects it and offers to run the fix.
/// </summary>
static class PowerCheck
{
    /// <summary>Instance names where "Allow the computer to turn off this device" is still on.</summary>
    public static List<string> PowerManagedLinks()
    {
        var found = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, Enable FROM MSPower_DeviceEnable");
            foreach (ManagementObject o in searcher.Get())
            {
                string name = (string)o["InstanceName"];
                bool on = (bool)o["Enable"];
                bool relevant = name.Contains("VID&00022DC8", StringComparison.OrdinalIgnoreCase) && name.StartsWith("BTHENUM", StringComparison.OrdinalIgnoreCase)
                                || IsBluetoothRadio(name);
                if (on && relevant) found.Add(name);
            }
        }
        catch (Exception e) { Log.Error("Power check failed", e); }
        return found;
    }

    static bool IsBluetoothRadio(string instanceName)
    {
        // the USB Bluetooth radio(s) on this PC, e.g. USB\VID_13D3&PID_3567&MI_00\...
        foreach (var id in RadioIds.Value)
            if (instanceName.StartsWith(id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static readonly Lazy<List<string>> RadioIds = new(() =>
    {
        var ids = new List<string>();
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_PnPEntity WHERE PNPClass = 'Bluetooth' AND DeviceID LIKE 'USB%'");
            foreach (ManagementObject o in s.Get()) ids.Add((string)o["DeviceID"]);
        }
        catch { }
        return ids;
    });

    /// <summary>Called when a controller connects: warns (once per run) if power-saving could stall it.</summary>
    public static void CheckOnConnect()
    {
        if (_warned) return;
        var links = PowerManagedLinks();
        if (links.Count == 0) return;
        _warned = true;
        Log.Info("Windows may power down the Bluetooth link: " + string.Join("; ", links));
        Live.Notices.Enqueue("Windows can put your controller's Bluetooth to sleep, which can make it stop responding. " +
                             "Right-click the tray icon > Fix Bluetooth power settings.");
    }
    static bool _warned;

    /// <summary>Location of the fix script (tools\ next to the dist\ folder).</summary>
    public static string? FixScript()
    {
        string exeDir = AppContext.BaseDirectory;
        foreach (var candidate in new[]
                 {
                     Path.Combine(exeDir, "tools", "fix-bluetooth-power.ps1"),
                     Path.GetFullPath(Path.Combine(exeDir, "..", "tools", "fix-bluetooth-power.ps1")),
                 })
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    /// <summary>Runs the fix script as administrator (UAC prompt). Returns false if it couldn't start.</summary>
    public static bool RunFix()
    {
        string? script = FixScript();
        if (script == null) return false;
        string shell = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe"))
            ? "pwsh.exe" : "powershell.exe";
        try
        {
            var p = Process.Start(new ProcessStartInfo(shell, $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            Log.Info("Started the Bluetooth power fix");
            if (p != null)
                Task.Run(() =>
                {
                    p.WaitForExit();
                    _warned = false;
                    Live.Notices.Enqueue(p.ExitCode == 0
                        ? "Bluetooth power settings fixed. Your controller reconnects in a few seconds."
                        : "The Bluetooth power fix didn't finish - see the troubleshooting log.");
                });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return true; } // UAC prompt declined
    }
}
