# Second Seat

This Windows x64 fork combines a WinForms control panel, a local FreeRDP connection and a Direct3D viewer. A small Rust DLL handles optional per-user services inside the existing process.

## Language

Choose **English**, **Русский** or **简体中文** at the bottom of the sidebar. English is the default. Changing the language keeps your current page and unsaved edits. The tray reads your choice the next time you open it. Each Windows user has a separate preference under `HKCU\Software\Second Seat\Language`. The preview keeps changes in memory only. Account names, hardware names, file paths and diagnostic logs keep their original text.

[Russian control panel](media/control-ru.png) · [简体中文](media/control-zh.png)

## Control your seat

Open **Second Seat - Control** on your desktop or run `%ProgramFiles%\SeatLab\SecondSeat.exe`. The 664 × 444 window (at 100% scaling) contains **Home** and six settings pages. It opens on demand as the main user and works alongside the tray. Choose **Open control panel** in the tray for the same window, including while seat 2 is live. Reopening the shortcut brings the existing window back to the first display.

- On **Home**, choose **Start service** if needed, then **Open seat**. Select a page in the sidebar to edit your settings while the seat is closed. Returning home keeps drafts until the window closes. Opening a seat uses the saved profile.
- Choose **Save** to apply your edits. Windows asks for administrator approval when saving or managing the service. The installed helper checks the main user, session and profile version. It receives changes through a single local pipe. The password stays out of command arguments and profile JSON.
- Settings become read-only while the seat is active. The panel shows the refresh rate and, separately, recent frames per second reported by the viewer. This counts frames submitted by the viewer. It cannot measure game rendering or individual frames reaching the physical screen.
- **Control seat 2**, **Start desktop** and **Resume services** appear when the active profile and session support them. **Close seat** requires confirmation and signs the second account out. Save work first.
- Closing the window leaves the session running. The panel stops reading the viewer log when minimized or on a settings page and exits when closed. After closing the seat you can release paused devices or stop the service. Exit the panel before updating or uninstalling this fork.

![Control window with a sample 200 Hz profile and an illustrative 60 FPS viewer reading](media/control.png)

If the assigned display is the Windows primary monitor, this fork positions the panel, setup and takeover prompt on the remaining display. It recalculates the position after display changes. Windows controls the location of the notification area. The viewer temporarily moves the primary display to the first seat while running and restores the saved Windows layout on close.

## Settings

First-time setup opens **Windows account**. The desktop shortcut opens **Home**. **Account** holds the user and masked password fields. Keep the password blank to reuse the saved password for the same account. **Input** holds device selection and handoff, **Session & apps** controls the desktop and startup apps, **User services** lets you pause selected per-user services, and **System** contains the RDP CPU and service startup switches. Text smoothing is local to the application. Native password entry and Windows dialogs retain system rendering.

![Windows account page using sample data](media/account.png)

## Try the interface first

Open **SecondSeatPreview.exe**. It uses sample devices and a sample account. You can try the six pages without installing the program, signing in, saving changes or capturing your controls. The 200 Hz sample is illustrative. The real installer lists the rates Windows reports for the selected monitor and resolution.

![Example of two selected options in the preview](media/services.png)

## Main mouse and keyboard

In **Input**, choose how you want to control seat 2.

- **Use main mouse and keyboard only** is on by default. No USB driver reassignment is needed.
- For separate devices, turn that option off, choose the second mouse and keyboard and enable **Allow takeover from main controls**. Turn takeover off to reserve the shortcut for another app.
- While seat 2 is open, press **Ctrl + Alt + F10** on the main keyboard or choose **Control seat 2** in the control window or tray. If Windows keeps focus on your original application, click **Click to control seat 2** at the top of the primary screen. Dedicated controls stay active until the input window has focus and capture succeeds.
- Press **Ctrl + Alt + F10** again or switch away with **Alt + Tab** to return. Focus loss also ends control. This fork releases pressed keys and buttons at handoff. Release and press any held controls again to use them on the receiving side.
- **Pause on close** is separate. It keeps selected dedicated devices assigned after closing. Use **Release devices** before switching back to the regular installation.

![Dedicated USB with takeover enabled](media/takeover.png)

## User services

**Pause selected services** is off by default. Pick only features that the second user can do without. The master switch remembers your choices when turned off.

| Option | Per-user service | Possible impact on seat 2 |
|---|---|---|
| Screen capture | `CaptureService` | Window or display recording may fail |
| Game DVR | `BcastDVRUserService` | Clips and background recording may stop |
| Connected devices | `CDPUserSvc` | Phone Link and cross-device features may disconnect |
| Mail & calendar sync | `OneSyncSvc` | Messages and calendar updates may arrive late |

About ten seconds after opening, this fork checks the selected running instances once. Rust verifies the target session, account and logon, checks the instance suffix and service host, and skips ambiguous, shared or dependent instances. There is no arbitrary service-name input, recurring shutdown loop or change to a Windows service template. See Microsoft's [per-user service documentation](https://learn.microsoft.com/en-us/windows/application-management/per-user-services-in-windows).

Windows can start services again on demand. **Resume user services** appears in the tray menu for accepted stops. If an instance is still stopping, retry later. This fork checks ownership again before resuming. Closing the seat signs the second account out. Windows manages the next logon's instances. The service log records accepted requests and pending restores. A selection does not guarantee a service was running or that any memory was freed.

## Install for a live test

1. Save work on seat 2. In regular Second Seat, close the seat, release any dedicated devices you plan to use and choose **Stop service**. Keep the two versions separate. Keep the upstream service stopped while running this fork.
2. Run **SecondSeatSetup.exe** from the **Installer** folder of the desktop package. This local build is unsigned. Setup requests administrator approval and installs a LocalSystem service. Supply the password of an existing local second account in **Windows account**. This fork uses a separate machine-protected secret and does not import the regular account configuration. Never put passwords in JSON.
3. Choose the correct display, refresh rate, sound and input mode. Keep **Start service with Windows** off while evaluating. **Reduce RDP CPU usage** is on by default. **Apps only** and **Pause selected services** are off. Select **Install**, then **Open seat** in the control window or tray.
4. Save any work before choosing **Close seat**. Verify that controls and displays are back, release dedicated devices, then choose **Stop service** in this fork. Restart the regular version with its original shortcut. To start the fork again when the upstream service is stopped, use **Start Second Seat**. Remove only **Second Seat** in Windows Installed apps when done.

Upgrades keep the original internal service name `SeatLab`, program directory `%ProgramFiles%\SeatLab`, settings and recovery records in `%ProgramData%\SeatLab`, and separate tray, pipe and GPU resource names. The visible service name is **Second Seat Service**. To update an existing copy, close the seat and control panel, then run `SecondSeatSetup.exe /quiet`. This replaces program files and keeps the existing profile. This fork checks for a running regular service and overlapping parked devices. It still uses the same Windows child-session facility, display configuration and physical USB stack. Opening a seat can temporarily change display and RDP settings and assign dedicated USB drivers. Never run both versions at once. If recovery is pending, resolve it in the version that made the changes.

## Build and verification

Use x64 MSVC, the Windows SDK, .NET Framework 4.8, Cargo with the x64 MSVC Rust toolchain, and the patched FreeRDP 3.35.1 dependencies described in [AGENTS.md](AGENTS.md). This source archive omits third-party binaries, build outputs and machine-specific state. Build FreeRDP with `build-freerdp.cmd` after preparing those sources. Run `build.cmd` from a clean checkout. The Rust project has no third-party crates and builds offline with its lockfile.

Run these from Windows PowerShell in the fork checkout. The preview test opens a sample form off-screen.

```powershell
foreach ($test in 'input','settings','control','windows','media','link','pools','rust') {
    & ".\tests\$test.cmd"
    if ($LASTEXITCODE) { throw "$test failed" }
}
powershell.exe -NoProfile -STA -File .\tests\package.ps1
powershell.exe -NoProfile -STA -File .\tests\preview.ps1
```

[Verification notes](RESULTS.md) describe what the tests measure and what needs live testing. See [LICENSE](LICENSE) and [THIRD-PARTY.txt](THIRD-PARTY.txt) for licensing.
