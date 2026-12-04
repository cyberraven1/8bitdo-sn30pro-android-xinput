# SN30ProXInput 2.2

Makes an 8BitDo SN30 Pro for Android (the Xbox Cloud Gaming edition) show up in Windows as an
Xbox 360 (XInput) controller, for Xbox Cloud Gaming, Game Pass and anything else that only supports Xbox pads.
Rebuilt from SN30pro-Xcloud_Windows v1.0.1 by Volanaro, with these changes:

| Original | This version |
|---|---|
| D-pad diagonals ignored | 8-way D-pad, diagonals work |
| Hard-coded byte offsets, one product ID | Reads the controller's own HID descriptor; fixed layout kept as fallback |
| Exits if the controller isn't connected / crashes if it sleeps | Waits for the controller and reconnects automatically |
| ~20 updates sent to Windows per button press | 1 update per controller report (lower latency/CPU) |
| Console window must stay open | Runs from the system tray, with no console window |
| No way to see inputs | Live controller view, drawn to scale from 8BitDo's own render |
| Could run twice (two virtual pads) | Single instance: launching again just opens the view |
| Virtual Xbox pad always plugged in | Unplugged automatically while the 8BitDo is off (optional) |
| No settings | Nintendo layout, stick/trigger deadzones, notifications, start with Windows |
| No turbo (the controller has none either) | Software turbo per button, adjustable speed |
| One setup for everything | Per-game profiles that switch automatically, including cloud games in a browser |
| HidHide set up by hand | Re-registers itself with HidHide after a move or re-pairing |

## Setup

Already done on this PC:
- **ViGEmBus** (virtual controller driver) installed
- **HidHide** installed and set up. It hides the real 8BitDo from games so they only see the Xbox pad.
- **Start with Windows** switched on

To set it up on another PC, install ViGEmBus (https://github.com/nefarius/ViGEmBus/releases) and
HidHide (https://github.com/nefarius/HidHide/releases), switch on HidHide's device hiding, then run the
exe once. The app adds itself and the controller to HidHide automatically.

## Use

Turn the controller on. The app runs in the tray by the clock (possibly under the ^ arrow).

- **Click** the tray icon to open the live controller view. Closing the view just hides it.
- **Right-click** the tray icon for:
  - **Controller settings & game profiles...:** opens the Settings window (see below)
  - **Active profile:** which profile is in use right now
  - **Unplug Xbox controller while 8BitDo is off:** so games don't see an idle pad
  - **Connect / disconnect notifications**
  - **Hide real 8BitDo from games (HidHide):** switch HidHide's hiding on/off. On means games only see the Xbox controller.
  - **Pause hiding while 8BitDo software is open** (off by default): a fallback that turns hiding off while
    8BitDo Ultimate Software or the Firmware Updater is running. You shouldn't need it (see below).
  - **Start with Windows**
  - **Exit:** stops the virtual controller

Settings are saved in `%APPDATA%\SN30ProXInput\settings.json`.

## Controller settings, turbo and game profiles

Right-click the tray icon → **Controller settings & game profiles...** Changes apply instantly.

Each profile has:
- **Nintendo layout:** swap A/B and X/Y
- **Left / right stick deadzone:** ignore small stick movements (helps if a stick drifts)
- **Trigger deadzone:** ignore light trigger touches
- **Turbo:** tick any of A, B, X, Y, LB, RB, LT, RT. While you hold that button, the game receives
  rapid repeated presses at the chosen speed (2-30 presses per second). The controller itself has
  no turbo; this is done by the app. The viewer marks turbo buttons with an orange **T**.

**Default** is used whenever no game profile matches. To add a game profile:
1. Start the game. For Xbox Cloud Gaming, open the game's page in the browser.
2. Click **Add game...** and pick its window.
3. Adjust that profile's settings.

The profile switches on automatically whenever that game's window is in front, and back to Default
when it isn't. While this app's own windows are in front, the profile doesn't change, so you can watch
the viewer while tuning.

- **Program:** the game's program name without ".exe". **Browse...** picks it from the .exe file.
- **Window title contains:** optional. Needed for cloud games, which all run in the browser
  (for example program `msedge` with title `Forza`). Adding a browser window fills this in automatically.
- A notification shows when a game profile switches on or off. You can turn this off at the bottom of the window.

## Using it with 8BitDo Ultimate Software

This model works with **8BitDo Ultimate Software (V1, Windows)**. It only works over a USB cable, not Bluetooth.
It lets you remap
buttons and adjust stick and trigger sensitivity. Your changes are saved on the controller as a custom profile:
- **♥ (profile button):** switches the custom profile on/off (the profile LED lights when it's on)
- **★ (star button):** temporary button swap. Hold the two buttons you want to swap, then press ★.
  It resets when the controller turns off. D-pad, View, Menu, LT, RT and the Xbox button can't be swapped.

Both work inside the controller, so this app automatically passes through whatever they change.
The **8BitDo Firmware Updater** updates the controller's firmware. Firmware v2.02 reduced Bluetooth input lag.
Neither tool needs any HidHide changes. HidHide only hides the controller's Bluetooth connection, never the USB
one, so both tools can find the controller when it's plugged in while hiding stays on. If one ever says no
controller was found, switch on "Pause hiding while 8BitDo software is open" in the tray menu.

## What this controller can't do over Bluetooth on Windows

These were tested on your controller and confirmed:
- **Rumble:** this model has no vibration motors. 8BitDo's spec sheet doesn't list rumble, and it ignored every rumble command sent to it.
- **★ and ♥ buttons:** they're handled inside the controller and send nothing to the PC, so they can't be mapped.
- **Battery level:** the controller doesn't report it to Windows.

## Command-line options

- `--tray`: start hidden in the tray (used by the startup shortcut)
- `--nintendo`: force the Nintendo layout for this run
- `--console`: run in a console window instead of the tray
- `--monitor`: print live input to the console
- `--list`: list connected game controllers
- `--dump [seconds]`: print the controller's HID reports and log raw input (diagnostics)
- `--pid XXXX`: pick a specific 8BitDo product ID

## Notes

- Needs the .NET 8 Desktop runtime (installed on this PC).
- The Xbox button maps to Guide, which may open the Windows Game Bar. You can turn that off in Settings → Gaming → Game Bar.
- Source code: `SN30ProXInput\`. Rebuild with `dotnet publish SN30ProXInput -c Release -o dist`. Build files go to
  `%LOCALAPPDATA%\SN30ProXInput-build`, outside OneDrive. Only the finished app in `dist\` is synced.
