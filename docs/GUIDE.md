# SN30ProXInput - user guide

SN30ProXInput makes an **8BitDo SN30 Pro for Android** (the Xbox Cloud Gaming edition with the Xbox button) show up in
Windows as an **Xbox 360 (XInput) controller**, for Xbox Cloud Gaming, Game Pass and every game that only supports
Xbox controllers.

## Setup

1. **Pair the controller with Windows.** Turn it on with the Xbox button, then hold the **pair** button (top, left
   of the Xbox button) for 3 seconds until the status light blinks quickly. In Windows Settings → Bluetooth & devices →
   Add device → Bluetooth, pick **8BitDo SN30 Pro for Android**.
2. **Run `SN30ProXInput.exe`.** On first run it offers to install the two free drivers it needs, from their official
   packages (Windows asks for admin permission):
   - **ViGEmBus** creates the virtual Xbox controller that games see.
   - **HidHide** hides the real 8BitDo from games, so they don't get double input.

   The app then restarts. If the controller was already connected, turn it off and on once so HidHide can hide it.
3. **Optional:** right-click the tray icon → **Start with Windows**, and → **Fix Bluetooth power settings...**
   (see [If the controller stops responding](#if-the-controller-stops-responding)).

To install the drivers by hand instead: [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest) and
[HidHide](https://github.com/nefarius/HidHide/releases/latest). Then switch on HidHide's device hiding. The app adds
itself and the controller to HidHide automatically.

## Use

Turn the controller on. The app runs in the tray by the clock (possibly under the ^ arrow).

- **Click** the tray icon to open the live controller view. Closing the view just hides it.
- **Right-click** the tray icon for:
  - **Streaming overlay (for OBS)**
  - **Desktop mode:** the controller drives the mouse
  - **Controller settings & game profiles...:** opens the Settings window
  - **Active profile:** which profile is in use right now
  - **Unplug Xbox controller while 8BitDo is off:** so games don't see an idle pad
  - **Connect / disconnect notifications**
  - **Hide real 8BitDo from games (HidHide):** switch HidHide's hiding on/off
  - **Pause hiding while 8BitDo software is open** (off by default): a fallback for 8BitDo's own tools
  - **Start with Windows**
  - **Fix Bluetooth power settings...**
  - **Install / check drivers (ViGEmBus, HidHide)...**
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
  - **Turbo:** tick any of A, B, X, Y, LB, RB, LT, RT. While you hold that button, the game receives rapid repeated
    presses at the chosen speed (2-30 per second). The controller has no turbo itself; the app does it. The viewer
    marks turbo buttons with an orange **T**.
- **Sticks** (per stick)
  - **Response curve:** "Smooth/Precise centre" gives finer aiming near the middle; "Fast start" reacts sooner
  - **Sensitivity:** above 100% reaches full speed before the stick is all the way out
  - **Anti-deadzone:** for games with a big built-in deadzone, so tiny movements still register
  - **Invert up/down**
  - **Swap sticks** and **D-pad moves the left stick** (for games without D-pad support)
- **Remap:** make any button act as another button, a keyboard key, or nothing. This works for every button,
  including the D-pad, View, Menu, triggers and the Xbox button.

**Default** is used whenever no game profile matches. To add a game profile:
1. Start the game. For Xbox Cloud Gaming, open the game's page in the browser.
2. Click **Add game...** and pick its window.
3. Adjust that profile's settings.

The profile switches on automatically whenever that game's window is in front, and back to Default when it isn't.
While the app's own windows are in front, the profile doesn't change, so you can watch the viewer while tuning.

- **Program:** the game's program name without ".exe". **Browse...** picks it from the .exe file.
- **Window title contains:** optional. Needed for cloud games, which all run in the browser (for example program
  `msedge` with title `Forza`). Adding a browser window fills this in automatically.

## Shortcuts (hold View + press a button)

Hold **View** and press another button. The game doesn't see shortcut presses. A quick tap of View on its own still
reaches the game, slightly delayed (when you let go). Holding View on its own for 0.7 s passes it through as a normal
hold. You can pick a different shortcut button (or turn shortcuts off) and change every binding in Settings →
**Shortcuts**.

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

Turn it on with **View+Y** (or from the tray menu) to drive Windows with the controller, e.g. to browse the Xbox Cloud
Gaming website. Games don't see the controller while it's on.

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

Tray menu → **Streaming overlay (for OBS)** shows a small always-on-top copy of the controller view. Drag it to move it.
Right-click it to change the size, the background (green or magenta for chroma key, or dark) and always-on-top.
In OBS, add a **Window Capture** of "SN30ProXInput overlay" and a **Chroma Key** filter.

## Two controllers

If a second 8BitDo (Android mode) connects, it becomes **player 2** with its own Xbox controller. Profiles, remaps and
turbo apply to both. Shortcuts, desktop mode and macros use player 1.

## If the controller stops responding

If the controller stays "connected" but stops sending input, the usual cause is Windows power-saving putting the
Bluetooth radio (USB selective suspend) or the controller's Bluetooth link to sleep. Tray menu → **Fix Bluetooth power
settings...** runs `tools\fix-bluetooth-power.ps1` (one admin prompt), which:
- turns off "Allow the computer to turn off this device" for the Bluetooth radio, its USB hub and the 8BitDo link
- turns off the radio's idle (selective) suspend
- restarts the radio (Bluetooth devices reconnect after a few seconds)

The original values are saved in `%LOCALAPPDATA%\SN30ProXInput\bluetooth-power-backup.json`, and
`tools\undo-bluetooth-power-fix.ps1` (run as administrator) puts them back. Re-pairing the controller creates a new
Bluetooth link with power-saving on again. The app notices this when the controller connects and suggests running the
fix again.

## Connection stats and troubleshooting

The viewer shows how often the controller sends updates while you move it (e.g. "updates every 7.5 ms (133/s)").
The controller only sends updates when something changes. Tray menu → **Open troubleshooting log** opens
`%LOCALAPPDATA%\SN30ProXInput\log.txt`, a record of connections, profile switches, shortcuts, HidHide fixes and errors.

## Using it with 8BitDo Ultimate Software

This model works with **8BitDo Ultimate Software (V1, Windows)** over a USB cable (not Bluetooth). It remaps buttons and
adjusts stick and trigger sensitivity, saved on the controller as a custom profile:
- **♥ (profile button):** switches the custom profile on/off (the profile LED lights when it's on)
- **★ (star button):** temporary button swap. Hold the two buttons you want to swap, then press ★. It resets when the
  controller turns off. D-pad, View, Menu, LT, RT and the Xbox button can't be swapped this way.

Both work inside the controller, so SN30ProXInput automatically passes through whatever they change. The
**8BitDo Firmware Updater** updates the firmware (v2.02 reduced Bluetooth input lag). Neither tool needs HidHide
changes: HidHide only hides the controller's Bluetooth connection, never the USB one.

## What this controller can't do over Bluetooth on Windows

Tested on an SN30 Pro for Android:
- **Rumble:** this model has no vibration motors (8BitDo's FAQ confirms it).
- **★ and ♥ buttons:** handled inside the controller; they send nothing to the PC, so they can't be mapped.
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

- The Xbox button maps to Guide, which may open the Windows Game Bar. You can turn that off in Settings → Gaming → Game Bar.
- ViGEmBus is no longer developed by its author but still works on Windows 10 and 11.
