# For AI agents: what this is and how to set it up

second-seat lets a second person work or play at the same Windows 11 PC with their own monitor, keyboard, mouse, sound and
Windows account. [README.md](README.md) explains the design and the limits, [FINDINGS.md](FINDINGS.md) explains why it is built this way.
The steps below work by hand too.

**Nobody keeps the versions in this file up to date.** They are what worked in December 2026, not requirements. For every step
you get a goal, a way to check it, and what usually goes wrong. Look at what the PC already has, get what is missing from its
official source, and if something here no longer matches the world (a new FreeRDP, a renamed package, a moved file), adapt it and
go by the check, not by the letter.

Worked together: Windows 11 Pro 26300.9974 to 26300.10248, Visual Studio 2022 Build Tools, FreeRDP 3.35.0, OpenSSL 3.6.5, zlib 1.3.2.
OpenSSL 4.1.1 builds too; we have not run it.

## 0. Talk to the person first

Treat the existing Seat installation as independent. Keep stable settings, sources, credentials, devices and sessions untouched. This fork keeps the internal service name SeatLab. Explicit approval is required to stop a live seat or install this experiment.

You are about to install a service that runs as SYSTEM, signs in a second account and optionally takes dedicated USB input devices while the seat is open. Shared mode keeps input attached to Windows. Tell them that, and settle these with them, because you cannot know the answers:

- **Shared or dedicated controls.** Skip USB selection for shared input. For dedicated controls identify the second keyboard and mouse. Do not guess from the device list: many mice also show up as keyboards.
  List the devices, ask the person to unplug one, list again.
- **Which monitor and which sound output** belong to it. The monitor should be plugged into the graphics card that will run the
  seat's games: Settings > System > Display > Advanced display names the card of each monitor.
- **Which Windows account** the second person uses. It must be a local account, not the current one, with a non-empty password.
- Do they play games with a kernel anti-cheat? Not tested here, the risk is theirs.

If the wrong keyboard is taken, close the seat and choose **Release devices**. A paused keyboard stays inactive until released or used by the seat again.

**This fork.** Build the desktop branch locally. The preview uses sample data. See README.md for installation, recovery and limits.

## 1. Tools

Goal: a C++ compiler, CMake, Ninja, git and x64 MSVC Rust with cargo.exe on PATH.

Check: `vswhere.exe -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`
(in `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer`) prints a folder.
Missing: install Visual Studio Build Tools with the "Desktop development with C++" workload, for example through winget. It brings CMake
and Ninja. The C# part needs nothing: it uses the compiler inside Windows (`Microsoft.NET\Framework64\v4.0.30319\csc.exe`).

## 2. FreeRDP

Goal: `freerdp\dist` with `include`, `lib` and `bin`, built from source with our patch.

1. Unpack a FreeRDP 3.x source release (github.com/FreeRDP/FreeRDP/releases) into `freerdp\freerdp-<version>`.
2. Apply `freerdp.patch` inside it (`git apply` or `patch -p1`). If it does not apply to a newer version, first look whether upstream
   already has the change, then redo it by hand:
   - `libfreerdp/core/childsession.c`, **needed**: the pipe is opened overlapped, but the write passes no `OVERLAPPED`, while a read is
     always pending on the same handle. The write gets its own event and waits with `GetOverlappedResult`.
   - `channels/rdpsnd/client/winmm/rdpsnd_winmm.c`, optional: picks the output device by name. Used only with `ear=0`, the old sound path.
   - `channels/drdynvc/client/drdynvc_main.c` and `drdynvc_main.h` keep large reassembled messages separate from the incoming packet pool. This patch was tested with FreeRDP 3.35.1.
3. Put x64 MSVC builds of OpenSSL and zlib into `freerdp\ssl` as `include`, `lib`, `bin`. Any source will do. We took the conda-forge
   packages `openssl`, `zlib` and `libzlib` for win-64 (their `Library` folder has exactly this layout); vcpkg should do too, we have not tried it.
4. Run `.\build-freerdp.cmd`. It ends with `BUILT` after a few minutes. `'vswhere.exe' is not recognized` on the way comes from Visual Studio's
   own script and is harmless.

Goes wrong: CMake cannot find OpenSSL or zlib (look at the layout of `ssl`), or an option was renamed in a newer FreeRDP (the options in
`build-freerdp.cmd` only switch off what we do not need; drop the one it complains about).

## 3. Build and verify

Run `build.cmd` from this checkout. The expected outputs are `SecondSeatSetup.exe`, `SecondSeatPreview.exe` and `dist` with `SeatLab.exe`, `SecondSeat.exe` and `seatlab.dll`. The DLL implements the fixed per-user service policy. Keep the bit positions aligned with `src/SeatLab.cs`.

Use the offline tests in README.md before any live work. Keep live sign-in, service changes and device switching separate from these checks. Do not copy a production configuration, password or service journal to this installation. Initial setup uses an existing local account and the interactive form.

## Working on the code

| File | What it does |
|---|---|
| `SeatLab.cs`, `rust/src` | Isolation checks, explicit per-user service controls and logon verification |
| `SeatService.cs` | The service: the whole open and close sequence, restore after a crash, watching the parts |
| `SeatLink.cs`, `seatlink.cpp` | A process in the first session that connects to the child session through FreeRDP |
| `SeatInput.cs`, `UsbDevice.cs` | Mouse and keyboard: switching to WinUSB and back, HID reports to RDP input |
| `seatview.cpp`, `SeatWindows.h` | `send` and `show`: the picture. `apart` and `back`: the monitor layout |
| `seatsound.cpp` | Audio capture and playback threads in the two media workers |
| `Session.cs` | Starting processes in other sessions, child session calls |
| `ControlCenter.cs`, `ControlClient.cs`, `PanelHost.cs` | Home, inline navigation and service status. Use `tests/control.cmd` for offline routing and save tests. |
| `PanelSave.cs` | One-use edit channel to the matching installed Setup helper. Keep passwords out of logs, command lines and settings JSON. |
| `SeatDoor.cs`, `SeatTray.cs`, `SeatPause.cs` | The pipe between the service and the tray, the tray icon, the `hold` file |
| `SeatSetup.cs`, `SeatDesign.cs` | The setup: the window, `/quiet`, `/remove` |
| `seateye.cpp` | Test helper: records what arrives inside the seat |
| `tests\input.cmd` | Checks how HID reports become keys and buttons. Needs neither the service nor a keyboard |
| `tests\pools.cmd` | Compares stream capacity and payload integrity with the built WinPR library |

Whatever the program changes in Windows goes into `changed.json` **before** it is changed. That is what makes it safe to crash. Keep it that way.
