using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Runs with the second user's token. The system service never runs a path
// selected in the application list, or ends a process from that list.
static class SeatApps
{
    public static readonly string[] Optional = { "Widgets", "PhoneExperienceHost", "GameBar" };
    public static bool MayStop(string value) { return Optional.Contains(value, StringComparer.OrdinalIgnoreCase); }
    public static bool IsTarget(int pidSession, uint second, uint first)
    { return first != 0 && second != 0 && second != first && pidSession == second; }
    public static bool ValidProgram(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length < 7 || path[1] != ':' || path[2] != '\\' ||
            !char.IsLetter(path[0]) || path.IndexOf(':',2) >= 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        try { return string.Equals(path,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }
    static bool Running(string name, uint id)
    {
        using (var group = new Processes(name)) return group.Items.Any(p => p.SessionId == id);
    }
    sealed class Processes : IDisposable
    {
        public readonly Process[] Items;
        public Processes(string name) { Items = Process.GetProcessesByName(name); }
        public void Dispose() { foreach (var p in Items) p.Dispose(); }
    }
    public static bool HasDesktop(uint id, bool custom)
    { return Running("explorer",id) || (custom && Running("SeatLab",id)); }

    static void Note(string line)
    {
        try { File.AppendAllText(Path.Combine(Files.Log,"workspace.log"), DateTime.Now.ToString("HH:mm:ss.fff ") + line + "\r\n"); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    public static bool Launch(string path)
    {
        if (!ValidProgram(path)) return false;
        try {
            if (!File.Exists(path)) return false;
            using (var p = Process.Start(new ProcessStartInfo(path) { UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(path) }))
                return p != null;
        } catch (Exception) { return false; }
    }
    static void Trim(Changed context, string[] components)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps") + "\\";
        foreach (var name in (components ?? new string[0]).Where(MayStop).Distinct(StringComparer.OrdinalIgnoreCase))
        using (var group = new Processes(name))
        foreach (var p in group.Items) try {
            if (!IsTarget(p.SessionId, context.session, context.owner)) continue;
            var path = p.MainModule.FileName;
            if (!path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) && !path.StartsWith(packages, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(Path.GetFileNameWithoutExtension(path),name,StringComparison.OrdinalIgnoreCase)) continue;
            if (!p.CloseMainWindow() && !p.HasExited) p.Kill();
            Note("Closed optional component " + name);
        } catch (Exception) { Note("Could not close " + name); }
    }
    public static void Run(bool shell)
    {
        int mine; using (var me = Process.GetCurrentProcess()) mine = me.SessionId;
        Changed context = null;
        for (int i = 0; i < (shell ? 160 : 1); ++i) {
            context = Files.Changed();
            if (context == null || mine == 0 || mine == context.owner) return;
            if (IsTarget(mine,context.session,context.owner)) break;
            Thread.Sleep(100);
        }
        if (context == null || !IsTarget(mine,context.session,context.owner)) return;
        bool first;
        using (var guard = new Mutex(true, @"Local\SecondSeatLabWorkspace", out first)) {
            if (!first) return;
            var profile = Files.Config();
            var apps = (profile.startApps ?? new string[0]).Where(ValidProgram).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToArray();
            if (shell && !profile.appsOnly) return;
            Note(shell ? "Session shell active" : "Started after Windows sign-in");
            if (profile.appsOnly && !shell) EndDesktop();
            int opened = 0;
            foreach (var path in apps) if (Launch(path)) ++opened;
            Note("Started " + opened + " of " + apps.Length + " selected apps");
            if (profile.stopComponents != null && profile.stopComponents.Any(MayStop)) {
                if (!profile.appsOnly) { Thread.Sleep(8000); Trim(context,profile.stopComponents); }
                else new Thread(() => { Thread.Sleep(8000); Trim(context,profile.stopComponents); }) { IsBackground = true }.Start();
            }
            if (!profile.appsOnly) return;
            Application.EnableVisualStyles();
            Application.Run(new AppShelf(apps, opened));
        }
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern IntPtr FindWindowW(string cls, string name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, int message, IntPtr wp, IntPtr lp);
    // If Windows ignored the RDP alternate shell, request Exit Explorer once
    // through this session's own taskbar. Never terminate arbitrary explorers.
    static void EndDesktop()
    {
        // Explorer is visible to the process list before it has created its taskbar.
        IntPtr tray = IntPtr.Zero;
        for (int i=0; i<120; ++i) {
            tray = FindWindowW("Shell_TrayWnd",null);
            if (tray != IntPtr.Zero) break;
            Thread.Sleep(75);
        }
        uint pid;
        if (tray == IntPtr.Zero || GetWindowThreadProcessId(tray,out pid) == 0) { Note("No local taskbar to close"); return; }
        try {
            using (var p = Process.GetProcessById((int)pid))
            using (var me = Process.GetCurrentProcess())
                if (p.SessionId == me.SessionId && p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase) &&
                    PostMessageW(tray,0x400 + 436,IntPtr.Zero,IntPtr.Zero)) {
                    Note(p.WaitForExit(1500) ? "Desktop shell closed" : "Requested Exit Explorer");
                }
        } catch (Exception) { Note("Windows kept the desktop open"); }
    }
}

sealed class AppShelf : Form
{
    readonly Label state = new Label { ForeColor=Color.LightGray, Height=42, Width=394 };
    public AppShelf(string[] apps,int started)
    {
        Text = "Second Seat"; BackColor = Color.FromArgb(27,32,37); ForeColor = Color.White;
        Font = new Font(L10n.Zh ? "Microsoft YaHei UI" : "Segoe UI",10.5f); StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(464,242 + Math.Min(6,apps.Length)*50); MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        var title = new Label { Text="Second Seat", Font=new Font("Bahnschrift",22,FontStyle.Bold), ForeColor=Color.White };
        title.SetBounds(25,20,400,43); Controls.Add(title);
        state.Text = apps.Length == 0 ? L10n.T("Choose startup apps in the first seat's Settings.") :
            L10n.F("{0} of {1} apps started. Select an app to launch it again.",started,apps.Length);
        state.Location=new Point(28,66); Controls.Add(state);
        var list = new FlowLayoutPanel { AutoScroll=true, FlowDirection=FlowDirection.TopDown, WrapContents=false };
        list.SetBounds(24,115,416,Math.Max(12,Math.Min(6,apps.Length)*50)); Controls.Add(list);
        foreach (var path in apps) {
            string target=path;
            var b=ActionButton(Path.GetFileNameWithoutExtension(path),false);
            b.Click+=(s,e)=> state.Text=SeatApps.Launch(target) ? L10n.T("Application started.") : L10n.T("Windows could not open this app. Check its path and permissions.");
            list.Controls.Add(b);
        }
        var desktop=ActionButton(L10n.T("Start Windows desktop"),true);
        desktop.Location=new Point(27,ClientSize.Height-76); Controls.Add(desktop);
        desktop.Click+=(s,e)=>{
            if (SeatApps.Launch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")))
                WindowState=FormWindowState.Minimized;
            else state.Text=L10n.T("Windows could not start Explorer.");
        };
        FormClosing+=(s,e)=>{ if(e.CloseReason==CloseReason.UserClosing) {e.Cancel=true;WindowState=FormWindowState.Minimized;} };
        if (started>0) WindowState=FormWindowState.Minimized;
    }
    static Button ActionButton(string text,bool desktop)
    {
        return new Button { Text=text, ForeColor=desktop ? Color.Black : Color.White, UseMnemonic=false,
            FlatStyle=FlatStyle.Flat, BackColor=desktop ? Color.FromArgb(255,118,60) : Color.FromArgb(49,58,66),
            AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(9,0,0,0), Width=392, Height=43, Cursor=Cursors.Hand };
    }
}
