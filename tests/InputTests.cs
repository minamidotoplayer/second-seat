using System;
using System.Collections.Generic;
using System.Linq;

// Run tests\input.cmd without installing the service or connecting a keyboard.
static class InputTests
{
    static void Check(Layout layout, HashSet<uint> pressed, byte[] report, params uint[] expected)
    {
        if (!layout.Decode(report, pressed, new Dictionary<uint, int>()) || !pressed.SetEquals(expected))
            throw new Exception(string.Format("Report {0} expected [{1}], got [{2}]", BitConverter.ToString(report),
                string.Join(", ", expected.Select(u => u.ToString("X"))), string.Join(", ", pressed.Select(u => u.ToString("X")))));
    }

    static void AlloyFps()
    {
        // HyperX Alloy FPS (0951:16B7), report 9. Eight modifiers, 104 key bits and one padding byte.
        var layout = new Layout(new byte[] {
            0x05, 0x01, 0x09, 0x06, 0xa1, 0x01, 0x85, 0x09, 0x95, 0x70, 0x75, 0x01, 0x15, 0x00, 0x25, 0x01,
            0x05, 0x07, 0x19, 0xe0, 0x29, 0xe7, 0x19, 0x00, 0x29, 0x67, 0x81, 0x02, 0x95, 0x08, 0x75, 0x01, 0x81, 0x01, 0xc0
        });
        var pressed = new HashSet<uint>();
        var report = new byte[16]; report[0] = 9;
        report[5] = 0x04; // W
        Check(layout, pressed, report, 0x7001a);
        report[1] = 0x03; report[2] = 0x90; report[4] = 0x40; // Add left Ctrl, left Shift, A, D and S.
        Check(layout, pressed, report, 0x700e0, 0x700e1, 0x7001a, 0x70004, 0x70007, 0x70016);
        report[1] = report[2] = report[4] = 0;
        Check(layout, pressed, report, 0x7001a);
        report[5] = 0;
        Check(layout, pressed, report);

        for (int bit = 0; bit < 112; bit++)
        {
            int index = 1 + bit / 8;
            report[index] = (byte)(1 << (bit % 8));
            Check(layout, pressed, report, (uint)(bit < 8 ? 0x700e0 + bit : 0x70000 + bit - 8));
            report[index] = 0;
            Check(layout, pressed, report);
        }
    }

    static void OtherLayouts()
    {
        var pressed = new HashSet<uint>();
        // An explicit usage, a range, then another explicit usage in one input.
        var mixed = new Layout(new byte[] { 5, 7, 9, 0xe1, 0x19, 4, 0x29, 5, 9, 0x2c, 0x75, 1, 0x95, 4, 0x81, 2 });
        Check(mixed, pressed, new byte[] { 0x05 }, 0x700e1, 0x70005);
        Check(mixed, pressed, new byte[] { 0x0a }, 0x70004, 0x7002c);
        Check(mixed, pressed, new byte[] { 0 });

        // A conventional modifier bitmap, reserved byte and six-key array.
        var six = new Layout(new byte[] {
            5, 7, 0x19, 0xe0, 0x29, 0xe7, 0x75, 1, 0x95, 8, 0x81, 2, 0x75, 8, 0x95, 1, 0x81, 1,
            0x19, 0, 0x29, 0x67, 0x95, 6, 0x81, 0
        });
        Check(six, pressed, new byte[] { 2, 0, 0x1a, 4, 0, 0, 0, 0 }, 0x700e1, 0x7001a, 0x70004);
        Check(six, pressed, new byte[8]);

        // The mouse interface of a HyperX Alloy Core RGB (03F0:0391): three buttons declared, five sent.
        var side = new Layout(new byte[] { 5, 9, 0x19, 1, 0x29, 3, 0x15, 0, 0x25, 1, 0x95, 5, 0x75, 1, 0x81, 2 });
        Check(side, pressed, new byte[] { 0x1c }, 0x90003, 0x90004, 0x90005);
        Check(side, pressed, new byte[] { 0 });

        // Mouse button usages must not carry over to the next input (relative X and Y).
        var mouse = new Layout(new byte[] {
            5, 9, 0x19, 1, 0x29, 8, 0x75, 1, 0x95, 8, 0x81, 2,
            5, 1, 9, 0x30, 9, 0x31, 0x15, 0x81, 0x75, 8, 0x95, 2, 0x81, 6
        });
        var axes = new Dictionary<uint, int>();
        if (!mouse.Decode(new byte[] { 5, 12, 0xfe }, pressed, axes) ||
            !pressed.SetEquals(new uint[] { 0x90001, 0x90003 }) || axes[0x10030] != 12 || axes[0x10031] != -2)
            throw new Exception("Mouse buttons or axes decoded incorrectly.");
        var shared = new Layout(new byte[] {
            5, 9, 0x85, 1, 0x19, 1, 0x29, 3, 0x75, 1, 0x95, 3, 0x81, 2,
            5, 7, 0x85, 2, 0x19, 4, 0x29, 6, 0x75, 1, 0x95, 3, 0x81, 2
        });
        pressed.Clear();
        Check(shared, pressed, new byte[] { 1, 1 }, 0x90001);
        Check(shared, pressed, new byte[] { 2, 4 }, 0x90001, 0x70006);
        Check(shared, pressed, new byte[] { 1, 0 }, 0x70006);
        if (shared.Decode(new byte[] { 3, 1 }, pressed, axes) || !pressed.SetEquals(new uint[] { 0x70006 }))
            throw new Exception("Unknown report changed the pressed keys.");
        // Reusing the USB buffer must not read stale bytes past the returned length.
        axes.Clear();
        if (!mouse.Decode(new byte[] { 0, 3, 99 }, pressed, axes, 2) || axes[0x10031] != 0)
            throw new Exception("Short read left stale Y data.");
    }

    static int Main()
    {
        try { AlloyFps(); OtherLayouts(); Console.WriteLine("HID input tests passed."); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
