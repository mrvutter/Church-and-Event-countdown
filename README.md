# Church & Event Countdown Timer

A countdown timer for churches and events. You run it from your own screen, and the timer shows on the projector or stage screen, in front of EasyWorship, Bible Show or anything else.

## Install or update (one file)

1. Get `ChurchCountdownTimer-Setup.exe`, either from the Releases page or by running `BuildAndDeploy.bat`.
2. Double-click it and choose **Yes** to install or update.
   - No administrator password is needed, and you don't need to install .NET separately.
   - It installs for the current Windows user, in `%LOCALAPPDATA%\Programs\Church Countdown Timer`.
   - It creates Desktop and Start menu shortcuts. The old version's "Church Countdown Timer" desktop shortcut is replaced.
   - It appears in **Settings → Apps** (and the older "Uninstall a program" list), so you can remove it there.
3. To update later, run a newer `ChurchCountdownTimer-Setup.exe`. Your settings are kept.

If you choose **No**, it runs once without installing, which is handy on a borrowed PC.

## How it works on a Sunday

- **Two windows.** The *operator window* stays on your own screen and shows a live preview. The *output* goes to the screen you pick under **Output screen**, which is the projector by default. Click **Identify** to flash each screen's number.
- **Stays in front.** The output keeps itself above EasyWorship's live output and other "always on top" programs. It checks four times a second, and also as soon as another program comes to the front. To let EasyWorship cover it, untick *Keep the timer in front*.
- **Doesn't get in the way.** The output never takes the keyboard, never appears in the taskbar or Alt+Tab, and mouse clicks pass straight through it.
- **Projector unplugged?** The timer comes off the screen instead of jumping onto your laptop, and goes back once the projector is reconnected.

### Shortcuts that work even while EasyWorship is the active window

| Keys | Action |
|---|---|
| Ctrl+Shift+F5 | Reset |
| Ctrl+Shift+F6 / F7 | Remove / add 1 minute |
| Ctrl+Shift+F8 | Add 5 minutes |
| Ctrl+Shift+F9 | Start / pause |
| Ctrl+Shift+F10 | Show / hide the timer on the output screen |
| Ctrl+Shift+F11 | Clear the message |

If another program on the PC already uses one of these, the timer uses a fallback for that action, for example Ctrl+Alt+PgUp. The operator window always lists the keys that actually work on that PC.
While the operator window is the active window, Space, ↑, ↓, →, R and H also work on their own.

## Features

- **Three timer modes:**
  - Count down
  - Count to a clock time ("Service begins in…" until 10:30)
  - Count up
- **Overtime:** after zero it keeps counting in red (+00:45) and blinks. This can be turned off.
- **Warnings:** the timer turns yellow and then red at the times you choose.
- **Message to the speaker:** type a message or pick a quick one ("Please wrap up"). It blinks for 5 seconds so it gets noticed.
- **Corner timer mode:** a small timer sits over the EasyWorship slides. You choose the corner, the size and how see-through it is.
- **Display options:** a title above the timer, a progress bar and the time of day.
- **Phone remote:** start, pause, add time and send messages from a phone on the church Wi-Fi, protected by a 4-digit code.
- **Stays reliable:**
  - The screen and PC are kept awake while the timer is showing.
  - Time is kept exactly, with no drift over a long service.
  - Unexpected errors are written to `%APPDATA%\ChurchCountdownTimer\error.log` and don't close the timer.
  - Only one copy can run at a time. Opening it again brings the existing window to the front.
- **Remembers your choices:** the screen, colours, presets and messages are saved in `%APPDATA%\ChurchCountdownTimer\settings.json`.

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download). Run `BuildAndDeploy.bat`. It creates `dist\ChurchCountdownTimer-Setup.exe`.

For development, run `dotnet run --project ChurchCountdownTimer -- --portable`. The `--portable` switch skips the install prompt.

## Requirements

Windows 10 or 11, 64-bit.
