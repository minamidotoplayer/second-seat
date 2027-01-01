# Second Seat

**Windows 11 x64 · v0.2.0** · [Download installer](https://github.com/minamidotoplayer/second-seat/releases/download/v0.2.0/SecondSeatSetup.exe) · [Try the preview](https://github.com/minamidotoplayer/second-seat/releases/download/v0.2.0/SecondSeatPreview.exe) · [SHA-256 checksums](https://github.com/minamidotoplayer/second-seat/releases/download/v0.2.0/SHA256SUMS.txt)

The preview uses sample data. The installer is unsigned and needs administrator approval. [Read the setup notes](#install-or-update) before switching from the original version.

I forked [Second Seat](https://github.com/cziberpv/second-seat) to play WoW on one Windows PC with two monitors. My 200 Hz screen is also my primary display. When I gave it to the second player, the fullscreen viewer covered my open windows and the system tray.

I changed the handoff so my windows, the tray and the [control panel](#control-your-seat) stay on the other screen. Closing seat 2 restores the display layout. I can save a refresh rate for each monitor and [switch one keyboard and mouse between seats](#main-mouse-and-keyboard) with **Ctrl + Alt + F10**.

## What changed at 200 Hz

I slowed the extra RDP video stream independently of the local viewer and cut the amount of data copied on each frame. I also added **Apps only** so I can launch a game without starting Explorer on the second account.

I compared two builds of this fork on the same monitor using a moving texture at 1920 × 1080.

| Build | Second session | Output FPS | CPU including the RDP host |
| --- | --- | ---: | ---: |
| `7198108` | Windows desktop | 196.76 | 20.06% |
| `f2526b0` | Apps only | 199.39 | 7.84% |

Both runs stayed close to 200 unique output frames per second. The session mode and RDP settings changed between runs, so I can’t isolate the CPU savings from any one change. I haven’t measured input latency in WoW. [Full results, including memory usage](RESULTS.md#live-measurements).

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

## Install or update

This fork supports one assigned monitor for the second user. It predates the original project's multi-monitor and microphone changes. Both versions use Windows child sessions and physical devices. Run only one at a time.

1. If the original version is installed, save work, close the second seat and let Windows restore the devices. Open `services.msc` as administrator and stop **Seat**. The original tray's **Quit the program** action restarts that service. Check which service is running after a reboot.
2. Run **SecondSeatSetup.exe**. It installs **Second Seat Service** as LocalSystem. Choose a separate local Windows account with a nonempty password. Enter that password in **Windows account**. The installer stores a machine-protected secret and keeps it out of the profile JSON.
3. Choose the correct display, refresh rate, sound and input mode. Keep **Start service with Windows** off while evaluating. **Reduce RDP CPU usage** is on by default. **Apps only** and **Pause selected services** are off. Select **Install**, then **Open seat** in the control window or tray.
4. Save the second user's work before choosing **Close seat**. This signs them out. To switch back to the original version, release dedicated devices, choose **Stop service** and start **Seat** in Windows Services. Use **Start Second Seat** to restart this fork after stopping **Seat**.

**Updating this fork** — Close seat 2 and exit the control panel. Run `SecondSeatSetup.exe /quiet` to replace program files and keep the saved profile. Updates keep the internal service name `SeatLab` and the existing directories under `%ProgramFiles%\SeatLab` and `%ProgramData%\SeatLab`.

**Removal** — Close seat 2, release any dedicated devices and exit the panel. Run `"%ProgramFiles%\SeatLab\Setup.exe" /remove` from Command Prompt to select this fork's uninstaller.

Opening a seat can temporarily change display and RDP settings and assign dedicated USB drivers. If recovery is pending, resolve it in the version that made those changes.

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
