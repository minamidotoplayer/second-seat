using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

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

    static void CheckBits()
    {
        var random = new Random(23);
        var report = new byte[11];
        int checkedFields=0;
        for (int n=0;n<3;n++) {
            random.NextBytes(report);
            for (int limit=0;limit<=report.Length;++limit)
            for (int bit=0;bit<=report.Length*8;++bit)
            for (int size=1;size<=32;++size)
            foreach (bool signed in new[]{false,true}) {
                int expected=0;
                for (int k=0;k<size && bit+k<limit*8;++k)
                    expected |= ((report[(bit+k)/8] >> ((bit+k)&7))&1) << k;
                if (signed) expected = (expected << (32-size)) >> (32-size);
                if(Layout.Read(report,limit,bit,size,signed)!=expected)
                    throw new Exception("Signed, unaligned or truncated HID field mismatch.");
                checkedFields++;
            }
        }
        Console.WriteLine("Compared {0} field values with the bit reader.",checkedFields);
    }

    static Pipe Keyboard()
    {
        return new Pipe { Endpoint=0x81, Layout = new Layout(new byte[] {
            5,7, 9,0xe1, 0x19,4, 0x29,5, 0x75,1, 0x95,3, 0x81,2 // Shift, A, B
        }) };
    }

    static Pipe Mouse()
    {
        return new Pipe { Endpoint=0x82, Layout = new Layout(new byte[] {
            5,9, 0x19,1, 0x29,8, 0x75,1, 0x95,8, 0x81,2,
            5,1, 9,0x30, 9,0x31, 9,0x38, 0x15,0x81, 0x75,8, 0x95,3, 0x81,6
        }) };
    }

    static void Expect(List<string> events, params string[] expected)
    {
        if (!events.OrderBy(e=>e).SequenceEqual(expected.OrderBy(e=>e)))
            throw new Exception("Dedicated input expected [" + string.Join(", ",expected) +
                "], got [" + string.Join(", ",events) + "]");
        events.Clear();
    }

    static void Takeover()
    {
        // No real USB, RDP or desktop calls. Simulate two independent readers.
        var events = new List<string>();
        Func<int,int,int,int> key = (k,d,r) => { events.Add("key "+k+" "+d+" "+r); return 1; };
        Func<int,int,int,int> mouse = (f,x,y) => { events.Add("mouse "+f+" "+x+" "+y); return 1; };
        Func<int,int> wheel = f => { events.Add("wheel "+f); return 1; };
        var left = new SeatInput(key,mouse,wheel);
        var right = new SeatInput(key,mouse,wheel);
        var keys = Keyboard(); var pointer = Mouse();
        left.Attach(new List<Pipe>{keys}); right.Attach(new List<Pipe>{pointer});
        try {
            left.Apply(keys,new byte[]{3},1);
            right.Apply(pointer,new byte[]{1,0,0,0},4);
            Expect(events,"key 42 1 0","key 30 1 0","mouse 36864 0 0");
            SeatInput.SetTakeover(true);
            SeatInput.SetTakeover(true);
            left.Repeat(null); // A queued callback must not reassert A.
            Expect(events,"key 42 0 0","key 30 0 0","mouse 4096 0 0");
            left.Apply(keys,new byte[]{7},1);
            right.Apply(pointer,new byte[]{3,12,4,1},4);
            SeatInput.SetTakeover(false);
            left.Apply(keys,new byte[]{7},1);
            right.Apply(pointer,new byte[]{3,0,0,0},4);
            left.Apply(keys,new byte[]{0},1);
            right.Apply(pointer,new byte[]{0,0,0,0},4);
            Expect(events);
            left.Apply(keys,new byte[]{4},1);
            left.Repeat(null); // A stale timer must not repeat the new key early.
            right.Apply(pointer,new byte[]{2,7,3,1},4);
            Expect(events,"key 48 1 0","mouse 40960 0 0","mouse 2048 7 3","wheel 632");
            right.Detach();
            SeatInput.SetTakeover(true);
            left.Detach();
            Expect(events,"mouse 8192 0 0","key 48 0 0");
            var old = keys;
            keys = Keyboard(); left.Attach(new List<Pipe>{keys});
            left.Apply(old,new byte[]{3},1); // A retired reader finishes late.
            left.Apply(keys,new byte[]{6},1);
            left.Detach();
            SeatInput.SetTakeover(false);
            keys = Keyboard(); left.Attach(new List<Pipe>{keys});
            left.Apply(keys,new byte[]{6},1);
            left.Apply(keys,new byte[]{0},1);
            Expect(events);
            left.Apply(keys,new byte[]{2},1);
            left.Detach();
            left.Repeat(null);
            Expect(events,"key 30 1 0","key 30 0 0");
        } finally {
            left.Detach(); right.Detach(); SeatInput.SetTakeover(false);
        }
        Console.WriteLine("Dedicated input handoff and reconnect passed.");
    }

    static void ConcurrentTakeover()
    {
        int downs=0, ups=0, moves=0;
        Func<int,int,int,int> mouse = (f,x,y) => {
            if (f==0x800) ++moves;
            else if ((f & 0x8000)!=0) ++downs;
            else ++ups;
            return 1;
        };
        var a = new SeatInput(null,mouse,null);
        var b = new SeatInput(null,mouse,null);
        var first=Mouse(); var second=Mouse();
        a.Attach(new List<Pipe>{first}); b.Attach(new List<Pipe>{second});
        var held=new byte[]{1,1,0,0};
        var clear=new byte[4];
        try {
            // Both interfaces report the same button. Lifting one must not
            // release the other, and takeover must produce exactly one up.
            a.Apply(first,held,4); b.Apply(second,held,4);
            a.Apply(first,clear,4);
            if (downs!=1 || ups!=0) throw new Exception("Duplicate button ownership.");
            SeatInput.SetTakeover(true);
            if (ups!=1) throw new Exception("Missing button release.");
            SeatInput.SetTakeover(false);
            using (var send = new AutoResetEvent(false))
            using (var done = new AutoResetEvent(false)) {
                var reader = new Thread(() => {
                    for (int i=0;i<100;++i) {
                        if (!send.WaitOne(3000)) return;
                        for (int j=0;j<20;++j) a.Apply(first,held,4);
                        done.Set();
                    }
                }) { IsBackground=true };
                reader.Start();
                for (int i=0;i<100;++i) {
                    a.Apply(first,clear,4);
                    send.Set();
                    SeatInput.SetTakeover(true);
                    int atSwitch=moves;
                    if (!done.WaitOne(3000) || moves!=atSwitch || downs!=ups)
                        throw new Exception("Dedicated event leaked across handoff.");
                    SeatInput.SetTakeover(false);
                    a.Apply(first,held,4);
                    if (downs!=ups || moves!=atSwitch+1) throw new Exception("Replayed held button.");
                }
                if (!reader.Join(3000)) throw new Exception("Reader blocked.");
            }
        } finally {
            a.Detach(); b.Detach(); SeatInput.SetTakeover(false);
        }
        Console.WriteLine("Concurrent USB report simulation passed (100 switches).");
    }

    static int Main()
    {
        try { AlloyFps(); OtherLayouts(); CheckBits(); Takeover(); ConcurrentTakeover(); Console.WriteLine("HID input tests passed."); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
