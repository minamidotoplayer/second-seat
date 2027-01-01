using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// The menu uses the native notification-area keyboard and focus behavior.
sealed class SeatMenu : ContextMenuStrip
{
    static readonly Font standard = new Font("Segoe UI Semibold",10), chinese = new Font("Microsoft YaHei UI",10);
    internal void UpdateFont() { Font = L10n.Zh ? chinese : standard; }

    internal SeatMenu(ToolStripMenuItem state, ToolStripMenuItem action, ToolStripMenuItem release, ToolStripMenuItem settings)
    {
        ShowImageMargin = false;
        UpdateFont();
        Padding = new Padding(6);
        if (!SystemInformation.HighContrast) Renderer = new PaintMenu();
        Items.AddRange(new ToolStripItem[] { state, new ToolStripSeparator(), action, release, settings });
        foreach (ToolStripMenuItem entry in new[] { state, action, release, settings })
            entry.Padding = new Padding(24, 8, 24, 8);
    }

    internal void Extra(params ToolStripMenuItem[] items)
    {
        foreach (var item in items) {
            item.Padding=new Padding(24,8,24,8);
            Items.Insert(Items.Count-1,item);
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Explorer owns the notification icon. Keep our menu on the owner
        // display if Explorer still uses a previous screen configuration.
        var area=SharedInput.OwnerArea();
        if (area.IntersectsWith(Bounds)) return;
        Location=new Point(Math.Max(area.Left,area.Right-Width-6),Math.Max(area.Top,area.Bottom-Height-6));
    }

    sealed class PaintMenu : ToolStripRenderer
    {
        static readonly Color paper = Color.FromArgb(29,35,41), accent = Color.FromArgb(255,123,65);
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(paper); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var line = new Pen(Color.FromArgb(69,78,87))) e.Graphics.DrawRectangle(line,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Enabled && e.Item.Selected)
                using (var b = new SolidBrush(Color.FromArgb(55,64,72))) e.Graphics.FillRectangle(b,0,0,e.Item.Width,e.Item.Height);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var head = e.Item.Owner.Items[0] == e.Item;
            var symbol = e.Item.Tag as string;
            var text = head ? accent : e.Item.Enabled ? Color.WhiteSmoke : Color.FromArgb(155,164,170);
            var g = e.Graphics;
            int offset = (int)(35 * g.DpiX / 96f);
            var before = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(offset / 2f, e.Item.Height / 2f);
            g.ScaleTransform(g.DpiX / 96f, g.DpiY / 96f);
            using (var p = new Pen(text, 1.5f)) using (var b = new SolidBrush(text))
            {
                if (head) g.FillEllipse(b,-4,-4,8,8);
                else if (e.Item == e.Item.Owner.Items[2])
                {
                    if (symbol == "close") g.FillRectangle(b,-5,-5,10,10);
                    else g.FillPolygon(b, new[] {new Point(-4,-6),new Point(6,0),new Point(-4,6)});
                }
                else if (symbol == "release")
                {
                    g.DrawArc(p,-6,-6,12,12,0,290);
                    g.DrawLines(p,new[] {new Point(-1,-9),new Point(3,-5),new Point(-2,-3)});
                }
                else if (symbol == "stop") g.DrawRectangle(p, -5,-5,10,10);
                else if (symbol == "switch") { g.DrawLine(p,-7,-3,7,-3); g.DrawLine(p,7,3,-7,3); g.DrawLine(p,7,-3,4,-6); g.DrawLine(p,-7,3,-4,6); }
                else if (symbol == "desktop") { g.DrawRectangle(p,-7,-6,14,9); g.DrawLine(p,0,3,0,6); g.DrawLine(p,-4,6,4,6); }
                else
                    for (int i = -1; i <= 1; ++i) {
                        g.DrawLine(p,-7,i*5,7,i*5);
                        g.FillEllipse(b,i == 0 ? 1 : -5,i*5-2,4,4);
                    }
            }
            g.Restore(before);
            TextRenderer.DrawText(g, e.Text, e.TextFont, new Rectangle(offset,0,e.Item.Width-offset,e.Item.Height), text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var p = new Pen(Color.FromArgb(63,72,80))) e.Graphics.DrawLine(p,8,e.Item.Height/2,e.Item.Width-8,e.Item.Height/2);
        }
    }
}

class SeatTray : ApplicationContext
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    readonly NotifyIcon icon = new NotifyIcon { Visible = true }; readonly Control ui = new Control();
    readonly ToolStripMenuItem state = new ToolStripMenuItem { Enabled = false }, act = new ToolStripMenuItem();
    readonly ToolStripMenuItem release = new ToolStripMenuItem { Tag="release" }, settings = new ToolStripMenuItem();
    readonly ToolStripMenuItem stop = new ToolStripMenuItem { Tag="stop" }, swap = new ToolStripMenuItem { Tag="switch" },
        desktop = new ToolStripMenuItem { Tag="desktop" };
    readonly ToolStripMenuItem resume = new ToolStripMenuItem();
    readonly System.Windows.Forms.Timer blink = new System.Windows.Forms.Timer { Interval = 450 };
    Phase phase = Phase.Closed; bool lit = true, known; volatile StreamWriter service; readonly SeatPause pause = new SeatPause();
    string status = "";
    bool connected;

    SeatTray()
    {
        ui.CreateControl(); var handle = ui.Handle;
        var menu = new SeatMenu(state, act, release, settings);
        menu.Extra(swap,desktop,resume,stop);
        TranslateMenu();
        menu.Opening += (s,e) => {
            if (!L10n.Reload()) return;
            menu.UpdateFont();
            TranslateMenu();
            TranslateState();
        };
        resume.Click += (s,e) => Ask("resume-services");
        icon.ContextMenuStrip = menu;
        swap.Click += (s,e) => { SharedInput.AllowFromTray(); Ask("switch"); };
        desktop.Click += (s,e) => Ask("desktop");
        stop.Click += (s,e) => Manage(false);
        icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(icon, null); };
        act.Click += (s, e) => { if (service == null) Manage(true); else Ask(phase == Phase.Open || phase == Phase.Opening ? "close" : "open"); };
        release.Click += (s, e) => Ask("release");
        settings.Click += (s, e) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Files.Bin, "SecondSeat.exe")) { UseShellExecute = true, WorkingDirectory=Files.Bin }); }
            catch (System.ComponentModel.Win32Exception ex) { if (ex.NativeErrorCode != 1223) icon.ShowBalloonTip(5000, "Second Seat", L10n.F("Could not open the control panel. {0}",ex.Message), ToolTipIcon.Error); }
        };
        blink.Tick += (s, e) => { lit = !lit; Draw(); };
        Show(Phase.Failed, "The service is not responding"); new Thread(Listen) { IsBackground = true }.Start();
    }

    async void Manage(bool start)
    {
        try {
            stop.Enabled = act.Enabled = false;
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Files.Bin,"Setup.exe"), start ? "/start-service" : "/stop-service") { UseShellExecute=true })) {
                await System.Threading.Tasks.Task.Run(() => p.WaitForExit());
                if (p.ExitCode == 0 && !start) { icon.Visible=false; icon.Dispose(); ExitThread(); return; }
            }
        } catch (System.ComponentModel.Win32Exception e) {
            if (e.NativeErrorCode != 1223) icon.ShowBalloonTip(5000, "Second Seat", L10n.F("Could not manage the service. {0}",e.Message),ToolTipIcon.Error);
        }
        stop.Enabled = act.Enabled = true;
    }

    void Ask(string what) { try { var to = service; if (to != null) to.WriteLine(what); } catch (IOException) { } }

    void Listen()
    {
        while (true)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", SeatDoor.Name, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    pipe.Connect(3000); service = Pipes.Writer(pipe); var from = Pipes.Reader(pipe); string line;
                    while ((line = from.ReadLine()) != null) { var at = line.IndexOf('|'); var now = (Phase)Enum.Parse(typeof(Phase), line.Substring(0, at)); var text = line.Substring(at + 1); ui.BeginInvoke((Action)(() => { Show(now, text); known = true; })); }
                }
            }
            catch (IOException) { } catch (TimeoutException) { } catch (UnauthorizedAccessException) { }
            service = null; ui.BeginInvoke((Action)(() => { known = false; Show(Phase.Failed, "The service is not responding"); })); Thread.Sleep(2000);
        }
    }

    void TranslateMenu()
    {
        release.Text = L10n.T("Release devices");
        settings.Text = L10n.T("Open control panel");
        stop.Text = L10n.T("Stop service");
        stop.ToolTipText = L10n.T("Stop the service and release connected devices. Use the desktop shortcut to restart.");
        swap.Text = L10n.T("Control seat 2") + "    " + SharedInput.Shortcut;
        desktop.Text = L10n.T("Start desktop on seat 2");
        resume.Text = L10n.T("Resume user services");
    }

    // Keep the original status so changing language never replays a service
    // transition, notification, or game watcher action.
    void TranslateState()
    {
        var name = !connected ? L10n.T("Offline") : phase == Phase.Open ? L10n.T("Open") :
            phase == Phase.Opening ? L10n.T("Opening") : phase == Phase.Closing ? L10n.T("Closing") :
            phase == Phase.Failed ? L10n.T("Error") : phase == Phase.Parked ? L10n.T("Devices paused") : L10n.T("Closed");
        state.Text = "Second Seat · " + name + (!connected || status == "" ? "" : " · " + L10n.Status(status));
        icon.Text = state.Text.Length < 64 ? state.Text : state.Text.Substring(0, 62) + "…";
        act.Tag = connected && (phase==Phase.Open || phase==Phase.Opening) ? "close" : "open";
        act.Text = !connected ? L10n.T("Start service") : phase == Phase.Open ? L10n.T("Close seat") :
            phase == Phase.Opening ? L10n.T("Cancel") : phase == Phase.Failed ? L10n.T("Try again") : L10n.T("Open seat");
    }

    void Show(Phase now, string text)
    {
        connected = service != null;
        var fell = now == Phase.Failed && connected && phase != Phase.Failed && known;
        phase = now; status = text;
        pause.Observe(connected ? now : (Phase?)null);
        TranslateState();
        act.Enabled = now != Phase.Closing;
        release.Visible = now == Phase.Parked || now == Phase.Failed && File.Exists(Path.Combine(Files.Data, "changed.json"));
        stop.Visible = connected && SeatConfig.CanStop(now);
        resume.Visible = desktop.Visible = swap.Visible = false;
        if (now == Phase.Open) try {
            var profile = Files.Config(); swap.Visible = profile.CanUseMainInput; desktop.Visible = profile.appsOnly;
            var journal = Files.Changed();
            resume.Visible = journal != null && journal.pausedServices != 0;
        } catch (Exception) { }
        blink.Enabled = now == Phase.Opening || now == Phase.Closing; lit = true; Draw();
        if (fell) icon.ShowBalloonTip(15000, "Second Seat", L10n.Status(text), ToolTipIcon.Warning);
    }

    void Draw()
    {
        var quiet = Color.FromArgb(171, 181, 190); var busy = phase == Phase.Opening || phase == Phase.Closing;
        var own = phase == Phase.Open ? Color.FromArgb(46, 190, 90) : phase == Phase.Failed ? Color.FromArgb(225, 70, 60) : phase == Phase.Parked || busy && lit ? Color.FromArgb(255, 170, 50) : busy ? quiet : Color.FromArgb(255, 115, 57);
        using (var picture = new Bitmap(32, 32)) using (var g = Graphics.FromImage(picture))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; Monitor(g, quiet, 1, 3, false); Monitor(g, own, 12, 11, phase != Phase.Closed);
            var fresh = picture.GetHicon(); var old = icon.Icon; icon.Icon = (Icon)Icon.FromHandle(fresh).Clone(); DestroyIcon(fresh); if (old != null) old.Dispose();
        }
    }

    static void Monitor(Graphics g, Color color, int x, int y, bool filled)
    {
        using (var pen = new Pen(color, 3)) using (var brush = new SolidBrush(color))
        {
            g.FillRectangle(Brushes.Black, x, y, 19, 14);
            if (filled) g.FillRectangle(brush, x, y, 19, 14); else g.DrawRectangle(pen, x + 1.5f, y + 1.5f, 16, 11);
            g.FillRectangle(brush, x + 7, y + 14, 5, 3); g.FillRectangle(brush, x + 3, y + 17, 13, 3);
        }
    }

    public static void Run()
    {
        bool first; using (new Mutex(true, @"Local\SeatLabTray", out first)) { if (!first) return; SetProcessDpiAwarenessContext((IntPtr)(-4)); Application.EnableVisualStyles(); Application.Run(new SeatTray()); }
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "service") System.ServiceProcess.ServiceBase.Run(new SeatService(a[1]));
        else if (a.Length > 0 && a[0] == "link") SeatLink.Run(a[1], a[2]);
        else if (a.Length == 1 && (a[0] == "workspace" || a[0] == "shell")) SeatApps.Run(a[0] == "shell");
        else SeatTray.Run();
    }
}
