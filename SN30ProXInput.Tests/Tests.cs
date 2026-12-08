using System.Runtime.CompilerServices;
using Xunit;

namespace SN30ProXInput.Tests;

static class TestSetup
{
    /// <summary>Send settings and the log to a temp folder before anything reads them, so tests never touch real user data.</summary>
    [ModuleInitializer]
    public static void Init()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SN30ProXInput-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("SN30PROXINPUT_DATA_DIR", dir);
    }

    public static XboxState Pressed(params string[] buttons)
    {
        var x = new XboxState();
        foreach (var b in buttons) Buttons.Set(x, b, true);
        return x;
    }
}

public class DecodingTests
{
    // Raw reports captured from a real SN30 Pro for Android (firmware Android mode, report id 1).
    static byte[] Report(string hex) { var b = new byte[64]; Convert.FromHexString(hex).CopyTo(b, 0); return b; }

    [Fact]
    public void Idle_report_is_neutral()
    {
        var s = new PadState();
        Assert.True(new FixedLayoutDecoder().Decode(Report("01000008FF7FFF7FFF7FFF7F0000"), 64, s));
        Assert.Equal((0, 0, 0, 0), (s.LX, s.LY, s.RX, s.RY));
        Assert.Equal(-1, s.Hat);
        Assert.Equal((0, 0), (s.LT, s.RT));
        Assert.DoesNotContain(true, s.Buttons);
    }

    [Fact]
    public void Stick_report_matches_values_seen_on_the_real_controller()
    {
        var s = new PadState();
        new FixedLayoutDecoder().Decode(Report("01000008FF0BFFC2FFFFFF770000"), 64, s);
        Assert.Equal((-29696, -17151, 32767, 2048), (s.LX, s.LY, s.RX, s.RY));
    }

    [Fact]
    public void Buttons_triggers_and_dpad_map_to_xbox_layout()
    {
        var s = new PadState();
        // byte1: A(0x01) + RB(0x80); byte2: Start (0x08) + Home (0x10); hat 1 = up-right; RT=200, LT=10
        new FixedLayoutDecoder().Decode(Report("01811801FF7FFF7FFF7FFF7FC80A"), 64, s);
        var x = XboxState.From(s, nintendo: false);
        Assert.True(x.A && x.RB && x.Start && x.Guide);
        Assert.False(x.B || x.X || x.Y || x.LB || x.Back);
        Assert.True(x.Up && x.Right);
        Assert.False(x.Down || x.Left);
        Assert.Equal((10, 200), (x.LT, x.RT));
    }

    [Fact]
    public void Nintendo_layout_swaps_face_buttons()
    {
        var s = new PadState();
        s.Buttons[1] = true;    // A
        s.Buttons[4] = true;    // X
        var x = XboxState.From(s, nintendo: true);
        Assert.True(x.B && x.Y);
        Assert.False(x.A || x.X);
    }

    [Theory]
    [InlineData(0, true, false, false, false)]
    [InlineData(1, true, true, false, false)]
    [InlineData(3, false, true, true, false)]
    [InlineData(5, false, false, true, true)]
    [InlineData(7, true, false, false, true)]
    [InlineData(8, false, false, false, false)]
    [InlineData(15, false, false, false, false)]
    public void Dpad_has_eight_directions(int hat, bool up, bool right, bool down, bool left)
    {
        var s = new PadState { Hat = Map.Hat(hat, 0, 7) };
        var x = XboxState.From(s, false);
        Assert.Equal((up, right, down, left), (x.Up, x.Right, x.Down, x.Left));
    }

    [Fact]
    public void Axis_mapping_covers_the_full_range()
    {
        Assert.Equal(-32767, Map.Stick(0, 0, 65535, false));
        Assert.Equal(32767, Map.Stick(65535, 0, 65535, false));
        Assert.Equal(32767, Map.Stick(0, 0, 255, true));
        Assert.Equal(0, Map.Stick(128, 0, 255, false));      // off-by-one centre snaps to 0
        Assert.Equal(255, Map.Trigger(255, 0, 255));
        Assert.Equal(128, Map.Trigger(1, 0, 2));
    }
}

public class ShapingTests
{
    [Fact]
    public void Deadzone_removes_small_movement_and_keeps_full_reach()
    {
        Assert.Equal((0, 0), Shaping.Stick(3276, 0, 10));
        Assert.Equal((14564, 0), Shaping.Stick(16384, 0, 10));
        Assert.Equal((32767, 0), Shaping.Stick(32767, 0, 10));
        Assert.Equal((1000, 1000), Shaping.Stick(1000, 1000, 0));
    }

    [Theory]
    [InlineData(2.0, 100, 0, 2048, 8192)]       // precise centre
    [InlineData(1.0, 150, 0, 12288, 24576)]     // sensitivity
    [InlineData(1.0, 100, 20, 13107, 19661)]    // anti-deadzone
    public void Curves_sensitivity_and_anti_deadzone(double curve, int sens, int anti, int quarter, int half)
    {
        var shape = new StickShape { Curve = curve, Sensitivity = sens, AntiDeadzone = anti };
        Assert.Equal(quarter, Shaping.Stick(8192, 0, 0, shape).x);
        Assert.Equal(half, Shaping.Stick(16384, 0, 0, shape).x);
        Assert.Equal(32767, Shaping.Stick(32767, 0, 0, shape).x);
    }

    [Fact]
    public void Invert_flips_only_the_vertical_axis()
    {
        var r = Shaping.Stick(10000, 20000, 0, new StickShape { InvertY = true });
        Assert.Equal((10000, -20000), r);
    }

    [Fact]
    public void Trigger_deadzone()
    {
        Assert.Equal(0, Shaping.Trigger(25, 10));
        Assert.Equal(114, Shaping.Trigger(128, 10));
        Assert.Equal(255, Shaping.Trigger(255, 10));
        Assert.Equal(200, Shaping.Trigger(200, 0));
    }
}

public class TurboTests
{
    [Fact]
    public void Turbo_pulses_only_the_selected_buttons()
    {
        var p = new ControlProfile { Turbo = { "A", "RT" }, TurboRate = 10 };
        var held = TestSetup.Pressed("A", "B");
        held.RT = 200;
        var engine = new TurboEngine();

        var o = engine.Apply(held, p, 1000, out int wake);
        Assert.True(o.A && o.B); Assert.Equal(200, o.RT); Assert.Equal(50, wake);       // starts pressed
        o = engine.Apply(held, p, 1050, out wake);
        Assert.False(o.A); Assert.True(o.B); Assert.Equal(0, o.RT); Assert.Equal(50, wake);
        o = engine.Apply(held, p, 1100, out _);
        Assert.True(o.A); Assert.Equal(200, o.RT);
        Assert.True(held.A);                                                              // input not modified
    }

    [Fact]
    public void Turbo_stops_when_released_and_restarts_pressed()
    {
        var p = new ControlProfile { Turbo = { "A" }, TurboRate = 10 };
        var engine = new TurboEngine();
        engine.Apply(TestSetup.Pressed("A"), p, 0, out _);
        engine.Apply(new XboxState(), p, 30, out int wake);
        Assert.Equal(0, wake);
        Assert.True(engine.Apply(TestSetup.Pressed("A"), p, 70, out _).A);
    }
}

public class RemapTests
{
    [Fact]
    public void Button_key_and_analog_trigger_remaps()
    {
        var p = new ControlProfile { Remap = { ["A"] = "B", ["LB"] = "Key:Space", ["LT"] = "RT", ["Y"] = "None" } };
        var x = TestSetup.Pressed("A", "LB", "Y");
        x.LT = 150;
        var keys = new HashSet<Keys>();
        var o = Remapper.Apply(x, p, keys);

        Assert.False(o.A); Assert.True(o.B);
        Assert.False(o.LB); Assert.Contains(Keys.Space, keys);
        Assert.False(o.Y);
        Assert.Equal((0, 150), (o.LT, o.RT));
    }

    [Fact]
    public void No_remaps_returns_the_same_state()
    {
        var x = TestSetup.Pressed("A");
        Assert.Same(x, Remapper.Apply(x, new ControlProfile(), new HashSet<Keys>()));
    }
}

public class ProfileTests
{
    [Fact]
    public void Game_profiles_match_program_and_optional_title()
    {
        var p = new ControlProfile { Exe = "msedge", TitleContains = "Forza" };
        Assert.True(p.Matches("MSEdge", "Forza Horizon 5 | Xbox Cloud Gaming"));
        Assert.False(p.Matches("msedge", "YouTube"));
        Assert.False(p.Matches("chrome", "Forza Horizon 5"));
        Assert.False(new ControlProfile().Matches("msedge", "anything"));       // Default never matches
    }

    [Fact]
    public void Import_rejects_files_that_are_not_profiles()
    {
        Assert.ThrowsAny<Exception>(() => ProfileIO.Parse("not json"));
        Assert.ThrowsAny<Exception>(() => ProfileIO.Parse("[1,2,3]"));
        Assert.ThrowsAny<Exception>(() => ProfileIO.Parse("{\"foo\": 1}"));
    }

    [Fact]
    public void Import_clamps_and_filters_bad_values()
    {
        var p = ProfileIO.Parse("""
            { "Name": "  Test  ", "Exe": "game", "LeftStickDeadzone": 900, "TurboRate": 0,
              "Turbo": ["A", "Banana", "A"], "LeftStick": { "Curve": 99, "Sensitivity": 5 },
              "Remap": { "A": "B", "Nope": "A", "X": "Key:Space", "Y": "Key:NotAKey", "LB": "Explode" } }
            """);
        Assert.Equal("Test", p.Name);
        Assert.False(p.IsDefault);
        Assert.Equal(40, p.LeftStickDeadzone);
        Assert.Equal(2, p.TurboRate);
        Assert.Equal(new[] { "A" }, p.Turbo);
        Assert.Equal((1.0, 50), (p.LeftStick.Curve, p.LeftStick.Sensitivity));
        Assert.Equal(new[] { "A", "X" }, p.Remap.Keys.OrderBy(k => k));
    }

    [Fact]
    public void Exported_profile_round_trips()
    {
        var p = new ControlProfile { Name = "Racing", Exe = "forza", NintendoLayout = true, Turbo = { "RB" }, Remap = { ["A"] = "X" } };
        var back = ProfileIO.Parse(System.Text.Json.JsonSerializer.Serialize(p));
        Assert.Equal(("Racing", "forza", true), (back.Name, back.Exe, back.NintendoLayout));
        Assert.Equal(new[] { "RB" }, back.Turbo);
        Assert.Equal("X", back.Remap["A"]);
    }
}

public class UpdateCheckTests
{
    [Theory]
    [InlineData("v2.5.0", "2.4", true)]
    [InlineData("v2.4.1", "2.4", true)]
    [InlineData("v2.4.0", "2.4", false)]
    [InlineData("v2.4.0", "2.4.1", false)]
    [InlineData("v2.10.0", "2.9", true)]
    [InlineData("v3.0.0-beta", "2.9", true)]
    [InlineData("garbage", "2.4", false)]
    public void Compares_versions(string tag, string current, bool newer) =>
        Assert.Equal(newer, UpdateCheck.IsNewer(tag, current));
}

public class CalibrationTests
{
    static RawSticks At(double lx, double ly, double rx = 0, double ry = 0, byte lt = 0) =>
        new((short)(lx * 32767), (short)(ly * 32767), (short)(rx * 32767), (short)(ry * 32767), lt, 0);

    [Fact]
    public void Centred_sticks_with_full_reach_need_no_changes()
    {
        var m = new CalibrationMeter();
        m.AddRest(At(0, 0));
        for (int i = 0; i < 360; i += 5)
        {
            double a = i * Math.PI / 180;
            m.AddRotation(At(Math.Cos(a), Math.Sin(a), Math.Cos(a), Math.Sin(a)));
        }
        Assert.True(m.RotationComplete);
        Assert.Equal(new CalibrationResult(0, 0, 0, 100, 100), m.Result());
    }

    [Fact]
    public void Drift_sets_a_deadzone_and_short_reach_raises_sensitivity()
    {
        var m = new CalibrationMeter();
        m.AddRest(At(0.06, 0, 0, 0, lt: 13));         // left stick rests 6% off centre, a trigger reads 5%
        for (int i = 0; i < 360; i += 5)
        {
            double a = i * Math.PI / 180;
            m.AddRotation(At(Math.Cos(a), Math.Sin(a), 0.8 * Math.Cos(a), 0.8 * Math.Sin(a)));   // right stick only reaches 80%
        }
        var r = m.Result();
        Assert.Equal(8, r.LeftDeadzone);              // 6% + 2% margin
        Assert.Equal(0, r.RightDeadzone);
        Assert.Equal(8, r.TriggerDeadzone);           // 5.1% -> 6 + 2
        Assert.Equal(100, r.LeftSensitivity);
        Assert.Equal(126, r.RightSensitivity);        // 100 / 0.8 = 125, rounded up after 16-bit truncation
    }

    [Fact]
    public void Incomplete_rotation_does_not_guess_sensitivity()
    {
        var m = new CalibrationMeter();
        m.AddRotation(At(0.7, 0));
        Assert.False(m.RotationComplete);
        Assert.Equal(100, m.Result().LeftSensitivity);
    }
}

/// <summary>Tests that use the shared settings / shortcut / macro / desktop-mode state run one at a time.</summary>
[Collection("shared state")]
public class ShortcutTests
{
    static (XboxState o, List<ShortcutAction> fired, int wake) Step(ShortcutEngine e, long t, params string[] pressed)
    {
        var fired = new List<ShortcutAction>();
        var o = e.Process(TestSetup.Pressed(pressed), t, fired, out int wake);
        return (o, fired, wake);
    }

    [Fact]
    public void Quick_tap_of_View_is_passed_on_at_release()
    {
        var e = new ShortcutEngine();
        Assert.False(Step(e, 0, "Back").o.Back);              // held back while it might be a shortcut
        var up = Step(e, 100);
        Assert.True(up.o.Back); Assert.Equal(60, up.wake);    // tap sent, wake to release it
        Assert.False(Step(e, 170).o.Back);
    }

    [Fact]
    public void View_plus_button_fires_the_shortcut_and_hides_both_from_the_game()
    {
        var e = new ShortcutEngine();
        Step(e, 1000, "Back");
        var combo = Step(e, 1100, "Back", "RB");
        Assert.Equal(new[] { ShortcutAction.Screenshot }, combo.fired);
        Assert.False(combo.o.Back || combo.o.RB);
        Assert.Empty(Step(e, 1150, "Back", "RB").fired);      // no repeat while held
        var stillHeld = Step(e, 1200, "RB");
        Assert.False(stillHeld.o.Back || stillHeld.o.RB);     // RB stays hidden until released
        Assert.False(Step(e, 1300).o.Back);                    // and no View tap afterwards
    }

    [Fact]
    public void Holding_View_alone_passes_through_after_700ms()
    {
        var e = new ShortcutEngine();
        var down = Step(e, 2000, "Back");
        Assert.False(down.o.Back); Assert.Equal(700, down.wake);
        Assert.True(Step(e, 2710, "Back").o.Back);
        Assert.False(Step(e, 3000).o.Back);
    }

    [Fact]
    public void Other_buttons_are_untouched_without_the_modifier()
    {
        var e = new ShortcutEngine();
        var r = Step(e, 0, "A", "RB");
        Assert.True(r.o.A && r.o.RB);
        Assert.Empty(r.fired);
    }
}

[Collection("shared state")]
public class MacroTests
{
    [Fact]
    public void Records_and_replays_with_timing()
    {
        var m = MacroEngine.Instance;
        Settings.Update(s => s.MacroRecordSlot = 2);

        m.ToggleRecording();
        Assert.True(MacroEngine.Recording);
        m.Process(TestSetup.Pressed("A"), 5000, out _);
        m.Process(TestSetup.Pressed("A", "Up"), 5200, out _);
        m.Process(new XboxState(), 5500, out _);
        m.ToggleRecording();
        Assert.False(MacroEngine.Recording);
        Assert.NotEmpty(Settings.Current.Macros[1].Frames);

        m.Play(2);
        var live = TestSetup.Pressed("B");                    // live input is ignored during playback
        var f = m.Process(live, 9000, out int wake);
        Assert.True(f.A); Assert.False(f.B || f.Up); Assert.Equal(200, wake);
        f = m.Process(live, 9250, out _);
        Assert.True(f.A && f.Up);
        f = m.Process(live, 9520, out _);
        Assert.False(f.A || f.Up);
        m.Process(live, 9600, out _);                          // final "everything released" frame ends playback
        Assert.False(MacroEngine.Playing);
        Assert.True(m.Process(live, 9700, out _).B);           // live input again
    }

    [Fact]
    public void Empty_slot_does_not_play()
    {
        Settings.Update(s => s.Macros[2] = new Macro());
        MacroEngine.Instance.Play(3);
        Assert.False(MacroEngine.Playing);
    }
}

[Collection("shared state")]
public class DesktopModeTests
{
    [Fact]
    public void Automatic_mode_follows_context_and_manual_choice_lasts_until_the_program_changes()
    {
        Settings.Update(s => s.AutoDesktopMode = true);
        DesktopMode.SetContext(desktop: true, programChanged: true);
        Assert.True(DesktopMode.Active);
        DesktopMode.SetContext(desktop: false, programChanged: true);      // a game came to the front
        Assert.False(DesktopMode.Active);

        DesktopMode.Toggle();                                               // forced on in the game
        Assert.True(DesktopMode.Active);
        DesktopMode.SetContext(desktop: false, programChanged: false);
        Assert.True(DesktopMode.Active);
        DesktopMode.SetContext(desktop: false, programChanged: true);      // switched program: back to automatic
        Assert.False(DesktopMode.Active);
    }

    [Fact]
    public void Without_automatic_mode_only_the_manual_choice_counts()
    {
        Settings.Update(s => s.AutoDesktopMode = false);
        DesktopMode.Set(false);
        DesktopMode.SetContext(desktop: true, programChanged: true);
        Assert.False(DesktopMode.Active);
        DesktopMode.Toggle();
        Assert.True(DesktopMode.Active);
        DesktopMode.SetContext(desktop: false, programChanged: true);
        Assert.True(DesktopMode.Active);
        DesktopMode.Set(false);
    }
}
