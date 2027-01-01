using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

class Field { public int Id, Bit, Size, Count, Min; public uint Page; public bool Array; public List<uint> Usages = new List<uint>(); public uint First, Last;
    public readonly Predicate<uint> Matches;
    public Field() { Matches = Contains; }
    bool Contains(uint u)
    {
        if (Array) return u >> 16 == Page;
        for (int i = 0; i < Count; ++i) if (Usage(i) == u) return true;
        return false;
    }
    public uint Usage(int i) { return Usages.Count > 0 ? Usages[Math.Min(i, Usages.Count - 1)] : First + (uint)i; } }

class Layout
{
    public readonly List<Field> Fields = new List<Field>(); public bool HasIds;

    struct UsageRange { public uint First, Last; }

    // A single variable Input can combine ranges, e.g. E0..E7 then 00..67 on the Alloy FPS.
    // Expand only the controls consumed by this Input, after its Report Count is known.
    static void AddVariableUsages(Field field, List<UsageRange> ranges)
    {
        foreach (var range in ranges)
        {
            if (range.First > range.Last || (range.First >> 16) != (range.Last >> 16)) continue;
            for (uint offset = 0; offset <= range.Last - range.First; offset++)
            {
                if (field.Usages.Count >= field.Count) return;
                field.Usages.Add(range.First + offset);
            }
        }
        // Some mice declare buttons 1..3 but send five. Windows counts on past the end of the range.
        if (field.Usages.Count > 0 && field.Usages.Last() == field.Last) while (field.Usages.Count < field.Count) field.Usages.Add(field.Usages.Last() + 1);
    }

    public Layout(byte[] d)
    {
        uint page = 0, first = 0, last = 0; int size = 0, count = 0, id = 0, min = 0; var ranges = new List<UsageRange>(); var bits = new Dictionary<int, int>(); var saved = new Stack<int[]>();
        for (int i = 0; i < d.Length;)
        {
            int head = d[i], n = head & 3; if (n == 3) n = 4; if (head == 0xfe) { i += 3 + d[i + 1]; continue; }
            uint v = 0; for (int k = 0; k < n && i + 1 + k < d.Length; k++) v |= (uint)d[i + 1 + k] << 8 * k;
            int signed = n == 1 ? (sbyte)v : n == 2 ? (short)v : (int)v; i += 1 + n;
            switch (head & 0xfc)
            {
                case 0x04: page = v; break;
                case 0x14: min = signed; break;
                case 0x74: size = (int)v; break;
                case 0x84: id = (int)v; HasIds = true; break;
                case 0x94: count = (int)v; break;
                case 0xa4: saved.Push(new[] { (int)page, min, size, id, count }); break;
                case 0xb4: { var s = saved.Pop(); page = (uint)s[0]; min = s[1]; size = s[2]; id = s[3]; count = s[4]; break; }
                case 0x08:
                    uint usage = n == 4 ? v : page << 16 | v;
                    ranges.Add(new UsageRange { First = usage, Last = usage }); break;
                case 0x18: first = n == 4 ? v : page << 16 | v; break;
                case 0x28:
                    last = n == 4 ? v : page << 16 | v;
                    ranges.Add(new UsageRange { First = first, Last = last }); break;
                case 0x80:
                    int at; bits.TryGetValue(id, out at);
                    if ((v & 1) == 0)
                    {
                        var field = new Field { Id = id, Bit = at, Size = size, Count = count, Min = min, Page = page, Array = (v & 2) == 0, First = first, Last = last };
                        if (!field.Array) AddVariableUsages(field, ranges);
                        Fields.Add(field);
                    }
                    bits[id] = at + size * count; ranges.Clear(); first = last = 0; break;
                case 0x90: case 0xb0: case 0xa0: case 0xc0: ranges.Clear(); first = last = 0; break;
            }
        }
    }

    internal static int Read(byte[] r, int length, int bit, int size, bool signed)
    {
        // HID axes are usually byte-aligned. Always use the actual USB read
        // length, even when the reusable backing array has stale data.
        int pos = bit >> 3;
        if (pos >= length) return 0;
        if (size == 1) {
            int value=(r[pos] >> (bit & 7)) & 1;
            return signed ? -value : value;
        }
        if ((bit & 7) == 0) {
            if (size == 8) return signed ? (int)(sbyte)r[pos] : r[pos];
            if (size == 16 && pos+1 < length) {
                int value = r[pos] | r[pos+1] << 8;
                return signed ? (int)(short)value : value;
            }
            if (size == 32 && pos+3 < length)
                return r[pos] | r[pos+1] << 8 | r[pos+2] << 16 | r[pos+3] << 24;
        }
        long v = 0; for (int i = 0; i < size; i++) { int b = bit + i; if (b >> 3 < length && (r[b >> 3] >> (b & 7) & 1) != 0) v |= 1L << i; }
        if (signed && size < 32 && (v >> size - 1 & 1) != 0) v -= 1L << size;
        return (int)v;
    }

    public bool Decode(byte[] r, HashSet<uint> pressed, Dictionary<uint, int> axes)
    {
        return Decode(r, pressed, axes, r.Length);
    }

    public bool Decode(byte[] r, HashSet<uint> pressed, Dictionary<uint, int> axes, int length)
    {
        if (length <= 0 || length > r.Length) return false;
        int id = HasIds ? r[0] : 0, skip = HasIds ? 8 : 0;
        bool found = false;
        foreach (var f in Fields)
        {
            if (f.Id != id) continue;
            found = true;
            if (pressed.Count > 0) pressed.RemoveWhere(f.Matches);
        }
        if (!found) return false;
        foreach (var f in Fields)
        {
            if (f.Id != id) continue;
            for (int i = 0; i < f.Count; i++)
            {
                int v = Read(r, length, skip + f.Bit + i * f.Size, f.Size, f.Min < 0);
                if (f.Array) { if (v - f.Min + f.First <= f.Last && v > 0) pressed.Add(f.First + (uint)(v - f.Min)); }
                else if (f.Size == 1) { if (v != 0) pressed.Add(f.Usage(i)); }
                else axes[f.Usage(i)] = v;
            }
        }
        return true;
    }
}

class Lamps
{
    const byte Page = 0x05, Leds = 0x08, Report = 0x85, Output = 0x91;
    readonly IntPtr face; readonly int number, report;
    Lamps(IntPtr face, int number, int report) { this.face = face; this.number = number; this.report = report; }

    public static Lamps Find(IntPtr face, int number, byte[] d)
    {
        int report = 0; bool leds = false;
        for (int i = 0; i < d.Length; i += 1 + ((d[i] & 3) == 3 ? 4 : d[i] & 3))
        {
            if (d[i] == Report) report = d[i + 1]; else if (d[i] == Page) leds = d[i + 1] == Leds; else if (d[i] == Output && leds) return new Lamps(face, number, report);
        }
        return null;
    }

    public bool Light(int flags)
    {
        var hid = (byte)((flags & 2) >> 1 | (flags & 4) >> 1 | (flags & 1) << 2);
        return UsbDevice.Tell(face, 0x21, 0x09, 0x200 | report, number, report == 0 ? new[] { hid } : new[] { (byte)report, hid });
    }
}

class Pipe
{
    public IntPtr Face; public byte Endpoint; public int Size; public Layout Layout;
    public volatile bool Attached;
    public readonly HashSet<uint> Delivered = new HashSet<uint>();
    public HashSet<uint> Pressed = new HashSet<uint>(), Next = new HashSet<uint>();
    public readonly Dictionary<uint, int> Axes = new Dictionary<uint, int>();
}

class SeatInput
{
    const string Letters = "\x1e\x30\x2e\x20\x12\x21\x22\x23\x17\x24\x25\x26\x32\x31\x18\x19\x10\x13\x1f\x14\x16\x2f\x11\x2d\x15\x2c";
    const string Rest = "\x02\x03\x04\x05\x06\x07\x08\x09\x0a\x0b\x1c\x01\x0e\x0f\x39\x0c\x0d\x1a\x1b\x2b\x2b\x27\x28\x29\x33\x34\x35\x3a";
    static readonly int[] Upper = { 0x3b, 0x3c, 0x3d, 0x3e, 0x3f, 0x40, 0x41, 0x42, 0x43, 0x44, 0x57, 0x58, 0xe037, 0x46, 0, 0xe052, 0xe047, 0xe049, 0xe053, 0xe04f, 0xe051, 0xe04d, 0xe04b, 0xe050, 0xe048,
        0x45, 0xe035, 0x37, 0x4a, 0x4e, 0xe01c, 0x4f, 0x50, 0x51, 0x4b, 0x4c, 0x4d, 0x47, 0x48, 0x49, 0x52, 0x53, 0x56, 0xe05d };
    static readonly int[] Modifiers = { 0x1d, 0x2a, 0x38, 0xe05b, 0xe01d, 0x36, 0xe038, 0xe05c };
    const int Down = 0x8000, Move = 0x0800, Vertical = 0x0200, Horizontal = 0x0400, Extended = 0x100, RepeatAfter = 500, RepeatEvery = 33;
    static readonly int[] Buttons = { 0x1000, 0x2000, 0x4000, 0x0001, 0x0002 };
    const uint X = 0x10030, Y = 0x10031, Wheel = 0x10038, Pan = 0xc0238;

    // One dispatch boundary for USB reports, timer callbacks and focus changes.
    // USB reads are outside it. Odd generations belong to the shared controls.
    static readonly object sending = new object();
    static readonly List<SeatInput> attached = new List<SeatInput>();
    static readonly Dictionary<int,int> owners = new Dictionary<int,int>();
    static volatile int generation;
    readonly Dictionary<byte,HashSet<uint>> disconnected = new Dictionary<byte,HashSet<uint>>();
    readonly Func<int,int,int,int> keyEvent, mouseEvent;
    readonly Func<int,int> wheelEvent;
    List<Pipe> pipes;
    readonly string id, log; long sent, refused; int seen; readonly Timer repeat; int held, repeatFrom;
    readonly object indicators = new object();
    readonly SeatLink.Lights light;
    Lamps lamps;

    public SeatInput(string id, string log) : this(SeatLink.LinkKey,SeatLink.LinkMouse,SeatLink.LinkWheel)
    {
        this.id = id; this.log = log;
        // The native callback may outlive this particular USB connection.
        light = flags => {
            lock (indicators) if (lamps != null)
                Note("lights " + flags + (lamps.Light(flags) ? "" : " refused " + Marshal.GetLastWin32Error()));
        };
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
    }

    internal SeatInput(Func<int,int,int,int> key, Func<int,int,int,int> mouse, Func<int,int> wheel)
    {
        keyEvent = key; mouseEvent = mouse; wheelEvent = wheel;
        repeat = new Timer(Repeat);
    }

    internal void Repeat(object unused)
    {
        // Timer.Change does not cancel callbacks that are already queued.
        lock (sending) if (held != 0 && (generation & 1) == 0 && unchecked(Environment.TickCount-repeatFrom) >= 0)
            Count(keyEvent(held, 1, 1));
    }

    public static void SetTakeover(bool active)
    {
        lock (sending) {
            if (((generation & 1) != 0) == active) return;
            ++generation;
            if (active) foreach (var device in attached) device.Release();
        }
    }

    internal void Attach(List<Pipe> opened)
    {
        lock (sending) {
            pipes = opened;
            foreach (var p in pipes) {
                // A reconnect may immediately report controls still held at unplug.
                HashSet<uint> previous;
                if (disconnected.TryGetValue(p.Endpoint,out previous)) p.Pressed.UnionWith(previous);
                p.Attached = true;
            }
            disconnected.Clear();
            attached.Add(this);
        }
    }

    void Release()
    {
        held = 0; repeat.Change(-1,-1);
        foreach (var p in pipes) {
            foreach (var u in p.Delivered) Change(u,false);
            p.Delivered.Clear();
        }
    }

    internal void Detach()
    {
        lock (sending) {
            if (pipes == null) return;
            attached.Remove(this);
            foreach (var p in pipes) {
                p.Attached = false;
                if (p.Pressed.Count!=0) disconnected[p.Endpoint] = p.Pressed;
            }
            Release();
            pipes = null;
        }
    }

    void Note(string s) { File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n"); }
    bool Count(int ok) { if (ok != 0) { sent++; return true; } refused++; return false; }

    static int Scan(uint usage)
    {
        int u = (int)(usage & 0xffff); if (usage >> 16 != 7) return 0;
        return u >= 4 && u < 30 ? Letters[u - 4] : u >= 30 && u < 0x3a ? Rest[u - 30] : u >= 0x3a && u < 0x3a + Upper.Length ? Upper[u - 0x3a] : u >= 0xe0 && u <= 0xe7 ? Modifiers[u - 0xe0] : 0;
    }

    bool Change(uint usage, bool down)
    {
        // Multiple interfaces can describe the same control. Use positive
        // scan codes and negative mouse flags to keep the two namespaces apart.
        int control;
        if (usage >> 16 == 9) {
            int b = (int)(usage & 0xffff) - 1; if (b < 0 || b >= Buttons.Length) return false;
            control = -Buttons[b];
        } else {
            int scan = Scan(usage); if (scan == 0) return false;
            control = scan & 0xff | (scan > 0xff ? Extended : 0);
        }
        int count; owners.TryGetValue(control,out count);
        if (down && count > 0) { owners[control] = count+1; return true; }
        if (!down) {
            if (held == control) { held = 0; repeat.Change(-1,-1); }
            if (count > 1) { owners[control] = count-1; return true; }
            if (!owners.Remove(control)) return false;
        }
        bool ok = Count(control < 0 ? mouseEvent(-control | (down ? Down : 0),0,0) : keyEvent(control,down ? 1 : 0,0));
        if (ok && down) {
            owners[control] = 1;
            if (control > 0 && (usage & 0xffff) < 0xe0) {
                held = control; repeatFrom = unchecked(Environment.TickCount+RepeatAfter);
                repeat.Change(RepeatAfter,RepeatEvery);
            }
        }
        return ok;
    }

    static int Turn(int steps) { var v = Math.Max(-255, Math.Min(255, steps * 120)); return v >= 0 ? v : Extended | v & 0xff; }

    static int Take(Dictionary<uint, int> axes, uint usage) { int v; axes.TryGetValue(usage, out v); return v; }

    internal bool Apply(Pipe p, byte[] report, int length)
    {
        int readAt = generation;
        lock (sending) {
            if (!p.Attached) return false;
            var before = p.Pressed; var now = p.Next; now.Clear();
            // Only a multi-report receiver has pressed state from another ID.
            if (p.Layout.HasIds) foreach (var u in before) now.Add(u);
            var axes = p.Axes; axes.Clear();
            if (!p.Layout.Decode(report,now,axes,length)) return false;
            p.Next = before; p.Pressed = now;
            // Drain and track physical state even during takeover. Never replay
            // a held key or send its eventual up unless we sent its down.
            if ((readAt & 1) != 0 || readAt != generation) return false;
            int x = Take(axes,X), y = Take(axes,Y), wheel = Take(axes,Wheel), pan = Take(axes,Pan);
            if (x != 0 || y != 0) Count(mouseEvent(Move,x,y));
            foreach (var u in before) if (!now.Contains(u) && p.Delivered.Remove(u)) Change(u,false);
            // Modifiers precede letters in the same report. No per-packet sorting.
            foreach (var u in now) if ((u & 0xffff) >= 0xe0 && !before.Contains(u) && Change(u,true)) p.Delivered.Add(u);
            foreach (var u in now) if ((u & 0xffff) < 0xe0 && !before.Contains(u) && Change(u,true)) p.Delivered.Add(u);
            if (wheel != 0) Count(wheelEvent(Vertical | Turn(wheel)));
            if (pan != 0) Count(wheelEvent(Horizontal | Turn(pan)));
            return true;
        }
    }

    List<Pipe> Describe(IntPtr first, out Lamps found)
    {
        found = null;
        var faces = new Dictionary<int, IntPtr>(); var face = first; UsbDevice.FaceInfo about;
        for (byte i = 0; ; i++) { if (UsbDevice.WinUsb_QueryInterfaceSettings(face, 0, out about)) faces[about.Number] = face; if (!UsbDevice.WinUsb_GetAssociatedInterface(first, i, out face)) break; }
        var c = new byte[4096]; int length; UsbDevice.Check(UsbDevice.WinUsb_GetDescriptor(first, 2, 0, 0, c, c.Length, out length), "configuration"); var pipes = new List<Pipe>(); int number = 0, hid = 0; bool isHid = false;
        for (int i = 0; i + 1 < length && c[i] > 0; i += c[i])
        {
            if (c[i + 1] == 4) { number = c[i + 2]; isHid = c[i + 5] == 3 && faces.ContainsKey(number); hid = 0; }
            else if (c[i + 1] == 0x21 && isHid) hid = c[i + 7] | c[i + 8] << 8;
            else if (c[i + 1] == 5 && isHid && (c[i + 2] & 0x80) != 0 && (c[i + 3] & 3) == 3)
            {
                var f = faces[number]; UsbDevice.Ask(f, 0x21, 0x0a, 0, number, 0); UsbDevice.Ask(f, 0x21, 0x0b, 1, number, 0);
                var d = UsbDevice.Ask(f, 0x81, 6, 0x2200, number, hid); if (d == null) { Note("interface " + number + " gave no report descriptor"); continue; }
                found = found ?? Lamps.Find(f, number, d); Note("interface " + number + " endpoint " + (c[i + 2] & 15) + " report " + BitConverter.ToString(d).Replace("-", ""));
                pipes.Add(new Pipe { Face = f, Endpoint = c[i + 2], Size = (c[i + 4] | c[i + 5] << 8) & 0x7ff, Layout = new Layout(d) });
            }
        }
        return pipes;
    }

    string Read(Pipe p)
    {
        var b = new byte[p.Size]; int n;
        while (p.Attached && UsbDevice.WinUsb_ReadPipe(p.Face, p.Endpoint, b, b.Length, out n, IntPtr.Zero))
        {
            if (Apply(p,b,n)) Presence.Seen();
            if (seen == 0 && Interlocked.Increment(ref seen) == 1) Note("receiving input");
        }
        return "endpoint " + (p.Endpoint & 15) + " error " + Marshal.GetLastWin32Error();
    }

    void Hold()
    {
        using (var file = UsbDevice.Open(id))
        {
            IntPtr first; UsbDevice.Check(UsbDevice.WinUsb_Initialize(file, out first), "WinUsb_Initialize");
            Lamps found; var pipes = Describe(first,out found);
            Note("holding " + id + ", " + pipes.Count + " interfaces");
            string why = null; var over = new ManualResetEvent(pipes.Count == 0);
            var readers = pipes.Select(p => new Thread(() => { var e = Read(p); Interlocked.CompareExchange(ref why, e, null); over.Set(); }) { IsBackground = true, Priority = ThreadPriority.Highest }).ToList();
            Attach(pipes);
            try {
                readers.ForEach(t => t.Start());
                lock (indicators) lamps = found;
                if (found != null) SeatLink.LinkLights(light);
                over.WaitOne();
            } finally {
                Detach();
                lock (indicators) lamps = null;
                foreach (var p in pipes) UsbDevice.WinUsb_AbortPipe(p.Face, p.Endpoint);
                readers.ForEach(t => { if (t.IsAlive) t.Join(1000); });
                UsbDevice.WinUsb_Free(first);
            }
            throw new IOException(why ?? "no keyboard or mouse inside");
        }
    }

    void Run()
    {
        while (true)
        {
            try { Hold(); }
            catch (Exception e) { Note(e.Message + "; sent " + sent + " refused " + refused); }
            Thread.Sleep(1000);
        }
    }
}
