# Second Seat

Use one Windows 11 PC with two monitors, two sets of USB input devices and two local accounts. Each person gets a separate desktop and audio output.

This is the **desktop** branch of an independent [fork of cziberpv/second-seat](https://github.com/cziberpv/second-seat). It builds on [the 0.1.1 source](https://github.com/cziberpv/second-seat/commit/f108943f0cf6fa429e9b10295e364dd5fb21a92b) and keeps its WinUSB input path. The `main` branch tracks the upstream version at the time of the fork. The upstream installers have a different interface and device handling.

![Second Seat settings with an example display, audio output, USB devices and account](media/setup.png)

[Build and install](#build-and-install) · [Settings](#settings) · [What changes in Windows](#what-changes-in-windows) · [Tests](#tests)

## Settings

Open the tray menu and choose **Settings…** while the seat is closed. This branch uses English for all application text. Windows supplies hardware names and system errors in the system language.

- **Monitor** selects the second person's screen. **Identify monitor** briefly labels it. When the seat opens, the first person's windows move off that screen. The viewer also checks for apps that open behind it. When the layout returns, it checks once more. Windows can prevent moving elevated or protected apps. Tool windows, shell overlays and hidden windows are skipped.
- **Refresh rate** lists progressive modes for the selected monitor's current resolution. **Auto** follows Windows. The profile stores a separate choice for each display. A physical refresh rate of 200 Hz allows up to 200 refreshes per second. Actual frame delivery depends on the application and hardware.
- **Pause on close** keeps each selected USB device inactive until the next open. **Release devices** in the tray returns them immediately. A shared receiver switches as a unit. The devices stay powered. Stopping the service also tries to return them.
- **Windows sign-in** accepts an existing local account or a new user name. Leave the password field empty to keep a saved password for the same account.

![Tray menu with paused USB devices](media/tray.png)

## Build and install

Use Windows x64, Visual Studio Build Tools with Desktop development with C++, CMake, Ninja, and the .NET Framework compiler. See [the build guide](AGENTS.md) for the patched FreeRDP 3.x, OpenSSL and zlib dependencies.

```powershell
git clone --branch desktop https://github.com/minamidotoplayer/second-seat.git
Set-Location second-seat
# Prepare the dependencies in steps 1 and 2 of AGENTS.md first.
.\build.cmd
```

1. Save work on both desktops. Close any active seat before updating. Closing a seat signs the other user out.
2. Run the locally built `SecondSeatSetup.exe`. Review the changes below before accepting the administrator prompt.
3. Choose a display, refresh rate and audio output. Select **Find** and move the second mouse. Repeat with the second keyboard.
4. Choose a separate local Windows account with a password. Select **Install**, then **Open seat** in the tray.

For an existing installation, running the built installer with `/quiet` and **no profile argument** updates the program while retaining its settings. This restarts the service. Keep your personal `seat.json`, logs and credentials out of Git.

## Runtime

The service and tray stay available while the seat is closed. Opening the seat starts three more processes. The link handles sign-in and input. Two media workers handle picture and sound, one in each Windows session. WASAPI runs on its own threads. Windows, the second user's apps and transient helpers for display changes are separate from these five processes.

Input readers reuse their buffers. The default profile does no periodic game scans. The viewer batches window changes that arrive together during app launches. The RDP client retains frame acknowledgements while the visible picture travels over a shared GPU texture. See the [original engineering notes](FINDINGS.md) for the tradeoffs.

The FreeRDP patch keeps large reassembled messages in a separate pool so that queued channel packets can reuse small buffers. After a patch update, apply the current patch to a clean FreeRDP source tree and rebuild the libraries before running `build.cmd`.

## What changes in Windows

This software installs a service running as LocalSystem. It stores the second account's password using Windows DPAPI with access restricted to administrators and LocalSystem. Use it only on a PC you control.

| Change | Lifetime |
|---|---|
| Child sessions, display layout and compositor frame interval | While the seat is open. The service records the prior settings for recovery. |
| UAC prompts appear on the interactive desktop instead of the secure desktop | While the seat is open. This reduces prompt isolation. |
| Selected USB devices use Microsoft's WinUSB driver | Until closed, or until explicitly released if paused. |
| Seat service, tray autostart and crash dump settings | Until uninstallation. |
| The local account and its membership in Remote Desktop Users | Remain after uninstalling. |

If a device fails to return, reconnect it and choose **Release devices**. If necessary restart the Seat service. Removing Second Seat in Windows Settings leaves the account and its files.

## Tests

Run these commands from the repository root. They exercise the HID decoder, profile and recovery logic, media arguments and window placement geometry. They do not start a child session or change USB drivers.

```powershell
.\tests\input.cmd
.\tests\settings.cmd
.\tests\windows.cmd
.\tests\pools.cmd
```

The pool test needs the built WinPR libraries. It checks message contents and compares the total capacity of shared and separate buffers for simulated packet queues. The numbers cover only the test streams. To measure the whole process, compare private working sets during comparable live sessions.

Live validation requires a separate Windows sign-in, two monitors and spare devices. Check audio routing, actual frame delivery, input isolation and recovery on the target machine before relying on the build.

## Compatibility

This branch targets Windows 11 Pro and a single child session. Driver switching requires distinct USB identifiers. Bluetooth-only devices are unsupported. Signing out of the first account also closes the second. Game compatibility varies, especially for titles using kernel anti-cheat. The build is unsigned.

The original project's [demonstration](media/second-seat.mp4) and [technical findings](FINDINGS.md) refer to upstream builds. No performance guarantee is implied for this branch.

## License

[MIT](LICENSE). Original project by [cziberpv and contributors](https://github.com/cziberpv/second-seat). See [third-party notices](THIRD-PARTY.txt).
