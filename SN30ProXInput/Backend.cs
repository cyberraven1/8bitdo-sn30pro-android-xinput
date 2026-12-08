using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace SN30ProXInput;

/// <summary>
/// A driver that can create virtual Xbox controllers. The rest of the app only talks to this
/// interface, so a different driver can replace ViGEmBus by adding one class and changing
/// <see cref="PadBackends.Create"/>.
/// </summary>
interface IPadBackend : IDisposable
{
    string Name { get; }
    /// <summary>Plug in a new virtual controller.</summary>
    IPadDevice Plug();
}

/// <summary>One plugged-in virtual controller. Disposing it unplugs it.</summary>
interface IPadDevice : IDisposable
{
    void Send(XboxState x);
    void Reset();
}

static class PadBackends
{
    /// <summary>Returns a working backend, or null with the reason it isn't available.</summary>
    public static IPadBackend? Create(out string? error) => ViGEmBackend.TryCreate(out error);
}

/// <summary>Virtual Xbox 360 controllers through the ViGEmBus driver.</summary>
sealed class ViGEmBackend : IPadBackend
{
    readonly ViGEmClient _client;
    ViGEmBackend(ViGEmClient client) => _client = client;

    public string Name => "ViGEmBus";

    public static ViGEmBackend? TryCreate(out string? error)
    {
        error = null;
        try { return new ViGEmBackend(new ViGEmClient()); }
        catch (VigemBusNotFoundException) { error = "not installed"; }
        catch (Exception e) { error = $"{e.GetType().Name}: {e.Message}"; }
        return null;
    }

    public IPadDevice Plug()
    {
        var pad = _client.CreateXbox360Controller();
        pad.AutoSubmitReport = false;
        pad.Connect();
        return new Device(pad);
    }

    public void Dispose() => _client.Dispose();

    sealed class Device : IPadDevice
    {
        readonly IXbox360Controller _pad;
        public Device(IXbox360Controller pad) => _pad = pad;

        public void Send(XboxState x)
        {
            var pad = _pad;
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
            pad.SubmitReport(); // one report per controller update
        }

        public void Reset()
        {
            _pad.ResetReport();
            _pad.SubmitReport();
        }

        public void Dispose()
        {
            try { _pad.Disconnect(); } catch { }
        }
    }
}

/// <summary>A virtual Xbox controller slot (player 1 or 2) that can be plugged in / unplugged at runtime.</summary>
sealed class VirtualPad
{
    readonly IPadBackend? _backend;
    readonly object _lock = new();
    IPadDevice? _device;
    public int Player { get; }

    public VirtualPad(IPadBackend? backend, int player = 1) { _backend = backend; Player = player; }

    public void Plug()
    {
        lock (_lock)
        {
            if (_backend == null || _device != null) return;
            try
            {
                _device = _backend.Plug();
            }
            catch (Exception e)
            {
                Log.Error($"Couldn't plug in virtual Xbox controller {Player}", e);
                return;
            }
            if (Player == 1) Live.VirtualPad = true;
            Console.WriteLine($"Virtual Xbox 360 controller {Player} plugged in.");
            Log.Info($"Virtual Xbox controller {Player} plugged in");
        }
    }

    public void Unplug()
    {
        lock (_lock)
        {
            if (_device == null) return;
            _device.Dispose();
            _device = null;
            if (Player == 1) Live.VirtualPad = false;
            Console.WriteLine($"Virtual Xbox 360 controller {Player} unplugged.");
            Log.Info($"Virtual Xbox controller {Player} unplugged");
        }
    }

    public void Send(XboxState x)
    {
        lock (_lock) _device?.Send(x);
    }

    public void Reset()
    {
        lock (_lock) _device?.Reset();
    }
}
