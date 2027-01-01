# Second Seat verification

Local Windows x64 release build with patched FreeRDP 3.35.1 and the MSVC Rust toolchain. The comparison uses the original algorithms and the new implementations on identical synthetic inputs.

## What changed

| Test case | Earlier path | Fork |
|---|---:|---:|
| Unused FreeRDP GDI bitmap at 1920 × 1080 | 7.91 MiB | 0 MiB |
| Same bitmap at 3840 × 2160 | 31.64 MiB | 0 MiB |
| Planned capture-side copy volume per full 1080p update, hidden hardware cursor | 16,588,800 B | 8,294,400 B |
| Planned copy volume on a pointer-only update, two 41 × 39 regions | 8,294,400 B | 12,792 B |
| Queue work for 2,000 stereo packets of 10 ms each, one run | 5.00 ms | 1.02 ms |
| Timing samples per 10,000 input events, diagnostics off | 20,000 | 0 |

The GDI result covers a single bitmap on the undecoded RDPGFX path. Legacy graphics, diagnostics and the explicit `gdi=1` fallback still allocate it. The capture test compares planned copy operations and checks 1,500 simulated redraws. It excludes viewer copies, compositing and presentation. Queue time varies by run and measures CPU work in the benchmark. It does not measure end-to-end audio latency.

## Checks that passed

- 205,056 HID field values compared with the reference reader.
- Dedicated-to-main input handoff with held keys, repeats, overlapping controls, unplug and reconnect. A concurrent reader simulation ran 100 handoffs.
- Settings persistence, per-monitor selection, input routing, USB recovery, application filtering, tray notifications and window placement.
- Six-page preview with both input modes, takeover preference, service switches, selection persistence and a close-only preview action.
- Ten Rust tests for account and logon checks, allowlisted names, changing service hosts, pending stops, idempotent resume and Windows restarts. A separate read-only inventory check verified service enumeration and identity lookup.
- Native library loading, calls from the packaged C# runtime into both read-only Rust lookup functions and hash comparison of all 24 embedded files. The earlier runtime refused concurrent startup with the regular service running.
- The compact panel passed 204 command-policy checks and 30 checks of settings validation, serialization and invalid requests. Synthetic tests covered status transitions, cancellation, draft retention, read-only tabs, action routing and viewer timing. Placement checks covered a negative origin, an off-screen panel, edge clamping and a smaller work area. Live inspection verified the closed state, saved display profile and inline navigation without issuing a seat command or rewriting the profile.
- The real installer form enumerated 180 Hz and 200 Hz displays. In-memory selections survived switching monitors. No display mode was applied.

## Live measurements

The runtime from `f2526b0` was subsequently installed on one Windows PC. The following samples predate the optional control window. On a moving texture at 1920 × 1080 the observer counted unique output frames. CPU covers the seat processes and the Windows RDP host, normalized to the whole processor. Memory columns cover only the seat processes.

| Build | Display | Mode | Duration | Output FPS | CPU | Private working set | Private bytes |
|---|---:|---|---:|---:|---:|---:|---:|
| `7198108` | 200 Hz | Windows desktop | 26 s | 196.76 | 20.06% | 73.3 MiB | 232.7 MiB |
| `dcc6175` | 180 Hz | Windows desktop | 20 s | 96.32 | 8.29% | 106.3 MiB | 253.4 MiB |
| Fork `f2526b0` | 200 Hz | Apps only | 20 s | 199.39 | 7.84% | 65.4 MiB | 271.1 MiB |

The 180 Hz run used another display and had 318 merged captures. Missed captures can lower the observed output rate. On the same 200 Hz display the fork used less CPU and physical memory in this sample, while private committed memory increased. Background activity, desktop mode and RDP settings differed. A single run cannot isolate the effect of Rust or any one optimization.

A separate game login or character screen sample recorded 59.98 FPS and 2.12% combined CPU for the fork and RDP, excluding the game itself. There is no in-world measurement. A per-user connected devices service was paused and then resumed in the test session. Physical handoff in games and browser-induced stutters still need live confirmation.
