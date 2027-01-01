# Lab verification

Local Windows x64 release build with patched FreeRDP 3.35.1 and the MSVC Rust toolchain. The comparison uses the original algorithms and the Lab implementations on identical synthetic inputs.

## What changed

| Test case | Earlier path | Lab |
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
- Four-page preview with both input modes, takeover preference, service switches, selection persistence and a close-only preview action.
- Ten Rust tests for account and logon checks, allowlisted names, changing service hosts, pending stops, idempotent resume and Windows restarts. A separate read-only inventory check verified service enumeration and identity lookup.
- Native library loading, calls from the packaged C# runtime into both read-only Rust lookup functions and hash comparison of all 22 embedded files. Concurrent startup was refused with the regular service running.
- The real installer form enumerated 180 Hz and 200 Hz displays. In-memory selections survived switching monitors. No display mode was applied.

## Still needs a live session

The experiment was built and checked without installing Lab or signing another user in. Physical input transfer, focus in games, actual service stop and restore, sustained FPS, browser-induced stutters, power, process memory and CPU usage remain unmeasured on Lab. An idle account may have no eligible services running. No percentage reduction in overall PC load is implied.

For a comparison, use the same display, refresh rate, game settings, scene and browser startup conditions for each run. Keep one seat service running at a time. Compare frame times and memory at the same point after sign-in. Test service selection separately from the other changes. Save work before closing either seat.
