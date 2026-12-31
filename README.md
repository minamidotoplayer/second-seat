# second-seat

**A second person at the same Windows 11 PC, with their own monitor, keyboard, mouse, sound and Windows account.
No custom drivers, no patched system files, one graphics card for both.**

**[Download the installer](https://github.com/cziberpv/second-seat/releases/latest/download/SecondSeatSetup.exe)** · [How to use it](#trying-it) · [What it cannot do](#limits)

[![Two people at one PC: one takes a screenshot, the other keeps playing](media/second-seat.gif)](media/second-seat.mp4)

We wanted to play WoW together at home on one PC. ASTER, the commercial multiseat tool we tried, did work, but it broke the
Snipping Tool, and then its trial ended. So we went looking for how Windows itself could do it. It turned out that nearly
everything needed is already in the box; this repository is the glue, about 1,700 lines, and
[**what we found on the way**](FINDINGS.md), which is probably the more useful part.

This is a gift, not a product. It has been in use at our home since December 2026. It is published as is: take the
code, take the ideas, put them into your own project.

## How it works

Windows has had *child sessions* since Windows 8: a second desktop session that lives next to yours and is reached over
a local Remote Desktop connection. That connection is fine for logging in and for input, and too slow for games and
sound. So only the slow parts go around it.

```mermaid
flowchart LR
  subgraph HW1[Second seat]
    KM[Keyboard, mouse]
    MON[Monitor]
    EAR[Headphones]
  end
  subgraph YOU[Your session]
    LINK["<b>Seat.exe link</b><br/>reads USB through WinUSB"]
    SHOW["<b>seatview show</b><br/>full-screen window"]
    SPEAK["<b>seatview speak</b>"]
  end
  subgraph CHILD["Child session (the other person's account)"]
    DESK[Desktop, game]
    SEND["<b>seatview send</b><br/>Desktop Duplication"]
    HEAR["<b>seatview hear</b><br/>WASAPI loopback"]
  end
  KM --> LINK -- "RDP input" --> DESK
  DESK --> SEND -- "shared GPU texture" --> SHOW --> MON
  DESK --> HEAR -- "named pipe, 10 ms chunks" --> SPEAK --> EAR
```

| Track | Path | Why this way |
|---|---|---|
| Session | `WTSEnableChildSessions`, FreeRDP as a windowless client | No `termsrv` patch: a child session is allowed on a desktop Windows |
| Input | The seat's mouse and keyboard are switched to Microsoft's inbox `winusb.inf`, read raw, sent as RDP input | Your session never sees them. Not flagged as injected, relative mouse works, so the camera turns normally |
| Picture | Desktop Duplication inside, a shared keyed-mutex texture, a borderless window outside | The frame never leaves the graphics card |
| Sound | WASAPI loopback inside, a named pipe, WASAPI outside | About 40 ms instead of about 300 ms through RDP |

A small Windows service opens and closes the seat, restarts whatever falls over and puts everything back.
The tray menu lets you open or close the seat, edit settings and return paused devices to Windows.

### Monitor and input settings in this local build

- Choose **Settings…** from the tray when the seat is closed. **Refresh rate** lists progressive modes for the selected screen's current resolution. **Auto** follows Windows. The profile remembers a separate choice for each monitor in `refreshRates`, keyed by monitor ID. The service checks the physical mode before signing in. Windows uses a whole number of milliseconds for the child desktop, so its rendering rate can differ from the physical refresh rate.
- Under **Pause on close**, select the mouse or keyboard to leave inactive after a normal close. The profile stores their USB IDs in `pauseDevices`. Each shared receiver is a single device. The selected devices stay bound to WinUSB without an input reader. They are still powered.
- **Open seat** reuses the devices. **Release devices** releases them to the main desktop without opening a session. Stopping or restarting the service also attempts to return them. If a device was unplugged, reconnect it before retrying.
- Run `tests\settings.cmd` to check profile handling and device return without switching hardware.

## What it changes in Windows

| While the seat is open, restored on close (or at the next service start after a crash) | Stays until you uninstall |
|---|---|
| `DWMFRAMEINTERVAL` follows the chosen refresh rate. `PromptOnSecureDesktop` is set to 0 so UAC prompts do not black out both seats. | The `Seat` service and the tray icon in autostart |
| Child sessions are enabled | Crash dumps for `svchost.exe`, kept in `ProgramData\Seat\crash` |
| The seat's monitor is moved to touch yours only at a corner, so your mouse cannot wander there | The other user in *Remote Desktop Users*; uninstalling does **not** remove this one |
| The seat's keyboard and mouse use WinUSB. Paused devices stay assigned until released or reused. | |

## What it does in practice

One PC (Ryzen 7 3700X, RTX 3080 Ti limited to 250 W, Windows 11 Pro 26300), measured in December 2026, mostly single runs:

- Two WoW Forever clients on the one 3080 Ti for 2 h 20 min, second seat at 2560×1440: median 87 fps, 5% low 59, no disconnects.
- Factorio on the second seat: an hour, median 101 fps.
- Input: median 0.4 ms from our sender to the program in the seat. Sound: 38 ms from one output to the other.
- The Snipping Tool works in the first seat and does not dim the second one.

## Limits

- **Two seats, not more.** Windows allows one active child session.
- The seat lives inside your session: sign out and it closes.
- **Windows build matters.** Signing in a *different* user was refused on 26300.9457 and works on 26300.9974. We tested only Windows 11 Pro.
- The second account needs a password.
- Games can tell that they run in a remote session (`SM_REMOTESESSION`). WoW and Factorio do not mind. Kernel anti-cheats: not tested.
- Only a keyboard and a mouse move to the seat. Gamepads do not, and we have not tried them.
- Not tested: Win+L, sleep. Other people's hardware: one report so far, [everything works](https://github.com/cziberpv/second-seat/pull/1). Caps Lock and Num Lock lights do not follow the keyboard.
- The binaries are not signed, so Windows warns about an unknown publisher. Defender's machine learning sometimes takes them for a trojan: a small unsigned
  program that runs as SYSTEM and moves keyboards between drivers does look like one. On 29 December, two days after the release, it began to quarantine
  the 0.1.0 setup in our test VM as `Trojan:Win32/Wacatac.B!ml`. 0.1.1 went through the same VM without a complaint that day, but the same can
  happen to it. If it worries you, build it yourself.

## Trying it

1. For the settings described above, run the locally built `SecondSeatSetup.exe`. The [upstream releases](https://github.com/cziberpv/second-seat/releases) may have different controls.
2. Choose the monitor and the sound output of the second person. Press *Find* and move their mouse, then repeat for their keyboard.
3. Choose their Windows account, or type a name and a password for a new one.
4. Press *Install*, then *Open seat* in the tray menu.

![The setup window: monitor, sound, mouse, keyboard and Windows account of the second person](media/setup.png)

Settings > Apps changes the choice or uninstalls.

To build it yourself, or if something goes wrong, give it to your AI agent (Claude Code, Codex or another one that can run commands):

> Read AGENTS.md in github.com/cziberpv/second-seat and set up a second seat on this PC.

[AGENTS.md](AGENTS.md) has every step with a way to check it, and works just as well by hand.

If a keyboard or mouse stays dead after a crash, restart the `Seat` service or reboot: it gives the devices back.

## Related work

- [OpenStreamMS](https://github.com/OpenstreamCo/OpenStreamMultiSeat): local seats and Moonlight streaming, more than two seats, an installer. Needs Windows to allow several sessions.
- [Duo](https://github.com/DuoStream/Duo): streaming to several people at once.
- [RETSAR](https://github.com/kazah-png/RETSAR): also builds on child sessions.

Made by a human and [Claude](https://claude.com/claude-code), mostly for the fun of the road. MIT license.
