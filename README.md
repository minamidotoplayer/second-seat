# Second Seat Lab

An isolated Windows x64 experiment based on the `desktop` branch at `dcc6175`. Lab keeps the WinForms interface, the local FreeRDP link and the Direct3D viewer. A small Rust DLL handles optional per-user services inside the existing Lab process. There is no extra resident service for Rust.

## Try the interface first

Open **SeatLabPreview.exe**. It uses sample devices and a sample account. You can try the four pages without installing Lab, signing in, saving changes or capturing your controls. The 200 Hz sample is illustrative. The real installer lists the rates Windows reports for the selected monitor and resolution.

![Example of two selected options in the Lab preview](media/lab-services.png)

## Main mouse and keyboard

In **Display & input**, choose how you want to control seat 2.

- **Use main mouse and keyboard only** is on by default. No USB driver reassignment is needed.
- For separate devices, turn that option off, choose the second mouse and keyboard and enable **Allow takeover from main controls**. Turn takeover off to reserve the shortcut for another app.
- While Lab is open, press **Ctrl + Alt + F10** on the main keyboard or choose **Control seat 2** in the Lab tray menu. If Windows keeps focus on your original application, click **Click to control seat 2** at the top of the primary screen. Dedicated controls stay active until the input window has focus and capture succeeds.
- Press **Ctrl + Alt + F10** again or switch away with **Alt + Tab** to return. Focus loss also ends control. Lab releases pressed keys and buttons at handoff. Release and press any held controls again to use them on the receiving side.
- **Pause on close** is separate. It keeps selected dedicated devices assigned after closing. Use **Release devices** before switching back to the regular installation.

![Dedicated USB with takeover enabled](media/lab-takeover.png)

## User services

**Pause selected services** is off by default. Pick only features that the second user can do without. The master switch remembers your choices when turned off.

| Option | Per-user service | Possible impact on seat 2 |
|---|---|---|
| Screen capture | `CaptureService` | Window or display recording may fail |
| Game DVR | `BcastDVRUserService` | Clips and background recording may stop |
| Connected devices | `CDPUserSvc` | Phone Link and cross-device features may disconnect |
| Mail & calendar sync | `OneSyncSvc` | Messages and calendar updates may arrive late |

About ten seconds after opening, Lab checks the selected running instances once. Rust verifies the target session, account and logon, checks the instance suffix and service host, and skips ambiguous, shared or dependent instances. There is no arbitrary service-name input, recurring shutdown loop or change to a Windows service template. See Microsoft's [per-user service documentation](https://learn.microsoft.com/en-us/windows/application-management/per-user-services-in-windows).

Windows can start services again on demand. **Resume user services** appears in the Lab tray menu for accepted stops. If an instance is still stopping, retry later. Lab checks ownership again before resuming. Closing the seat signs the second account out. Windows manages the next logon's instances. The Lab service log records accepted requests and pending restores. A selection does not guarantee a service was running or that any memory was freed.

## Install for a live test

1. Save work on seat 2. In regular Second Seat, close the seat, release any dedicated devices you plan to use and choose **Stop service**. Keep the two versions separate. The regular service has no knowledge of Lab and must stay stopped during the test.
2. Run **SecondSeatLabSetup.exe** from the **Installer** folder of the desktop package. This local build is unsigned. Setup requests administrator approval and installs a LocalSystem service. Supply the password of an existing local second account in **System**. Lab uses a separate machine-protected secret and does not import the regular account configuration. Never put passwords in JSON.
3. Choose the correct display, refresh rate, sound and input mode. Keep **Start service with Windows** off while evaluating. **Reduce RDP CPU usage** is on by default. **Apps only** and **Pause selected services** are off. Select **Install**, then **Open seat** in the Lab tray menu.
4. Save any work before choosing **Close seat**. Verify that controls and displays are back, release dedicated devices, then choose **Stop service** in Lab. Restart the regular version with its original shortcut. To try Lab again when regular Seat is stopped, use **Start Second Seat Lab**. Remove only **Second Seat Lab** in Windows Installed apps when done.

Lab has its own service `SeatLab`, program directory `%ProgramFiles%\SeatLab`, settings and recovery records in `%ProgramData%\SeatLab`, and separate tray, pipe and GPU resource names. Lab checks for a running regular service and overlapping parked devices. It still uses the same Windows child-session facility, display configuration and physical USB stack. Opening a seat can temporarily change display and RDP settings and assign dedicated USB drivers. Never run both versions at once. If recovery is pending, resolve it in the version that made the changes.

## Build and verification

Use x64 MSVC, the Windows SDK, .NET Framework 4.8, Cargo with the x64 MSVC Rust toolchain, and the patched FreeRDP 3.35.1 dependencies described in [AGENTS.md](AGENTS.md). This source archive omits third-party binaries, build outputs and machine-specific state. Build FreeRDP with `build-freerdp.cmd` after preparing those sources. Run `build.cmd` from a clean Lab checkout. The Rust project has no third-party crates and builds offline with its lockfile.

Run these from Windows PowerShell in the Lab checkout. The preview test opens a sample form off-screen.

```powershell
foreach ($test in 'input','settings','windows','media','link','pools','rust') {
    & ".\tests\$test.cmd"
    if ($LASTEXITCODE) { throw "$test failed" }
}
powershell.exe -NoProfile -STA -File .\tests\package.ps1
powershell.exe -NoProfile -STA -File .\tests\preview.ps1
```

[Verification notes](RESULTS.md) describe what the tests measure and what needs live testing. See [LICENSE](LICENSE) and [THIRD-PARTY.txt](THIRD-PARTY.txt) for licensing.
