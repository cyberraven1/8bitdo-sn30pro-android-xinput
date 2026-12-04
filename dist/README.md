# SN30ProXInput 2.3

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
| Fixed button layout | Remap any button (to a button, a key or nothing), stick curves/sensitivity/anti-deadzone |
| No shortcuts | View+button shortcuts: screenshot, clip, volume, desktop mode, turbo pause, macros |
| - | Desktop mode, macros, streaming overlay, two-controller support, connection stats, log |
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
  - **Streaming overlay (for OBS):** see below
  - **Desktop mode:** the controller drives the mouse (see below)
  - **Controller settings & game profiles...:** opens the Settings window (see below)
  - **Active profile:** which profile is in use right now
  - **Unplug Xbox controller while 8BitDo is off:** so games don't see an idle pad
  - **Connect / disconnect notifications**
  - **Hide real 8BitDo from games (HidHide):** switch HidHide's hiding on/off. On means games only see the Xbox controller.
  - **Pause hiding while 8BitDo software is open** (off by default): a fallback that turns hiding off while
    8BitDo Ultimate Software or the Firmware Updater is running. You shouldn't need it (see below).
  - **Start with Windows**
  - **Open troubleshooting log**
  - **Exit:** stops the virtual controller

Settings are saved in `%APPDATA%\SN30ProXInput\settings.json`.

## Controller settings, turbo and game profiles

Right-click the tray icon → **Controller settings & game profiles...** Changes apply instantly.

Each profile has three pages:
- **General**
  - **Nintendo layout:** swap A/B and X/Y
  - **Left / right stick deadzone:** ignore small stick movements (helps if a stick drifts)
  - **Trigger deadzone:** ignore light trigger touches
  - **Turbo:** tick any of A, B, X, Y, LB, RB, LT, RT. While you hold that button, the game receives
    rapid repeated presses at the chosen speed (2-30 presses per second). The controller itself has
    no turbo; this is done by the app. The viewer marks turbo buttons with an orange **T**.
- **Sticks** (per stick)
  - **Response curve:** "Smooth/Precise centre" gives finer aiming near the middle; "Fast start" reacts sooner
  - **Sensitivity:** above 100% reaches full speed before the stick is all the way out
  - **Anti-deadzone:** for games with a big built-in deadzone, so tiny movements still register
  - **Invert up/down**
  - **Swap sticks** and **D-pad moves the left stick** (for games without D-pad support)
- **Remap:** make any button act as another button, a keyboard key, or nothing. Unlike the controller's own
  swap (★), this works for every button, including the D-pad, View, Menu, triggers and the Xbox button.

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

## Shortcuts (hold View + press a button)

Hold **View** and press another button. The game doesn't see shortcut presses. A quick tap of View on its
own still reaches the game, slightly delayed (when you let go). Holding View on its own for 0.7 s passes it
through as a normal hold. You can pick a different shortcut button (or turn shortcuts off) and change every
binding in Settings → **Shortcuts**.

| View + | Does |
|---|---|
| RB | Screenshot (Game Bar) |
| LB | Save the last 30 s of gameplay (needs Game Bar background recording on) |
| D-pad Up / Down | Volume up / down |
| D-pad Right | Mute / unmute |
| Y | Desktop mode on/off |
| X | Pause / resume turbo |
| A | Show / hide the controller view |
| Menu | Start / stop recording a macro |
| B / L3 / R3 | Play macro 1 / 2 / 3 |

(Holding the Xbox button turns the controller off, which is why shortcuts use View.)

## Desktop mode

Turn on with **View+Y** (or from the tray menu) to drive Windows with the controller, e.g. to browse the
Xbox Cloud Gaming website. Games don't see the controller while it's on.

| Control | Does |
|---|---|
| Left stick | move the mouse (slow near the centre, fast at full tilt) |
| Right stick | scroll |
| A / B | left click (hold to drag) / right click |
| X / Y | Enter / Escape |
| D-pad | arrow keys |
| LB / RB | browser back / forward |
| LT / RT | Task View / switch to the last window |
| Menu | Start menu |
| L3 / R3 | middle click / on-screen keyboard |

Mouse and scroll speed are in Settings → **Desktop mode**.

## Macros

Record anything you do on the controller (buttons, sticks, triggers, with timing) and replay it:
1. Pick the slot to record into in Settings → **Macros** (default: Macro 1).
2. Press **View+Menu**, do the moves, then press **View+Menu** again to save.
3. Play it with **View+B** (macro 1), **View+L3** (macro 2) or **View+R3** (macro 3).

Live input is ignored while a macro plays. Macros can be up to 2 minutes long and are kept in the settings file.

## Streaming overlay

Tray menu → **Streaming overlay (for OBS)** shows a small always-on-top copy of the controller view.
Drag it to move it. Right-click it to change the size, the background (green or magenta for chroma key, or dark)
and always-on-top. In OBS, add a **Window Capture** of "SN30ProXInput overlay" and a **Chroma Key** filter.

## Two controllers

If a second 8BitDo (Android mode) connects, it becomes **player 2** with its own Xbox controller. Profiles,
remaps and turbo apply to both. Shortcuts, desktop mode and macros use player 1. The viewer shows
"PLAYER 2 CONNECTED".

## If the controller stops responding

If the controller stays "connected" but stops sending input, the usual cause is Windows power-saving putting
the Bluetooth radio (USB selective suspend) or the controller's Bluetooth link to sleep. On this PC
(MediaTek MT7921 radio) that power-saving has been switched off with `tools\fix-bluetooth-power.ps1`:
- "Allow the computer to turn off this device" is off for the Bluetooth radio, its USB hub and the 8BitDo link
- the radio's idle (selective) suspend is off

The original values are saved in `%LOCALAPPDATA%\SN30ProXInput\bluetooth-power-backup.json`, and
`tools\undo-bluetooth-power-fix.ps1` (run as administrator) puts them back. Re-pairing the controller creates a
new Bluetooth link with power-saving on again. The app notices this when the controller connects and suggests
tray menu → **Fix Bluetooth power settings...**, which re-runs the fix (one admin prompt).

## Connection stats and troubleshooting

The viewer shows how often the controller sends updates while you move it
(e.g. "updates every 7.5 ms (133/s)"). The controller only sends updates when something changes.
Tray menu → **Open troubleshooting log** opens `%LOCALAPPDATA%\SN30ProXInput\log.txt`, a record of
connections, profile switches, shortcuts, HidHide fixes and errors.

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
- Version history: the folder is a git repository, so `git log` lists every saved version. Each version can be
  rebuilt from source; the exe itself isn't stored in git.
