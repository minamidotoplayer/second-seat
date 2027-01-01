using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Track only state needed to release pressed controls on a focus change.
sealed class SharedButtons
{
    readonly Action<int,int,int> key, mouse;
    readonly HashSet<int> held = new HashSet<int>();
    readonly int[] flags = { 0x1000, 0x2000, 0x4000, 1, 2 };
    int buttons;
    public SharedButtons(Action<int,int,int> key, Action<int,int,int> mouse) { this.key = key; this.mouse = mouse; }
    public static int Scan(long data) { return (int)(data >> 16) & 0x1ff; }
    public void Key(int scan, bool down)
    {
        if ((scan & 255) == 0) return;
        if (down) key(scan, 1, held.Add(scan) ? 0 : 1);
        else if (held.Remove(scan)) key(scan, 0, 0);
    }
    public void Buttons(int mask)
    {
        for (int i = 0; i < flags.Length; ++i)
        {
            int pressed = 1 << (i * 2);
            if ((mask & pressed) != 0 && (buttons & pressed) == 0) { buttons |= pressed; mouse(flags[i] | 0x8000, 0, 0); }
            if ((mask & (pressed << 1)) != 0 && (buttons & pressed) != 0) { buttons &= ~pressed; mouse(flags[i], 0, 0); }
        }
    }
    public void Release()
    {
        foreach (int scan in held) key(scan, 0, 0);
        held.Clear(); Buttons(0x2aa);
    }
}

// One focusable input surface in the owner's session. No background keyboard
// listener. The hotkey remains registered while the seat is open.
sealed class SharedInput : Form
{
    [StructLayout(LayoutKind.Sequential)] struct Raw { public ushort Page, Usage; public int Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr w, int id, uint mode, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr w, int id);
    [DllImport("user32")] static extern bool RegisterRawInputDevices(Raw[] devices, int count, int size);
    [DllImport("user32")] static extern uint GetRawInputData(IntPtr h, uint what, byte[] bytes, ref uint n, uint header);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowW(string cls,string title);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
    [DllImport("user32")] static extern bool ClipCursor(ref Box r);
    [DllImport("user32", EntryPoint="ClipCursor")] static extern bool Unclip(IntPtr none);
    [DllImport("user32")] static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr dpi);

    public const string Shortcut = "Ctrl + Alt + F10";
    // Both the panel and tray find the borderless input surface by this name.
    internal const string Title = "Second Seat input";
    static SharedInput current;
    readonly Label caption = new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter };
    readonly System.Windows.Forms.Timer timeout = new System.Windows.Forms.Timer { Interval=6000 };
    // Hand the tray's foreground permission only to our installed input process.
    public static void AllowFromTray()
    {
        uint pid;
        var window = FindWindowW(null,Title);
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window,out pid)==0) return;
        try {
            using (var proc = System.Diagnostics.Process.GetProcessById((int)pid))
                if (string.Equals(proc.MainModule.FileName,System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))
                    AllowSetForegroundWindow(pid);
        } catch (Exception) { } // The link may have closed.
    }
    readonly SharedButtons pressed = new SharedButtons((k,d,r) => SeatLink.LinkKey(k,d,r), (f,x,y) => SeatLink.LinkMouse(f,x,y));
    readonly byte[] data = new byte[64];
    IntPtr previous;
    Point home;
    bool active, registered;
    public static void Start()
    {
        if (Volatile.Read(ref current) != null) return;
        var thread = new Thread(() => {
            SetProcessDpiAwarenessContext((IntPtr)(-4));
            using (var form = new SharedInput()) {
                form.registered = RegisterHotKey(form.Handle, 1, 0x4003, (uint)Keys.F10);
                Volatile.Write(ref current,form);
                if (!form.registered) MessageBox.Show(L10n.F("{0} is in use. Choose {1} in the Second Seat tray menu. Alt + Tab returns control.",
                    Shortcut,L10n.T("Control seat 2")), "Second Seat");
                Application.Run();
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
    }
    // The link process is exiting. Marshal cleanup to the input thread so
    // raw input, clipping and pressed state are released in the right order.
    public static void Stop()
    {
        var form = Interlocked.Exchange(ref current,null);
        if (form == null || !form.IsHandleCreated) return;
        try {
            form.Invoke((Action)(() => {
                form.Return(false);
                Application.ExitThread();
            }));
        } catch (InvalidOperationException) { } // Already closing.
    }

    public static void Switch()
    {
        var form = Volatile.Read(ref current);
        if (form == null || !form.IsHandleCreated) return;
        try { form.BeginInvoke((Action)form.Toggle); } catch (InvalidOperationException) { }
    }
    SharedInput()
    {
        Text = Title; StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        BackColor = Color.FromArgb(29,35,41); ForeColor = Color.White;
        Font = new Font("Segoe UI Semibold", 10);
        ClientSize = new Size(425,38);
        caption.ForeColor=ForeColor; Controls.Add(caption);
        caption.Click+=(s,e)=>{ if (!active && GetForegroundWindow()==Handle) Take(); };
        timeout.Tick+=(s,e)=>{ timeout.Stop(); if (!active) Hide(); };
        Disposed+=(s,e)=>timeout.Dispose();
        Controls.Add(new Panel { Dock = DockStyle.Left, Width = 5, BackColor = Color.FromArgb(255,115,57) });
    }
    bool MouseOnly(bool take)
    {
        // NOLEGACY only while focused. Never use INPUTSINK.
        var raw = new Raw { Page = 1, Usage = 2, Flags = take ? 0x30 : 1, Target = take ? Handle : IntPtr.Zero };
        return RegisterRawInputDevices(new[]{raw},1,Marshal.SizeOf(typeof(Raw)));
    }
    // The viewer may already be on the former primary while the shell is
    // still processing a display change. Keep control and capture off it.
    internal static Rectangle OwnerArea()
    {
        var screen=Screen.PrimaryScreen;
        var viewer=FindWindowW("SeatLabView","Second Seat view");
        if (viewer!=IntPtr.Zero && screen!=null && Screen.FromHandle(viewer).DeviceName==screen.DeviceName)
            foreach(var other in Screen.AllScreens) if(!other.Primary)return other.WorkingArea;
        return screen==null ? SystemInformation.WorkingArea : screen.WorkingArea;
    }
    void Toggle()
    {
        if (active) { Return(true); return; }
        if (Visible) { timeout.Stop(); Hide(); return; }
        previous = GetForegroundWindow(); home = Cursor.Position;
        var area = OwnerArea();
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + 8);
        L10n.Reload();
        caption.Text=L10n.T("Click to control seat 2");
        caption.Cursor=Cursors.Hand;
        Show(); Activate(); SetForegroundWindow(Handle);
        if (GetForegroundWindow()==Handle) Take();
        else timeout.Start();
    }
    void Take()
    {
        if (active || GetForegroundWindow()!=Handle) return;
        timeout.Stop();
        if (!MouseOnly(true)) { Hide(); return; }
        caption.Text=L10n.F("Controlling seat 2     /     {0} to return",registered ? Shortcut : "Alt + Tab");
        caption.Cursor=Cursors.Default;
        var box = new Box { Left = Left + 1, Right = Left + 2, Top = Top + 1, Bottom = Top + 2 };
        if (!ClipCursor(ref box)) { MouseOnly(false); Hide(); return; }
        // Only mute dedicated input after the user actually has control.
        SeatInput.SetTakeover(true);
        active = true;
        Cursor.Hide();
    }
    void Return(bool restore)
    {
        if (!active) return;
        active = false;
        Unclip(IntPtr.Zero); MouseOnly(false); Cursor.Show(); Cursor.Position = home;
        try { pressed.Release(); }
        finally { SeatInput.SetTakeover(false); }
        if (restore && previous != IntPtr.Zero) SetForegroundWindow(previous);
        Hide();
    }
    protected override void OnDeactivate(EventArgs e) { Return(false); base.OnDeactivate(e); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; if (active) Return(true); else Hide(); }
        base.OnFormClosing(e);
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        Return(false);
        if (registered) UnregisterHotKey(Handle,1);
        base.OnHandleDestroyed(e);
    }
    void ReadMouse(IntPtr handle)
    {
        uint n = (uint)data.Length;
        const int offset = 24; // x64 RAWINPUTHEADER
        if (GetRawInputData(handle,0x10000003,data,ref n,offset) != offset + 24 || BitConverter.ToInt32(data,0) != 0) return;
        if ((data[offset] & 1) == 0) {
            int x = BitConverter.ToInt32(data,offset+12), y = BitConverter.ToInt32(data,offset+16);
            if (x != 0 || y != 0) SeatLink.LinkMouse(0x800,x,y);
        }
        int flags = BitConverter.ToUInt16(data,offset+4);
        pressed.Buttons(flags);
        if ((flags & 0xc00) != 0) {
            int delta = BitConverter.ToInt16(data,offset+6);
            SeatLink.LinkWheel(((flags & 0x400) != 0 ? 0x200 : 0x400) | (delta & 0x1ff));
        }
    }
    protected override bool IsInputKey(Keys keyData) { return active || base.IsInputKey(keyData); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312 && m.WParam == (IntPtr)1) { Toggle(); return; }
        if (active && GetForegroundWindow() == Handle)
        {
            if (m.Msg == 0x20) { SetCursor(IntPtr.Zero); m.Result = (IntPtr)1; return; }
            if (m.Msg == 0xff && m.WParam == IntPtr.Zero) { ReadMouse(m.LParam); Presence.Seen(); }
            if (m.Msg == 0x100 || m.Msg == 0x101 || m.Msg == 0x104 || m.Msg == 0x105)
            {
                if (!registered && m.WParam == (IntPtr)Keys.F10 && (ModifierKeys & (Keys.Control | Keys.Alt)) == (Keys.Control | Keys.Alt)) { Return(true); return; }
                if (m.WParam == (IntPtr)Keys.Tab && (ModifierKeys & Keys.Alt) != 0) { Return(true); return; }
                pressed.Key(SharedButtons.Scan(m.LParam.ToInt64()), (m.Msg & 1) == 0);
                Presence.Seen(); return;
            }
        }
        base.WndProc(ref m);
    }
}
