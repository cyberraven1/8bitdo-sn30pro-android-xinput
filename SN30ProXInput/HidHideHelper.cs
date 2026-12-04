using System.Diagnostics;
using HidSharp;

namespace SN30ProXInput;

/// <summary>
/// Keeps HidHide configured for this app without manual steps:
///  - this exe (wherever it currently lives) is on HidHide's allowed-applications list
///  - the 8BitDo's HID device is on HidHide's hidden-devices list (e.g. after re-pairing)
/// Does nothing if HidHide isn't installed. Never changes whether hiding is switched on.
/// </summary>
static class HidHideHelper
{
    static readonly string Cli = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe");

    public static bool Installed => File.Exists(Cli);

    /// <summary>Whether HidHide's device hiding is switched on (null if HidHide isn't installed / can't be read).</summary>
    public static bool? IsHiding()
    {
        if (!Installed) return null;
        string? state = Run("--cloak-state");
        if (state == null) return null;
        if (state.Contains("--cloak-on")) return true;
        if (state.Contains("--cloak-off")) return false;
        return null;
    }

    /// <summary>Switch HidHide's device hiding on or off. Returns true on success.</summary>
    public static bool SetHiding(bool on) => Installed && Run(on ? "--cloak-on" : "--cloak-off") != null;

    /// <summary>Make sure this exe is allowed to see hidden devices. Returns a message if something was fixed.</summary>
    public static string? EnsureAppAllowed()
    {
        if (!Installed || Environment.ProcessPath is not string exe) return null;
        string? list = Run("--app-list");
        if (list == null || list.Contains(exe, StringComparison.OrdinalIgnoreCase)) return null;
        return Run("--app-reg", exe) != null ? "Added this app's new location to HidHide's allowed list." : null;
    }

    /// <summary>Make sure the given controller is hidden from other programs. Returns a message if something was fixed.</summary>
    public static string? EnsureDeviceHidden(HidDevice dev)
    {
        if (!Installed) return null;
        string? id = InstanceId(dev);
        if (id == null) return null;
        // Only ever hide the Bluetooth connection. A USB cable connection must stay visible so
        // 8BitDo Ultimate Software and the Firmware Updater can find the controller.
        if (!id.Contains(BluetoothHidService, StringComparison.OrdinalIgnoreCase)) return null;
        string? list = Run("--dev-list");
        if (list == null || list.Contains(id, StringComparison.OrdinalIgnoreCase)) return null;
        return Run("--dev-hide", id) != null ? "Your 8BitDo was re-paired, so HidHide now hides its new connection too." : null;
    }

    /// <summary>
    /// Device path "\\?\hid#{...}_vid&amp;00022dc8_pid&amp;2101#a&amp;d4376e4&amp;0&amp;0000#{guid}"
    /// -> instance id "HID\{...}_VID&amp;00022DC8_PID&amp;2101\A&amp;D4376E4&amp;0&amp;0000".
    /// </summary>
    /// <summary>Bluetooth HID service class GUID, which appears in the instance id of Bluetooth HID devices.</summary>
    const string BluetoothHidService = "{00001124-0000-1000-8000-00805F9B34FB}";

    /// <summary>Process names of 8BitDo's own tools, which need to see the controller.</summary>
    public static readonly string[] EightBitDoTools = { "8BitDo Ultimate Software", "8BitDo Firmware Updater" };

    static string? InstanceId(HidDevice dev)
    {
        string path = dev.DevicePath;
        if (path.StartsWith(@"\\?\")) path = path[4..];
        var parts = path.Split('#');
        if (parts.Length < 3) return null;
        return string.Join('\\', parts[0], parts[1], parts[2]).ToUpperInvariant();
    }

    static string? Run(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(Cli)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } return null; }
            return p.ExitCode == 0 ? output : null;
        }
        catch { return null; }
    }
}
