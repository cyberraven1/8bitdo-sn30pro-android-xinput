# 8BitDo SN30 Pro for Android → Xbox controller on Windows

**SN30ProXInput** makes the **8BitDo SN30 Pro for Android** (the Xbox Cloud Gaming edition with the Xbox button)
work on Windows as an **Xbox 360 (XInput) controller** over Bluetooth, so it works with Xbox Cloud Gaming, Game Pass,
Steam and every game that only supports Xbox controllers.

On Windows, this controller normally shows up as a generic (DirectInput) gamepad that most games ignore.
SN30ProXInput reads it and drives a virtual Xbox controller instead. No adapter needed.

[![Build and test](https://github.com/cyberraven1/8bitdo-sn30pro-android-xinput/actions/workflows/build.yml/badge.svg)](https://github.com/cyberraven1/8bitdo-sn30pro-android-xinput/actions/workflows/build.yml)

![Live controller view](docs/screenshot.png)

## Features

- **Xbox controller for every game:** all buttons, 8-way D-pad, analog triggers, both sticks
- **Live controller view** drawn to scale, plus a **streaming overlay** for OBS
- **Per-game profiles** that switch automatically, including cloud games in a browser
- **Remapping** of any button (to another button, a keyboard key, or off), **stick curves**, sensitivity,
  deadzones, anti-deadzone
- **Turbo** on any button (the controller has none)
- **Shortcuts** (hold View + a button): screenshot, save a clip, volume, desktop mode, macros
- **Desktop mode:** use the controller as a mouse and keyboard
- **Macros:** record and replay button/stick sequences
- **Two controllers:** a second SN30 Pro for Android becomes player 2
- **Runs in the tray**, starts with Windows, reconnects automatically
- **Stick calibration** that measures drift and reach and sets the deadzones for you
- **Profile import/export**, daily **update check**
- **Automatic setup:** installs the two drivers it needs on first run; ViGEmBus ships with the app
- **Bluetooth power fix** for controllers that stop responding while still connected

## Download and install

1. From the [latest release](../../releases/latest), download either `SN30ProXInput-Setup.exe` (installer with a
   Start Menu entry and uninstaller) or `SN30ProXInput.zip` (portable: unzip it anywhere).
2. Pair the controller with Windows: turn it on, hold the **pair** button for 3 seconds, then Windows Settings →
   Bluetooth & devices → Add device → **8BitDo SN30 Pro for Android**.
3. Run SN30ProXInput. On first run it offers to install
   [ViGEmBus](https://github.com/nefarius/ViGEmBus) (virtual Xbox controller; its official installer is included) and
   [HidHide](https://github.com/nefarius/HidHide) (hides the real controller so games don't get double input).
   Windows asks for admin permission.

No .NET installation needed. Requires Windows 10 or 11 (64-bit).

See the **[user guide](docs/GUIDE.md)** for profiles, shortcuts, desktop mode, macros, the overlay and troubleshooting.

## Limitations

These are hardware limits of the SN30 Pro for Android, confirmed by testing and by 8BitDo's FAQ:
- No rumble (the controller has no vibration motors)
- The ★ and ♥ buttons are handled inside the controller and can't be mapped
- No battery level reporting

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
dotnet test SN30ProXInput.sln -c Release     # run the automated tests
dotnet publish SN30ProXInput -c Release -o dist
```

`tools\build-release.ps1` builds the release zips, and the installer if [Inno Setup 6](https://jrsoftware.org/isinfo.php)
is installed.
`tools\publish-release.ps1 -Version X.Y.Z` sets the version, builds both zips, tags the commit and publishes the
GitHub release in one step (add `-DryRun` to try it without publishing).

## Credits

- Inspired by [SN30pro-Xcloud_Windows](https://github.com/Volanaro/SN30pro-Xcloud_Windows) by Volanaro, which
  showed the controller could be bridged with ViGEm. This project is a separate implementation.
- [ViGEmBus](https://github.com/nefarius/ViGEmBus), [ViGEm.NET](https://github.com/ViGEm/ViGEm.NET) and
  [HidHide](https://github.com/nefarius/HidHide) by Benjamin Höglinger-Stelzer (Nefarius)
- [HidSharp](https://software.seekye.com/hidsharp) by James F. Bellinger

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Disclaimer

Not affiliated with or endorsed by 8BitDo or Microsoft. "8BitDo" and "Xbox" are trademarks of their respective
owners and are used only to describe compatibility.

## License

[MIT](LICENSE)
