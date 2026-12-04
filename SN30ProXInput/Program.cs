// SN30ProXInput: turns an 8BitDo controller in Android (D-input) mode into a
// virtual Xbox 360 (XInput) controller via ViGEmBus.
//
// Improvements over the original SN30pro-Xcloud_Windows:
//  - D-pad diagonals work (8-way hat instead of 4 exact values)
//  - Full stick precision (16-bit, or whatever the controller reports) instead of 8-bit
//  - Reads the controller's own HID report descriptor, so axis ranges, report layout and
//    other 8BitDo product IDs are handled automatically (fixed layout kept as a fallback)
//  - Auto-reconnects when the controller sleeps / disconnects; waits if it isn't plugged in yet
//  - Sends one report per controller update instead of ~20 (lower latency, less CPU)
//  - Clean Ctrl+C exit, clear error if ViGEmBus isn't installed
//  - Optional: --nintendo (swap A/B, X/Y), --monitor (live input view), --list, --pid

using System.Diagnostics;
using System.Runtime.InteropServices;
using HidSharp;
using HidSharp.Reports;
using HidSharp.Reports.Input;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace SN30ProXInput;

static class Hid
{
    public const int Vendor8BitDo = 0x2DC8;

    public const uint GenericDesktopJoystick = 0x00010004;
    public const uint GenericDesktopGamepad = 0x00010005;
    public const uint X = 0x00010030, Y = 0x00010031, Z = 0x00010032;
    public const uint Rx = 0x00010033, Ry = 0x00010034, Rz = 0x00010035;
    public const uint HatSwitch = 0x00010039;
    public const uint SimAccelerator = 0x000200C4, SimBrake = 0x000200C5;
    public const uint ButtonPage = 0x00090000;
}

/// <summary>Controller state in a neutral form, filled by a decoder.</summary>
sealed class PadState
{
    public short LX, LY, RX, RY;
    public byte LT, RT;
    public readonly bool[] Buttons = new bool[33]; // HID buttons 1..32
    public int Hat = -1;                            // 0 = up, clockwise to 7 = up-left; -1 = centred

    public bool Btn(int n) => n > 0 && n < Buttons.Length && Buttons[n];
}

/// <summary>What the virtual Xbox 360 controller receives (also what the viewer window shows).</summary>
sealed class XboxState
{
    public bool A, B, X, Y, LB, RB, Back, Start, Guide, LS, RS, Up, Down, Left, Right;
    public short LX, LY, RX, RY;
    public byte LT, RT;

    public XboxState Clone() => (XboxState)MemberwiseClone();

    public static XboxState From(PadState s, ControlProfile p, bool forceNintendo)
    {
        var x = From(s, p.NintendoLayout || forceNintendo);
        if (p.SwapSticks) { (x.LX, x.RX) = (x.RX, x.LX); (x.LY, x.RY) = (x.RY, x.LY); }
        (x.LX, x.LY) = Shaping.Stick(x.LX, x.LY, p.LeftStickDeadzone, p.LeftStick);
        (x.RX, x.RY) = Shaping.Stick(x.RX, x.RY, p.RightStickDeadzone, p.RightStick);
        if (p.DpadToLeftStick && (x.Up || x.Down || x.Left || x.Right))
        {
            // D-pad drives the left stick at full tilt (diagonals normalised)
            double dx = (x.Right ? 1 : 0) - (x.Left ? 1 : 0), dy = (x.Up ? 1 : 0) - (x.Down ? 1 : 0);
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len > 0) { x.LX = (short)Math.Round(dx / len * 32767); x.LY = (short)Math.Round(dy / len * 32767); }
            x.Up = x.Down = x.Left = x.Right = false;
        }
        x.LT = Shaping.Trigger(x.LT, p.TriggerDeadzone);
        x.RT = Shaping.Trigger(x.RT, p.TriggerDeadzone);
        return x;
    }

    public static XboxState From(PadState s, bool nintendo)
    {
        // HID button numbering used by 8BitDo (and Android) gamepads:
        // 1 A, 2 B, 4 X, 5 Y, 7 L1, 8 R1, 9 L2, 10 R2, 11 Select, 12 Start, 13 Home, 14 L3, 15 R3
        var x = new XboxState
        {
            A = s.Btn(1), B = s.Btn(2), X = s.Btn(4), Y = s.Btn(5),
            LB = s.Btn(7), RB = s.Btn(8),
            Back = s.Btn(11), Start = s.Btn(12), Guide = s.Btn(13),
            LS = s.Btn(14), RS = s.Btn(15),
            LX = s.LX, LY = s.LY, RX = s.RX, RY = s.RY,
            // Analog trigger value, but a digital L2/R2 press always counts as fully pressed.
            LT = s.Btn(9) ? (byte)255 : s.LT,
            RT = s.Btn(10) ? (byte)255 : s.RT,
        };
        if (nintendo) { (x.A, x.B) = (x.B, x.A); (x.X, x.Y) = (x.Y, x.X); }

        // 8-way D-pad: 0 up, 1 up-right, 2 right, 3 down-right, 4 down, 5 down-left, 6 left, 7 up-left
        int h = s.Hat;
        x.Up = h is 7 or 0 or 1;
        x.Right = h is 1 or 2 or 3;
        x.Down = h is 3 or 4 or 5;
        x.Left = h is 5 or 6 or 7;
        return x;
    }
}

/// <summary>Shared between the controller thread and the viewer window.</summary>
static class Live
{
    public static volatile XboxState? Current;
    public static volatile string Status = "Starting...";
    public static volatile bool Connected;
    /// <summary>The virtual Xbox controller is currently plugged in.</summary>
    public static volatile bool VirtualPad;
    /// <summary>ViGEmBus is installed, so a virtual controller can be created.</summary>
    public static volatile bool VigemAvailable;
    /// <summary>Messages for the tray to show as notifications.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Notices = new();
    /// <summary>Requests for the UI thread (e.g. a shortcut toggling the viewer).</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<UiRequest> Requests = new();
    /// <summary>Turbo paused with the shortcut.</summary>
    public static volatile bool TurboPaused;
    /// <summary>Second controller (player 2) connected.</summary>
    public static volatile bool Player2Connected;
    /// <summary>Player 1 connection stats text, e.g. "updates every 7.5 ms (133/s) while moving".</summary>
    public static volatile string Stats = "";
}

/// <summary>Measures how often the controller sends updates while it's being moved.</summary>
sealed class LinkStats
{
    readonly Queue<double> _intervals = new();
    long _lastTicks;
    int _count;
    long _windowStart;
    public int ReportsLastSecond { get; private set; }
    public double? TypicalIntervalMs { get; private set; }

    public void OnReport(long nowTicks)
    {
        double freqMs = Stopwatch.Frequency / 1000.0;
        if (_lastTicks != 0)
        {
            double ms = (nowTicks - _lastTicks) / freqMs;
            if (ms < 100) // only back-to-back updates (the controller is silent when nothing changes)
            {
                _intervals.Enqueue(ms);
                while (_intervals.Count > 120) _intervals.Dequeue();
                var sorted = _intervals.OrderBy(v => v).ToList();
                if (sorted.Count >= 10) TypicalIntervalMs = sorted[sorted.Count / 2];
            }
        }
        _lastTicks = nowTicks;
        _count++;
        if (_windowStart == 0) _windowStart = nowTicks;
        if ((nowTicks - _windowStart) / freqMs >= 1000)
        {
            ReportsLastSecond = _count;
            _count = 0;
            _windowStart = nowTicks;
        }
    }

    public string Describe() => TypicalIntervalMs is double ms
        ? $"Bluetooth: updates every {ms:0.0} ms ({1000 / ms:0}/s) while moving"
        : "Bluetooth: move a stick to measure the update rate";
}

interface IDecoder
{
    string Description { get; }
    bool Decode(byte[] buf, int count, PadState s);
}

/// <summary>Decodes reports using the HID report descriptor the controller provides.</summary>
sealed class DescriptorDecoder : IDecoder
{
    readonly ReportDescriptor _rd;
    readonly DeviceItemInputParser _parser;
    readonly Dictionary<uint, (int v, int min, int max)> _axes = new();

    public string Description => "HID descriptor (automatic layout)";

    public string Summary { get; }
    readonly HashSet<byte> _gamepadReportIds;

    DescriptorDecoder(ReportDescriptor rd, DeviceItem item)
    {
        _rd = rd;
        _parser = item.CreateDeviceItemInputParser();

        // Only decode the report(s) that carry the sticks; other reports (vendor/LED data)
        // would otherwise be parsed as "nothing pressed".
        _gamepadReportIds = item.InputReports
            .Where(r => r.DataItems.Any(d => d.Usages.GetAllValues().Contains(Hid.X)))
            .Select(r => r.ReportID).ToHashSet();

        var lines = new List<string>();
        foreach (var r in item.InputReports)
            foreach (var d in r.DataItems)
            {
                var u = d.Usages.GetAllValues().ToList();
                if (u.Count == 0) continue; // padding
                string names = u.Count > 3 ? $"{Name(u[0])}..{Name(u[^1])}" : string.Join(",", u.Select(Name));
                var (min, max) = Range(d);
                string used = _gamepadReportIds.Contains(r.ReportID) ? "" : " (ignored)";
                lines.Add($"  report {r.ReportID}: {names} x{d.ElementCount}, {d.ElementBits} bits, range {min}..{max}{used}");
            }
        Summary = string.Join(Environment.NewLine, lines);
    }

    static string Name(uint u) => u switch
    {
        Hid.SimAccelerator => "Accelerator(RT)",
        Hid.SimBrake => "Brake(LT)",
        _ => ((Usage)u).ToString(),
    };

    /// <summary>
    /// Logical range of a field. Some controllers (including the SN30 Pro for Android) declare a
    /// broken range for 16-bit sticks (e.g. 0..1 or 0..-1 because 0xFFFF was encoded as signed),
    /// so if the range is clearly too small for the field size, use the full unsigned bit range.
    /// </summary>
    static (int min, int max) Range(DataItem d)
    {
        int min = d.LogicalMinimum, max = d.LogicalMaximum;
        int bits = d.ElementBits;
        if (bits > 4 && bits < 32 && min >= 0 && (long)max - min < (1L << (bits - 2)))
            return (0, (int)((1L << bits) - 1));
        return (min, max);
    }

    public static DescriptorDecoder? TryCreate(HidDevice dev)
    {
        try
        {
            var rd = dev.GetReportDescriptor();
            var item = rd.DeviceItems.FirstOrDefault(i => i.Usages.GetAllValues()
                .Any(u => u == Hid.GenericDesktopGamepad || u == Hid.GenericDesktopJoystick));
            if (item == null) return null;

            // Must at least have a left stick, otherwise it isn't the gamepad interface.
            var usages = item.InputReports.SelectMany(r => r.DataItems)
                .SelectMany(d => d.Usages.GetAllValues()).ToHashSet();
            if (!usages.Contains(Hid.X) || !usages.Contains(Hid.Y)) return null;

            return new DescriptorDecoder(rd, item);
        }
        catch
        {
            return null;
        }
    }

    public bool Decode(byte[] buf, int count, PadState s)
    {
        if (count < 1) return false;
        if (_gamepadReportIds.Count > 0 && !_gamepadReportIds.Contains(buf[0])) return false;
        if (!_rd.TryGetReport(ReportType.Input, buf[0], out var report)) return false;
        if (!_parser.TryParseReport(buf, 0, report)) return false;

        _axes.Clear();
        for (int i = 0; i < _parser.ValueCount; i++)
        {
            var dv = _parser.GetValue(i);
            uint usage = dv.Usages.FirstOrDefault();
            int v = dv.GetLogicalValue();
            var (min, max) = Range(dv.DataItem);

            if ((usage & 0xFFFF0000) == Hid.ButtonPage)
            {
                int n = (int)(usage & 0xFFFF);
                if (n >= 1 && n < s.Buttons.Length) s.Buttons[n] = v != 0;
            }
            else if (usage == Hid.HatSwitch)
            {
                s.Hat = Map.Hat(v, min, max);
            }
            else
            {
                _axes[usage] = (v, min, max);
            }
        }

        if (_axes.TryGetValue(Hid.X, out var a)) s.LX = Map.Stick(a.v, a.min, a.max, false);
        if (_axes.TryGetValue(Hid.Y, out a)) s.LY = Map.Stick(a.v, a.min, a.max, true);

        // Right stick: Android-style pads use Z/Rz; others use Rx/Ry.
        bool rightOnZ = _axes.ContainsKey(Hid.Z) && _axes.ContainsKey(Hid.Rz);
        uint rxU = rightOnZ ? Hid.Z : Hid.Rx, ryU = rightOnZ ? Hid.Rz : Hid.Ry;
        if (_axes.TryGetValue(rxU, out a)) s.RX = Map.Stick(a.v, a.min, a.max, false);
        if (_axes.TryGetValue(ryU, out a)) s.RY = Map.Stick(a.v, a.min, a.max, true);

        // Triggers: Android uses Brake (LT) / Accelerator (RT); fall back to Rx/Ry if they're free.
        s.LT = s.RT = 0;
        if (_axes.TryGetValue(Hid.SimBrake, out a)) s.LT = Map.Trigger(a.v, a.min, a.max);
        else if (rightOnZ && _axes.TryGetValue(Hid.Rx, out a)) s.LT = Map.Trigger(a.v, a.min, a.max);
        if (_axes.TryGetValue(Hid.SimAccelerator, out a)) s.RT = Map.Trigger(a.v, a.min, a.max);
        else if (rightOnZ && _axes.TryGetValue(Hid.Ry, out a)) s.RT = Map.Trigger(a.v, a.min, a.max);

        return true;
    }
}

/// <summary>
/// Fallback for the SN30 Pro for Android (2DC8:2101) if the descriptor can't be read.
/// Same byte layout the original tool assumed, but with all 16 bits of each stick and 8-way hat.
/// </summary>
sealed class FixedLayoutDecoder : IDecoder
{
    public string Description => "fixed SN30 Pro for Android layout (fallback)";

    public bool Decode(byte[] b, int count, PadState s)
    {
        if (count < 14) return false;

        int bits = b[1] | (b[2] << 8);
        for (int n = 1; n <= 16; n++) s.Buttons[n] = (bits & (1 << (n - 1))) != 0;

        s.Hat = Map.Hat(b[3], 0, 7);
        s.LX = Map.Stick(b[4] | (b[5] << 8), 0, 65535, false);
        s.LY = Map.Stick(b[6] | (b[7] << 8), 0, 65535, true);
        s.RX = Map.Stick(b[8] | (b[9] << 8), 0, 65535, false);
        s.RY = Map.Stick(b[10] | (b[11] << 8), 0, 65535, true);
        s.RT = b[12];
        s.LT = b[13];
        return true;
    }
}

static class Map
{
    public static short Stick(int v, int min, int max, bool invert)
    {
        if (max <= min) return 0;
        double c = (v - min) / (double)(max - min) * 2.0 - 1.0; // -1..1
        if (Math.Abs(c) <= 1.0 / (max - min)) c = 0;          // snap the off-by-one centre
        if (invert) c = -c;                                    // HID: down = +, XInput: up = +
        return (short)Math.Clamp((int)Math.Round(c * 32767.0), short.MinValue, short.MaxValue);
    }

    public static byte Trigger(int v, int min, int max)
    {
        if (max <= min) return 0;
        return (byte)Math.Clamp((int)Math.Round((v - min) * 255.0 / (max - min)), 0, 255);
    }

    /// <summary>Returns 0..7 (up, up-right, right, ... up-left) or -1 when centred.</summary>
    public static int Hat(int v, int min, int max)
    {
        if (v < min || v > max) return -1; // null state = centred
        int positions = max - min + 1;
        int idx = v - min;
        return positions switch
        {
            8 => idx,
            4 => idx * 2,
            _ => -1,
        };
    }
}

sealed class Options
{
    public int? Pid;
    public bool Nintendo, Monitor, List, ConsoleOnly, StartInTray, Dump;
    public int AfterPid;
    public int DumpSeconds = 20;
    public string? RumbleHex; public int RumbleMs;

    public static Options? Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--nintendo": o.Nintendo = true; break;
                case "--monitor": o.Monitor = true; break;
                case "--list": o.List = true; break;
                case "--console": o.ConsoleOnly = true; break;
                case "--tray": o.StartInTray = true; break;
                case "--after" when i + 1 < args.Length && int.TryParse(args[i + 1], out int pid):
                    o.AfterPid = pid; i++; break;
                case "--rumble-test" when i + 2 < args.Length:
                    o.RumbleHex = args[++i]; o.RumbleMs = int.Parse(args[++i]); break;
                case "--dump": o.Dump = true;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int secs)) { o.DumpSeconds = secs; i++; }
                    break;
                case "--pid" when i + 1 < args.Length:
                    o.Pid = Convert.ToInt32(args[++i].Replace("0x", ""), 16); break;
                case "-h": case "--help": case "/?":
                    PrintHelp(); return null;
                default:
                    Console.WriteLine($"Unknown option: {args[i]}"); PrintHelp(); return null;
            }
        }
        return o;
    }

    static void PrintHelp() => Console.WriteLine("""
        Usage: SN30ProXInput.exe [options]
          (no options) Run in the system tray and open the live controller view
          --tray       Start in the tray without opening the view (e.g. for startup)
          --console    Run in a console window instead of the tray (Ctrl+C to stop)
          --nintendo   Swap A<->B and X<->Y (use if the face buttons feel backwards)
          --monitor    Also print live controller input in the console
          --list       List connected HID game controllers and exit
          --pid XXXX   Use a specific 8BitDo product ID (hex), e.g. --pid 2101
        """);
}

/// <summary>The virtual Xbox 360 controller, which can be plugged in / unplugged at runtime.</summary>
sealed class VirtualPad
{
    readonly ViGEmClient? _client;
    readonly object _lock = new();
    IXbox360Controller? _pad;
    public int Player { get; }

    public VirtualPad(ViGEmClient? client, int player = 1) { _client = client; Player = player; }

    public void Plug()
    {
        lock (_lock)
        {
            if (_client == null || _pad != null) return;
            var p = _client.CreateXbox360Controller();
            p.AutoSubmitReport = false;
            p.Connect();
            _pad = p;
            if (Player == 1) Live.VirtualPad = true;
            Console.WriteLine($"Virtual Xbox 360 controller {Player} plugged in.");
            Log.Info($"Virtual Xbox controller {Player} plugged in");
        }
    }

    public void Unplug()
    {
        lock (_lock)
        {
            if (_pad == null) return;
            try { _pad.Disconnect(); } catch { }
            _pad = null;
            if (Player == 1) Live.VirtualPad = false;
            Console.WriteLine($"Virtual Xbox 360 controller {Player} unplugged.");
            Log.Info($"Virtual Xbox controller {Player} unplugged");
        }
    }

    public void Send(XboxState x)
    {
        lock (_lock)
        {
            if (_pad == null) return;
            Program.Apply(x, _pad);
            _pad.SubmitReport(); // one report per controller update
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            if (_pad == null) return;
            _pad.ResetReport();
            _pad.SubmitReport();
        }
    }
}

sealed class Source : IDisposable
{
    public required HidDevice Device;
    public required HidStream Stream;
    public required IDecoder Decoder;
    public void Dispose() => Stream.Dispose();
}

static class Program
{
    const string InstanceName = @"Local\SN30ProXInput.Instance";
    const string ShowEventName = @"Local\SN30ProXInput.ShowViewer";

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int processId);
    [DllImport("kernel32.dll")] static extern bool AllocConsole();

    /// <summary>Version from the project file (&lt;Version&gt;), e.g. "2.4" or "2.4.1".</summary>
    internal static string AppVersion
    {
        get
        {
            var v = typeof(Program).Assembly.GetName().Version ?? new Version(0, 0);
            return v.Build > 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : $"{v.Major}.{v.Minor}";
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // This is a windowed app (no console by default). Console-style options get a console:
        // the terminal they were run from, or a new console window for --console / --monitor.
        var consoleArgs = args.Where((a, i) => a.ToLowerInvariant() is not ("--tray" or "--nintendo" or "--after")
                                               && !(i > 0 && args[i - 1].Equals("--after", StringComparison.OrdinalIgnoreCase)));
        if (consoleArgs.Any())
        {
            if (!AttachConsole(-1) && args.Any(a => a.ToLowerInvariant() is "--console" or "--monitor"))
                AllocConsole();
        }

        var opt = Options.Parse(args);
        if (opt == null) return 1;

        Console.WriteLine($"SN30ProXInput {AppVersion} - 8BitDo (Android mode) -> virtual Xbox 360 controller");
        Console.WriteLine("Inspired by SN30pro-Xcloud_Windows by Volanaro.\n");

        if (opt.List) { ListDevices(); return 0; }
        if (opt.Dump) { Diagnostics.Dump(opt.DumpSeconds); return 0; }
        if (opt.RumbleHex != null) { Diagnostics.RumbleTest(opt.RumbleHex, opt.RumbleMs); return 0; }

        // Restarted after installing drivers: wait for the previous copy to finish exiting.
        if (opt.AfterPid > 0)
        {
            try { using var prev = Process.GetProcessById(opt.AfterPid); prev.WaitForExit(15000); } catch { }
        }

        // Only one copy may run (two would create two virtual controllers).
        // A second launch just asks the running copy to show its window.
        using var instance = new Mutex(true, InstanceName, out bool firstInstance);
        if (!firstInstance)
        {
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            Console.WriteLine("SN30ProXInput is already running (see the tray icon).");
            return 0;
        }
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        ProfileResolver.Switched += p => Console.WriteLine($"Profile: {p.Name}{(p.Turbo.Count > 0 ? " (turbo " + string.Join(",", p.Turbo) + ")" : "")}");
        ProfileResolver.Start(cts.Token);   // per-game profiles follow the window in front

        bool gui = !opt.ConsoleOnly;
        if (gui)
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }

        // Self-repair after the folder was moved: HidHide allow-list and the startup shortcut.
        if (HidHideHelper.EnsureAppAllowed() is string fixedMsg) { Live.Notices.Enqueue(fixedMsg); Console.WriteLine(fixedMsg); }
        Settings.RepairStartupShortcut();

        ViGEmClient? client = null;
        try
        {
            client = new ViGEmClient();
            Live.VigemAvailable = true;
        }
        catch (VigemBusNotFoundException)
        {
            Console.WriteLine("ERROR: ViGEmBus driver is not installed.");
            Console.WriteLine("Install it from https://github.com/nefarius/ViGEmBus/releases and run this again.");
            if (!gui && !opt.Monitor)
            {
                Pause();
                return 2;
            }
            Console.WriteLine("\nRunning in view-only mode: showing controller input, no virtual Xbox controller.\n");
        }

        // First run on a new PC: offer to install the drivers (once - the tray menu can do it later).
        if (gui && DriverSetup.Missing().Count > 0 && !Settings.Current.DriverPromptDeclined)
        {
            if (DriverSetup.OfferInstall(null, firstRun: true))
            {
                client?.Dispose();
                DriverSetup.RestartApp(opt.StartInTray);
                return 0;
            }
            if (DriverSetup.Missing().Count > 0) Settings.Update(s => s.DriverPromptDeclined = true);
        }

        Log.Info($"SN30ProXInput started from {Environment.ProcessPath} (ViGEmBus {(client != null ? "ok" : "missing")})");
        var pads = new[] { new VirtualPad(client, 1), new VirtualPad(client, 2) };
        var pad = pads[0];
        try
        {
            // Unless the user wants it removed while the 8BitDo is off, plug player 1 in right away.
            if (!Settings.Current.HideVirtualPadWhenOff) pad.Plug();

            if (gui)
            {
                // Controller loop on a background thread, window on this (STA) thread.
                var worker = new Thread(() => Run(pads, opt, cts.Token)) { IsBackground = true, Name = "controller" };
                worker.Start();

                using (var tray = new TrayContext(cts, opt.StartInTray, pad))
                {
                    var showWaiter = new Thread(() =>
                    {
                        while (WaitHandle.WaitAny(new[] { showEvent, cts.Token.WaitHandle }) == 0)
                            tray.ShowViewer();
                    }) { IsBackground = true, Name = "show-signal" };
                    showWaiter.Start();

                    Application.Run(tray); // returns when "Exit" is chosen in the tray menu
                }

                cts.Cancel();
                worker.Join(2000);
            }
            else
            {
                Run(pads, opt, cts.Token);
            }
        }
        finally
        {
            foreach (var p in pads) p.Unplug();
            client?.Dispose();
            Log.Info("SN30ProXInput stopped");
        }

        Console.WriteLine("\nStopped.");
        return 0;
    }

    /// <summary>
    /// Finds controllers and runs one session per controller (up to two: player 1 and player 2),
    /// each on its own thread with its own virtual Xbox controller.
    /// </summary>
    static void Run(VirtualPad[] pads, Options opt, CancellationToken ct)
    {
        var sessions = new ControllerSession?[pads.Length];
        bool announcedWaiting = false;

        while (!ct.IsCancellationRequested)
        {
            for (int i = 0; i < sessions.Length; i++)
                if (sessions[i] is { Finished: true }) sessions[i] = null;

            int free = Array.FindIndex(sessions, s => s == null);
            if (free >= 0)
            {
                var inUse = sessions.Where(s => s != null).Select(s => s!.DevicePath).ToHashSet();
                var src = FindController(opt, inUse, out string? problem);
                if (src != null)
                {
                    announcedWaiting = false;
                    var session = new ControllerSession(src, pads[free], free + 1, opt);
                    sessions[free] = session;
                    session.Start(ct);
                }
                else if (sessions[0] == null && sessions[1] == null)
                {
                    Live.Status = problem ?? "Waiting for the 8BitDo controller (turn it on in Android mode)...";
                    if (!announcedWaiting)
                    {
                        Console.WriteLine(problem ?? "Waiting for the 8BitDo controller... (turn it on in Android mode)");
                        Console.WriteLine("  If HidHide is enabled, this .exe must be in HidHide's Applications list.");
                        announcedWaiting = true;
                    }
                }
            }

            Live.Connected = sessions[0] != null;
            Live.Player2Connected = sessions[1] != null;
            ct.WaitHandle.WaitOne(1000);
        }

        foreach (var s in sessions) s?.Join(2000);
    }

    /// <summary>One connected controller: reads it and drives its virtual Xbox controller.</summary>
    sealed class ControllerSession
    {
        readonly Source _src;
        readonly VirtualPad _pad;
        readonly int _player;
        readonly Options _opt;
        Thread? _thread;
        DateTime _lastInput = DateTime.MinValue;
        public volatile bool Finished;
        public string DevicePath => _src.Device.DevicePath;

        public ControllerSession(Source src, VirtualPad pad, int player, Options opt)
        {
            _src = src; _pad = pad; _player = player; _opt = opt;
        }

        public void Start(CancellationToken ct)
        {
            _thread = new Thread(() => RunSession(ct)) { IsBackground = true, Name = $"controller-{_player}" };
            _thread.Start();
        }

        public void Join(int ms) => _thread?.Join(ms);

        void RunSession(CancellationToken ct)
        {
            string name = NameOf(_src.Device).Trim();
            try
            {
                _pad.Plug();
                if (HidHideHelper.EnsureDeviceHidden(_src.Device) is string hideMsg) { Live.Notices.Enqueue(hideMsg); Log.Info(hideMsg); }
                if (_player == 1)
                {
                    Live.Connected = true;
                    Live.Status = $"Connected: {name}";
                }
                if (Settings.Current.ConnectionNotifications)
                    Live.Notices.Enqueue(_player == 1 ? "8BitDo connected - Xbox controller ready." : "Second 8BitDo connected as player 2.");
                Console.WriteLine($"Player {_player} connected: {name} [{_src.Device.VendorID:X4}:{_src.Device.ProductID:X4}] using {_src.Decoder.Description}");
                Log.Info($"Player {_player} connected: {name} [{_src.Device.VendorID:X4}:{_src.Device.ProductID:X4}] via {_src.Decoder.Description}");
                if (_opt.Monitor && _src.Decoder is DescriptorDecoder dd)
                    Console.WriteLine("Controller reports these inputs:" + Environment.NewLine + dd.Summary);
                _ = Task.Run(PowerCheck.CheckOnConnect);   // warn if Windows may put the Bluetooth link to sleep

                Pump(ct);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException)
            {
                // controller went to sleep / disconnected
            }
            catch (Exception e)
            {
                Log.Error($"Player {_player} session stopped unexpectedly", e);
            }
            finally
            {
                _src.Dispose();
                _pad.Reset();
                if (_player == 1) { Live.Current = null; Live.Connected = false; Live.Stats = ""; }
                if (!ct.IsCancellationRequested)
                {
                    if (_player != 1 || Settings.Current.HideVirtualPadWhenOff) _pad.Unplug();
                    if (Settings.Current.ConnectionNotifications)
                        Live.Notices.Enqueue(_player == 1 ? "8BitDo disconnected - it will reconnect automatically." : "Player 2's 8BitDo disconnected.");
                    Console.WriteLine($"\nPlayer {_player} disconnected - will reconnect automatically.");
                    string silent = _lastInput == DateTime.MinValue ? "no input received" : $"last input {(DateTime.Now - _lastInput).TotalSeconds:0} s before";
                    Log.Info($"Player {_player} disconnected ({silent})");
                }
                Finished = true;
            }
        }

        /// <summary>
        /// Processing chain for every update:
        ///   decode -> layout, sticks, deadzones -> shortcuts (P1) -> remap -> macros (P1)
        ///   -> turbo -> desktop mode (P1) -> virtual Xbox controller (+ keyboard keys for remaps)
        /// While something time-based is running (turbo, a View tap, macro playback, desktop mouse
        /// movement) the loop wakes up on time even if the controller sends nothing.
        /// </summary>
        void Pump(CancellationToken ct)
        {
            var src = _src;
            var state = new PadState();
            var buf = new byte[Math.Max(src.Device.GetMaxInputReportLength(), 64)];
            var lastPrint = DateTime.MinValue;
            var turbo = new TurboEngine();
            var shortcuts = new ShortcutEngine();
            var desktop = new DesktopMode();
            var keys = new KeyRelay();
            var stats = new LinkStats();
            var clock = Stopwatch.StartNew();
            var fired = new List<ShortcutAction>();
            var keysDown = new HashSet<Keys>();
            bool haveState = false, wasTimed = false;
            int wake = 0;
            long lastStats = 0;
            bool p1 = _player == 1;

            try
            {
                while (!ct.IsCancellationRequested)
                {
                    src.Stream.ReadTimeout = wake > 0 ? wake : 500;
                    bool fresh;
                    int n = 0;
                    try { n = src.Stream.Read(buf, 0, buf.Length); fresh = true; }
                    catch (TimeoutException) { fresh = false; }

                    if (fresh)
                    {
                        if (n <= 0 || !src.Decoder.Decode(buf, n, state)) continue;
                        haveState = true;
                        stats.OnReport(Stopwatch.GetTimestamp());
                        _lastInput = DateTime.Now;
                    }
                    else if (!haveState || (wake == 0 && !wasTimed)) continue; // nothing changed, nothing timed

                    long now = clock.ElapsedMilliseconds;
                    var profile = ProfileResolver.Active;
                    int w, nextWake = 0;
                    void Wake(int ms) { if (ms > 0) nextWake = nextWake == 0 ? ms : Math.Min(nextWake, ms); }

                    var x = XboxState.From(state, profile, _opt.Nintendo);

                    if (p1)
                    {
                        fired.Clear();
                        x = shortcuts.Process(x, now, fired, out w); Wake(w);
                        foreach (var a in fired) ShortcutRunner.Run(a);
                    }

                    keysDown.Clear();
                    x = Remapper.Apply(x, profile, keysDown);

                    if (p1) { x = MacroEngine.Instance.Process(x, now, out w); Wake(w); }

                    if (!Live.TurboPaused) { x = turbo.Apply(x, profile, now, out w); Wake(w); }

                    var shown = x;
                    if (p1 && DesktopMode.Active) keysDown.Clear();      // no keyboard remaps while driving the desktop
                    if (p1) { x = desktop.Process(x, now, out w); Wake(w); }

                    keys.Update(keysDown);
                    if (p1)
                    {
                        Live.Current = shown;
                        if (now - lastStats > 500) { Live.Stats = stats.Describe(); lastStats = now; }
                    }
                    _pad.Send(x);

                    wake = nextWake;
                    wasTimed = wake > 0;

                    if (fresh && _opt.Monitor && p1 && (DateTime.UtcNow - lastPrint).TotalMilliseconds > 50)
                    {
                        lastPrint = DateTime.UtcNow;
                        PrintMonitor(state, buf, n);
                    }
                }
            }
            finally
            {
                keys.ReleaseAll();
                if (p1) desktop.Process(new XboxState(), clock.ElapsedMilliseconds, out _); // release held mouse buttons if active
            }
        }
    }

    internal static void Apply(XboxState x, IXbox360Controller pad)
    {
        pad.SetButtonState(Xbox360Button.A, x.A);
        pad.SetButtonState(Xbox360Button.B, x.B);
        pad.SetButtonState(Xbox360Button.X, x.X);
        pad.SetButtonState(Xbox360Button.Y, x.Y);
        pad.SetButtonState(Xbox360Button.LeftShoulder, x.LB);
        pad.SetButtonState(Xbox360Button.RightShoulder, x.RB);
        pad.SetButtonState(Xbox360Button.Back, x.Back);
        pad.SetButtonState(Xbox360Button.Start, x.Start);
        pad.SetButtonState(Xbox360Button.Guide, x.Guide);
        pad.SetButtonState(Xbox360Button.LeftThumb, x.LS);
        pad.SetButtonState(Xbox360Button.RightThumb, x.RS);
        pad.SetButtonState(Xbox360Button.Up, x.Up);
        pad.SetButtonState(Xbox360Button.Right, x.Right);
        pad.SetButtonState(Xbox360Button.Down, x.Down);
        pad.SetButtonState(Xbox360Button.Left, x.Left);

        pad.SetAxisValue(Xbox360Axis.LeftThumbX, x.LX);
        pad.SetAxisValue(Xbox360Axis.LeftThumbY, x.LY);
        pad.SetAxisValue(Xbox360Axis.RightThumbX, x.RX);
        pad.SetAxisValue(Xbox360Axis.RightThumbY, x.RY);
        pad.SetSliderValue(Xbox360Slider.LeftTrigger, x.LT);
        pad.SetSliderValue(Xbox360Slider.RightTrigger, x.RT);
    }

    static Source? FindController(Options opt, HashSet<string> inUse, out string? problem)
    {
        problem = null;
        IEnumerable<HidDevice> devices;
        try { devices = DeviceList.Local.GetHidDevices(Hid.Vendor8BitDo).ToList(); }
        catch { return null; }

        if (opt.Pid is int pid) devices = devices.Where(d => d.ProductID == pid);

        foreach (var dev in devices)
        {
            if (inUse.Contains(dev.DevicePath)) continue;   // already driving this one
            IDecoder? decoder = DescriptorDecoder.TryCreate(dev);
            if (decoder == null && dev.ProductID == 0x2101) decoder = new FixedLayoutDecoder();
            if (decoder == null) continue; // not a gamepad interface (e.g. keyboard mode collection)

            if (dev.TryOpen(out HidStream stream))
                return new Source { Device = dev, Stream = stream, Decoder = decoder };

            problem = $"Found {NameOf(dev)} but couldn't open it - is another program using it?";
        }
        return null;
    }

    static void ListDevices()
    {
        Console.WriteLine("HID game controllers:");
        foreach (var dev in DeviceList.Local.GetHidDevices())
        {
            bool pad = false;
            try
            {
                pad = dev.GetReportDescriptor().DeviceItems.Any(i => i.Usages.GetAllValues()
                    .Any(u => u == Hid.GenericDesktopGamepad || u == Hid.GenericDesktopJoystick));
            }
            catch { }
            if (pad || dev.VendorID == Hid.Vendor8BitDo)
                Console.WriteLine($"  {dev.VendorID:X4}:{dev.ProductID:X4}  {NameOf(dev)}");
        }
    }

    static void PrintMonitor(PadState s, byte[] buf, int n)
    {
        var pressed = Enumerable.Range(1, 32).Where(s.Btn).Select(i => i.ToString());
        string hat = s.Hat < 0 ? "-" : new[] { "U", "UR", "R", "DR", "D", "DL", "L", "UL" }[s.Hat];
        string line = $"L({s.LX,6},{s.LY,6}) R({s.RX,6},{s.RY,6}) LT {s.LT,3} RT {s.RT,3} Dpad {hat,-2} Btn [{string.Join(",", pressed)}]";
        string raw = Convert.ToHexString(buf, 0, Math.Min(n, 16));
        if (Console.IsOutputRedirected) Console.WriteLine($"{line} raw {raw}"); // logging to a file
        else Console.Write($"\r{line,-95} raw {raw}");
    }

    static string NameOf(HidDevice d)
    {
        try { return d.GetProductName(); } catch { return "HID device"; }
    }

    static void Pause()
    {
        if (!Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to close.");
            Console.ReadKey(true);
        }
    }
}
