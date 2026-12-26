# Church & Event Countdown Timer

A countdown timer for churches and events. You run it from your own screen, and the timer shows on the projector or stage screen, in front of any other program.

## Install or update

1. Get `ChurchCountdownTimer-Setup.exe` from the Releases page, or make it with `BuildAndDeploy.bat`.
2. Open it and follow the usual steps: Next, Install, Finish.
   - No administrator password is needed, and you don't need to install .NET separately.
   - It installs for the current Windows user, in `%LOCALAPPDATA%\Programs\Church Countdown Timer`, with Desktop and Start menu shortcuts.
   - Remove it in **Settings → Apps**.
3. To update, open a newer setup. Your settings are kept. If the timer is open, setup asks you to close it first, so it never closes it during a service.

## Why Windows may warn about it, and how that goes away

Windows shows "Windows protected your PC" for any program that has no publisher signature, and for new signed ones until
enough people have installed them. It is not a virus warning: Windows' own virus scan finds nothing in these files.
Apps installed from the **Microsoft Store** never get that warning, because Microsoft checks and signs them itself.
`setup\BuildStorePackage.ps1` makes the Store package (`dist\*.msix`); fill in the three values from Partner Center first.

## How it works on a Sunday

- **Two windows.** The *operator window* stays on your own screen and shows a live preview. The *output* goes to the screen you pick in **Settings** (the gear), which is the projector by default. Click **Show numbers** to flash each screen's number.
- **Stays in front.** The output keeps itself above your presentation software and other "always on top" programs. It checks four times a second, and also as soon as another program comes to the front. To let other programs cover it, switch off *Keep the timer in front* in Settings.
- **Doesn't get in the way.** The output never takes the keyboard, never appears in the taskbar or Alt+Tab, and mouse clicks pass straight through it.
- **Projector unplugged?** The timer comes off the screen instead of jumping onto your laptop, and goes back once the projector is reconnected.

### Shortcuts that work even while another program is the active window

| Keys | Action |
|---|---|
| Ctrl+Shift+F5 | Clear: back to the chosen time |
| Ctrl+Shift+F6 / F7 | Remove / add 1 minute |
| Ctrl+Shift+F8 | Add 5 minutes |
| Ctrl+Shift+F9 | Start / pause |
| Ctrl+Shift+F10 | Show / hide the timer on the output screen |
| Ctrl+Shift+F11 | Clear the message |

If another program on the PC already uses one of these, the timer uses a fallback for that action, for example Ctrl+Alt+PgUp. The operator window always lists the keys that actually work on that PC.
While the operator window is the active window, Space, ↑, ↓, →, R and H also work on their own.

## Features

- **Three timer modes:**
  - Count down: choose how long
  - End at a set time: choose the time on the clock ("the service starts at 10:30") and the app works out how long is left
  - Count up, like a stopwatch
- **When time is up:** the big number stays at 00:00, and the extra time counts in small red numbers under it (−00:45). This can be turned off.
- **The next timer:** when a timer is paused or over, choose another time and press START. **Clear** stops a timer; one that is still running asks for a second press.
- **How to use this:** the button at the top explains each kind of timer with an example.
- **Warnings:** the timer turns yellow and then red at the times you choose.
- **Message to the speaker:** type a message or pick a quick one ("Please wrap up"). It blinks for 5 seconds so it gets noticed.
- **Corner timer mode:** a small timer sits over the slides. You choose the corner, the size and how see-through it is.
- **Display options:** a title above the timer, a progress bar and the time of day.
- **Phone remote:** start, pause, add time and send messages from a phone on the church Wi-Fi, protected by a 4-digit code.
- **Stays reliable:**
  - The screen and PC are kept awake while the timer is showing.
  - Time is kept exactly, with no drift over a long service.
  - Unexpected errors are written to `%APPDATA%\ChurchCountdownTimer\error.log` and don't close the timer.
  - Only one copy can run at a time. Opening it again brings the existing window to the front.
- **Remembers your choices:** the screen, colours, presets and messages are saved in `%APPDATA%\ChurchCountdownTimer\settings.json`.

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download) and [Inno Setup 6](https://jrsoftware.org/isinfo.php).
Run `BuildAndDeploy.bat`. It creates `dist\ChurchCountdownTimer-Setup.exe`.

For development, run `dotnet run --project ChurchCountdownTimer`.

## Requirements

Windows 10 or 11, 64-bit.
