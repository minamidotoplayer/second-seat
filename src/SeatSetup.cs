using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

class Choice
{
    public string Name, Value, Path; public Size Size; public int Scale = 100;
    public override string ToString() { return Name; }
}

static class Hardware
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Display { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string screen, int index, ref Display display, int flags);
    // DEVMODEW, fixed layout from winuser.h. Only the fields used for display enumeration are needed.
    [StructLayout(LayoutKind.Explicit, Size = 220)] struct Mode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(168)] public int Bits; [FieldOffset(172)] public int Width; [FieldOffset(176)] public int Height;
        [FieldOffset(180)] public int Flags; [FieldOffset(184)] public int Hertz;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string screen, int index, ref Mode mode);
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(Point at, int otherwise);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr monitor, int kind, out int x, out int y);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetRawInputDeviceInfoW(IntPtr device, uint what, StringBuilder text, ref int size);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, int share, IntPtr security, int how, uint flags, IntPtr template);
    [DllImport("hid", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(Microsoft.Win32.SafeHandles.SafeFileHandle device, StringBuilder text, int bytes);

    static IEnumerable<KeyValuePair<string, string>> Present(string kind)
    {
        using (var found = new ManagementObjectSearcher("SELECT Name, DeviceID FROM Win32_PnPEntity WHERE Status='OK' AND PNPClass='" + kind + "'").Get())
            return found.Cast<ManagementObject>().Select(d => new KeyValuePair<string, string>((string)d["DeviceID"], (string)d["Name"])).ToList();
    }

    public static List<Choice> Sounds() { return Present("AudioEndpoint").Where(d => d.Key.Contains("{0.0.0.")).Select(d => new Choice { Name = d.Value, Value = d.Value }).OrderBy(c => c.Name).Concat(new[] { new Choice { Name = "Windows default", Value = "" } }).ToList(); }

    static string PathOf(Screen screen) { var d = new Display { Size = Marshal.SizeOf(typeof(Display)) }; return EnumDisplayDevicesW(screen.DeviceName, 0, ref d, 1) ? d.Id : ""; }

    public static Screen ScreenOf(Choice monitor) { return Screen.AllScreens.FirstOrDefault(s => PathOf(s).IndexOf(monitor.Path, StringComparison.OrdinalIgnoreCase) >= 0); }

    public static List<int> Rates(Choice selected, out int current)
    {
        current = 0;
        var screen = selected == null ? null : ScreenOf(selected);
        var now = new Mode { Size = (ushort)Marshal.SizeOf(typeof(Mode)) };
        if (screen == null || !EnumDisplaySettingsW(screen.DeviceName, -1, ref now)) return new List<int>();
        current = now.Hertz;
        var rates = new HashSet<int>(); var mode = new Mode { Size = now.Size };
        for (int i = 0; EnumDisplaySettingsW(screen.DeviceName, i, ref mode); i++)
            if (mode.Width == now.Width && mode.Height == now.Height && mode.Bits == now.Bits && (mode.Flags & 2) == 0 &&
                mode.Hertz >= 24 && mode.Hertz <= 1000) rates.Add(mode.Hertz);
        return rates.OrderByDescending(r => r).ToList();
    }

    public static List<Choice> SpareMonitors()
    {
        var all = Present("Monitor").Select(d => d.Key.Split('\\')).Where(id => id.Length == 3).ToList(); var main = PathOf(Screen.PrimaryScreen);
        return all.Select(id =>
        {
            var c = new Choice { Name = id[1], Path = id[1] + "#" + id[2] + "#", Size = new Size(1920, 1080) };
            c.Value = all.Count(other => other[1] == id[1]) > 1 ? c.Path : id[1]; ReadEdid(string.Join("\\", id), c); if (c.Size.Height >= 2160) c.Scale = 150;
            var screen = ScreenOf(c); if (screen == null) return c;
            int x, y; c.Size = screen.Bounds.Size; if (GetDpiForMonitor(MonitorFromPoint(screen.Bounds.Location, 2), 0, out x, out y) == 0) c.Scale = x * 100 / 96;
            return c;
        }).Where(c => Screen.AllScreens.Length > 1 || main.IndexOf(c.Path, StringComparison.OrdinalIgnoreCase) < 0)
          .OrderBy(c => main.IndexOf(c.Path, StringComparison.OrdinalIgnoreCase) >= 0).ThenBy(c => c.Name).ToList();
    }

    static void ReadEdid(string id, Choice monitor)
    {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id + @"\Device Parameters"))
        {
            var e = k == null ? null : k.GetValue("EDID") as byte[]; if (e == null || e.Length < 128) return;
            for (int at = 54; at < 126; at += 18)
                if (e[at] != 0 || e[at + 1] != 0) { if (at == 54) monitor.Size = new Size(e[at + 2] | e[at + 4] >> 4 << 8, e[at + 5] | e[at + 7] >> 4 << 8); }
                else if (e[at + 3] == 0xfc) monitor.Name = Encoding.ASCII.GetString(e, at + 5, 13).Split('\n')[0].Trim() + " (" + monitor.Name + ")";
        }
    }

    public static string InputPath(IntPtr device) { var size = 512; var name = new StringBuilder(size); GetRawInputDeviceInfoW(device, 0x20000007, name, ref size); return name.ToString(); }

    // null: not a USB device
    public static string UsbId(string path) { var m = Regex.Match(path, "VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase); return m.Success ? (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant() : null; }

    public static string ProductName(string path)
    {
        using (var device = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) { var name = new StringBuilder(128); return !device.IsInvalid && HidD_GetProductString(device, name, 254) ? name.ToString().Trim() : ""; }
    }
}

static class Account
{
    [DllImport("wtsapi32")] static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int what, out IntPtr answer, out int size);
    [DllImport("wtsapi32")] static extern void WTSFreeMemory(IntPtr memory);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LogonUserW(string user, string domain, string password, int kind, int provider, out IntPtr token);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    static string Ask(int what) { IntPtr answer; int size; if (!WTSQuerySessionInformationW(IntPtr.Zero, Process.GetCurrentProcess().SessionId, what, out answer, out size)) return ""; try { return Marshal.PtrToStringUni(answer); } finally { WTSFreeMemory(answer); } }

    // The administrator who answered the UAC prompt can be someone else.
    public static SecurityIdentifier AtTheScreen()
    {
        const int UserName = 5, Domain = 7; var name = Ask(UserName); if (name == "") throw new Exception("Run the setup from the desktop of the person who owns the first seat.");
        return (SecurityIdentifier)new NTAccount(Ask(Domain), name).Translate(typeof(SecurityIdentifier));
    }

    static List<KeyValuePair<string, string>> Local()
    {
        using (var found = new ManagementObjectSearcher("SELECT Name, SID FROM Win32_UserAccount WHERE LocalAccount=True AND Disabled=False").Get()) return found.Cast<ManagementObject>().Select(u => new KeyValuePair<string, string>((string)u["Name"], (string)u["SID"])).ToList();
    }

    public static string[] Others(SecurityIdentifier owner) { return Local().Where(u => u.Value != owner.Value).Select(u => u.Key).ToArray(); }

    public static void Ready(string name, string password, SecurityIdentifier owner)
    {
        var known = Local().FirstOrDefault(u => u.Key.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (known.Value == owner.Value) throw new Exception("The second seat needs an account of its own, not the one you are using now.");
        if (known.Key == null) throw new Exception("Choose an existing second Windows account.");
        IntPtr token; if (!LogonUserW(name, ".", password, 2, 0, out token)) throw new Exception("Windows did not accept this account: " + new Win32Exception().Message + "."); CloseHandle(token);
    }


}

static partial class Setup
{
    const string Programs = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SecondSeatLab", Autostart = @"\Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string Bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SeatLab"), Me = Assembly.GetExecutingAssembly().Location, Kept = Path.Combine(Bin, "Setup.exe");
    static readonly string Settings = Path.Combine(Files.Data, "seat.json");
    static readonly SecurityIdentifier LocalSystem = Sid("S-1-5-18"), Admins = Sid("S-1-5-32-544"), Users = Sid("S-1-5-32-545");
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    public static readonly string Log = Path.Combine(Path.GetTempPath(), "second-seat-lab-setup.log");

    static SecurityIdentifier Sid(string s) { return new SecurityIdentifier(s); }
    static ServiceController Service() { return ServiceController.GetServices().FirstOrDefault(s => s.ServiceName == "SeatLab"); }
    public static bool Preview;
    public static bool Installed { get { return !Preview && Service() != null; } }
    public static Dictionary<string, object> Read(string path) { return json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path)); }
    public static Dictionary<string, object> Current { get { return !Preview && File.Exists(Settings) ? Read(Settings) : new Dictionary<string, object> { { "tune", "gfx=1 ack=1" }, { "reduceCpu", true }, { "shareInput", true }, { "allowTakeover", true } }; } }
    public static bool KnowsPassword { get { return File.Exists(Path.Combine(Files.Data, "secret")); } }

    static void Run(string exe, string arguments)
    {
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
        { var said = p.StandardOutput.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception(exe + " " + arguments.Split(' ')[0] + ": " + said.Trim()); }
    }

    static void Allow(string folder, bool alone, params object[] who)
    {
        var rights = alone ? new DirectorySecurity() : Directory.GetAccessControl(folder); if (alone) rights.SetAccessRuleProtection(true, false);
        for (int i = 0; i < who.Length; i += 2) rights.AddAccessRule(new FileSystemAccessRule((SecurityIdentifier)who[i], (FileSystemRights)who[i + 1], InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        Directory.SetAccessControl(folder, rights);
    }

    static void Patiently(Action work) { for (int i = 0; ; i++) try { work(); return; } catch (Exception e) { if (i == 20 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(250); } }

    // The service has just stopped and its process may be exiting right now. Unpack waits until its files are free.
    static void End(Process p)
    {
        try { if (string.Equals(Path.GetDirectoryName(p.MainModule.FileName),Bin,StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(10000); } }
        catch (Exception e) { if (!(e is InvalidOperationException || e is Win32Exception)) throw; }
    }

    public static bool AutoStart
    {
        get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SeatLab"))
            return k != null && Convert.ToInt32(k.GetValue("Start",3)) == 2; }
    }

    static void Boot(SecurityIdentifier owner, bool enabled)
    {
        if (AutoStart != enabled) Run("sc.exe","config SeatLab start= " + (enabled ? "auto" : "demand"));
        using (var k = Registry.Users.CreateSubKey(owner.Value + Autostart)) {
            if (enabled) k.SetValue("SeatLab", "\"" + Path.Combine(Bin,"SeatLab.exe") + "\"");
            else k.DeleteValue("SeatLab",false);
        }
    }

    static void Shortcut(SecurityIdentifier owner, bool remove)
    {
        if (!WindowsIdentity.GetCurrent().User.Equals(owner)) return;
        // Retire only shortcuts that still point at this installation.
        WriteShortcut(true,"Start Second Seat Lab.lnk",Kept,"/start-service","");
        WriteShortcut(true,"Second Seat Lab - Control.lnk",Path.Combine(Bin,"SeatLabControl.exe"),"","");
        WriteShortcut(remove,"Start Second Seat.lnk",Kept,"/start-service","Start Second Seat and show its tray icon");
        WriteShortcut(remove,"Second Seat - Control.lnk",Path.Combine(Bin,"SecondSeat.exe"),"","Open Second Seat controls");
    }

    static void WriteShortcut(bool remove, string name, string target, string args, string description)
    {
        try {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var file = Path.Combine(desktop, name);
            if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(file);
            if (File.Exists(file)) {
                if (!target.Equals((string)link.TargetPath,StringComparison.OrdinalIgnoreCase) || (string)link.Arguments != args) return;
                if (remove) File.Delete(file);
            } else if (!remove) {
                link.TargetPath=target; link.Arguments=args; link.WorkingDirectory=Bin;
                link.IconLocation=Path.Combine(Bin,"SeatLab.exe") + ",0";
                link.Description=description; link.Save();
            }
        } catch (Exception e) { File.AppendAllText(Log,"Could not create or remove the shortcut. " + e.Message + "\r\n"); }
    }

    internal static bool IsLabCommand(string command)
    {
        var prefix = "\"" + Path.Combine(Bin, "SeatLab.exe") + "\" service ";
        return command != null && command.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(command.Substring(prefix.Length), @"\AS-1-5-\d+(?:-\d+)*\z");
    }

    // Never adopt an unrelated service or replace files in a redirected directory.
    static void CheckDestination(bool requireInstalled)
    {
        bool installed;
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SeatLab")) {
            installed = key != null;
            if (installed && !IsLabCommand(key.GetValue("ImagePath") as string))
                throw new InvalidOperationException("This service belongs to a different installation.");
        }
        if (requireInstalled && !installed) throw new InvalidOperationException("Install Second Seat first.");
        foreach (var path in new[] { Bin, Files.Data, Files.Log }) {
            if (!Directory.Exists(path)) continue;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                (!installed && Directory.EnumerateFileSystemEntries(path).Any()))
                throw new InvalidOperationException("Cannot safely use " + path + ".");
        }
    }

    static void ControlService(bool start)
    {
        if (!Me.Equals(Kept,StringComparison.OrdinalIgnoreCase)) throw new Exception("Use the installed Second Seat shortcut.");
        CheckDestination(true);
        using (var svc = Service()) {
            if (svc == null) throw new Exception("Install Second Seat first.");
            var limit = TimeSpan.FromSeconds(45);
            if (start) {
                LabIsolation.RequireExclusive(json.ConvertToType<SeatConfig>(Current).ActiveDevices);
                if (svc.Status == ServiceControllerStatus.StopPending) svc.WaitForStatus(ServiceControllerStatus.Stopped,limit);
                if (svc.Status == ServiceControllerStatus.Stopped) svc.Start();
                svc.WaitForStatus(ServiceControllerStatus.Running,limit);
                Process.Start("explorer.exe","\"" + Path.Combine(Bin,"SeatLab.exe") + "\"");
            } else {
                var state = Files.Changed();
                if (state != null && !state.Inactive) throw new Exception("Close the second seat first.");
                if (svc.Status == ServiceControllerStatus.Running) svc.Stop();
                svc.WaitForStatus(ServiceControllerStatus.Stopped,limit);
            }
        }
    }

    static bool OfflineOnly(Changed state)
    {
        return state != null && state.Inactive && state.devices.Count > 0 && state.devices.All(id => UsbDevice.Count(id) == 0);
    }

    static void Quiet(bool updating = false)
    {
        foreach (var processName in new[] {"SeatLabControl","SecondSeat"})
        foreach (var panel in Process.GetProcessesByName(processName))
            using (panel) if (!panel.HasExited && string.Equals(panel.MainModule.FileName,Path.Combine(Bin,processName+".exe"),StringComparison.OrdinalIgnoreCase))
                throw new Exception("Close the control window before updating or uninstalling.");
        var pending = Files.Changed();
        if (pending != null) LabIsolation.RequireExclusive(pending.devices.ToArray());
        if (pending != null && (!pending.Inactive || (!pending.parked && !(updating && OfflineOnly(pending))))) throw new Exception("Close the seat and release the devices in the tray first.");
        var service = Service(); if (service != null && service.Status != ServiceControllerStatus.Stopped) { service.Stop(); service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30)); }
        var remaining = Files.Changed();
        if (remaining != null && !(updating && OfflineOnly(remaining)))
        {
            if (service != null && service.Status == ServiceControllerStatus.Stopped) service.Start();
            throw new Exception("Reconnect the devices and choose Release devices in the tray.");
        }
        foreach (var p in Process.GetProcessesByName("SeatLab").Concat(Process.GetProcessesByName("seatview"))) End(p);
    }

    // The installed Setup.exe carries nothing inside and only changes the settings or removes the program.
    static void Unpack()
    {
        var inside = Assembly.GetExecutingAssembly().GetManifestResourceStream("dist"); if (inside == null) return;
        Directory.CreateDirectory(Bin); foreach (var old in Directory.GetFiles(Bin)) Patiently(() => File.Delete(old));
        using (var zip = new ZipArchive(inside)) foreach (var f in zip.Entries.Where(f => f.Name != "")) using (var from = f.Open()) using (var to = File.Create(Path.Combine(Bin, f.Name))) from.CopyTo(to);
    }

    static void Save(Dictionary<string, object> settings, string password, SecurityIdentifier owner)
    {
        if (password != "")
        {
            var secret = Path.Combine(Files.Data, "secret"); var only = new FileSecurity(); only.SetAccessRuleProtection(true, false);
            foreach (var who in new[] { LocalSystem, Admins }) only.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, AccessControlType.Allow));
            File.Delete(secret); var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.LocalMachine);
            using (var f = new FileStream(secret, FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, only)) f.Write(bytes, 0, bytes.Length);
        }
        var fresh = Settings + "." + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllText(fresh, "{\r\n" + string.Join(",\r\n", settings.Where(s => s.Key != "password").Select(s => "  " + json.Serialize(s.Key) + ": " + json.Serialize(s.Value))) + "\r\n}\r\n");
            if (File.Exists(Settings)) File.Replace(fresh, Settings, null); else File.Move(fresh, Settings);
        } finally { if (File.Exists(fresh)) File.Delete(fresh); }
        var rights = File.GetAccessControl(Settings); rights.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.Modify, AccessControlType.Allow)); File.SetAccessControl(Settings, rights);
    }

    // settings == null: only the program is replaced
    public static void Install(Dictionary<string, object> settings, string password, bool editOnly=false)
    {
        if (Preview) throw new InvalidOperationException("This view cannot install.");
        CheckDestination(settings == null || Me.Equals(Kept,StringComparison.OrdinalIgnoreCase));
        var owner = Account.AtTheScreen(); if (settings == null && !File.Exists(Settings)) throw new Exception("Nothing is installed yet, settings are needed.");
        bool edit = settings != null && Me.Equals(Kept, StringComparison.OrdinalIgnoreCase) && Installed;
        if (editOnly && !edit) throw new InvalidOperationException("The installed editor is required.");
        var pending = Files.Changed();
        if (edit && pending != null && (!pending.parked || !pending.Inactive)) throw new Exception("Close the seat first.");
        if (!edit) {
            var next=json.ConvertToType<SeatConfig>(settings ?? Current);
            LabIsolation.RequireExclusive(next.ActiveDevices);
        }
        if (settings != null && password != "") Account.Ready((string)settings["user"], password, owner);
        // The service reads the profile at each open. Editing it need not restart the tray or release paused input.
        bool automatic = settings != null && settings.ContainsKey("autoStart") ? Convert.ToBoolean(settings["autoStart"]) : AutoStart;
        if (edit) {
            var before = AutoStart;
            try { Boot(owner,automatic); Save(settings, password, owner); }
            catch { Boot(owner,before); throw; }
            return;
        }
        Quiet(true); Unpack();
        Directory.CreateDirectory(Files.Log); Allow(Files.Data, true, LocalSystem, FileSystemRights.FullControl, Admins, FileSystemRights.FullControl, Users, FileSystemRights.ReadAndExecute); Allow(Files.Log, false, Users, FileSystemRights.Modify);
        if (settings != null) Save(settings, password, owner);

        var exe = Path.Combine(Bin, "SeatLab.exe");
        Run("sc.exe", (Installed ? "config" : "create") + " SeatLab binPath= \"\\\"" + exe + "\\\" service " + owner.Value + "\" start= " + (automatic ? "auto" : "demand") + " DisplayName= \"Second Seat Service\"");
        Run("sc.exe", "failure SeatLab reset= 86400 actions= restart/2000/restart/5000/restart/30000");
        Boot(owner,automatic); Shortcut(owner,false);
        using (var k = Registry.LocalMachine.CreateSubKey(Programs))
        {
            foreach (var v in new Dictionary<string, string> { { "DisplayName", "Second Seat" }, { "DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3) }, { "DisplayIcon", exe }, { "Publisher", "second-seat contributors" },
                { "URLInfoAbout", "https://github.com/minamidotoplayer/second-seat" }, { "ModifyPath", "\"" + Kept + "\"" }, { "UninstallString", "\"" + Kept + "\" /remove" }, { "QuietUninstallString", "\"" + Kept + "\" /remove /quiet" } }) k.SetValue(v.Key, v.Value);
            k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(Directory.GetFiles(Bin).Sum(f => new FileInfo(f).Length) / 1024));
        }
        Service().Start(); Process.Start("explorer.exe", "\"" + exe + "\"");
    }

    public static void Remove()
    {
        CheckDestination(true);
        var owner = Account.AtTheScreen(); Quiet(); Shortcut(owner,true); if (Installed) Run("sc.exe", "delete SeatLab");
        using (var k = Registry.Users.OpenSubKey(owner.Value + Autostart, true)) if (k != null) k.DeleteValue("SeatLab", false); Registry.LocalMachine.DeleteSubKey(Programs, false); StepOut();
        foreach (var folder in new[] { Bin, Files.Data }) if (Directory.Exists(folder)) Patiently(() => Directory.Delete(folder, true));
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool MoveFileExW(string from, string to, int how);

    // A running exe cannot be deleted, but it can be moved out of the folder being deleted.
    static void StepOut()
    {
        if (!Me.Equals(Kept, StringComparison.OrdinalIgnoreCase)) return; const int AfterReboot = 4;
        var aside = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", Path.GetRandomFileName()); File.Move(Me, aside); MoveFileExW(aside, null, AfterReboot);
    }

    [STAThread] static int Main(string[] args)
    {
        if(args.Length>0 && args[0]=="/apply-panel") return PanelSave.Apply(args);
        var quiet = args.Contains("/quiet"); var remove = args.Contains("/remove"); File.WriteAllText(Log, "");
        try
        {
            Application.EnableVisualStyles();
            CheckDestination(remove);
            if (args.Length == 1 && (args[0] == "/start-service" || args[0] == "/stop-service")) { ControlService(args[0] == "/start-service"); return 0; }
            if (!quiet && !remove) { Application.Run(new SetupForm()); return 0; }
            if (remove)
            {
                if (!quiet && MessageBox.Show(L10n.T("Remove Second Seat? The Windows account of the second person and their files stay."), "Second Seat", MessageBoxButtons.OKCancel) != DialogResult.OK) return 0;
                Remove(); if (!quiet) MessageBox.Show(L10n.T("Second Seat is removed."), "Second Seat");
            }
            else
            {
                if (args.Length != 1) throw new Exception("Second Seat accepts /quiet only for an existing profile. Use the installer for first setup.");
                Install(null, "");
            }
            File.AppendAllText(Log, remove ? "removed" : "installed"); return 0;
        }
        catch (Exception e) { File.AppendAllText(Log, "FAILED " + e); if (!quiet) MessageBox.Show(L10n.Status(e.Message), "Second Seat", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 1; }
    }
}

partial class SetupForm : Form
{
    [StructLayout(LayoutKind.Sequential)] struct Watch { public ushort Page, Usage; public int Flags; public IntPtr Window; }
    [DllImport("user32", SetLastError = true)] static extern bool RegisterRawInputDevices(Watch[] what, int count, int size);
    [DllImport("user32")] static extern int GetRawInputData(IntPtr input, uint what, byte[] data, ref int size, int header);

    readonly ComboBox monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, sound = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, user = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox refresh = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox pauseMouse = new SeatSwitch("mouse"), pauseKeyboard = new SeatSwitch("keyboard");
    readonly SeatConfig profile;
    bool fillingRates;
    readonly TextBox password = new TextBox { UseSystemPasswordChar = true };
    readonly Label mouse = new SeatLabel(), keyboard = new SeatLabel(), said = new SeatLabel(), about = new SeatLabel();
    readonly Button findMouse = new SeatButton("Find", "find", "light"), findKeyboard = new SeatButton("Find", "find", "light");
    readonly Button go = new SeatButton(L10n.T(Setup.Installed ? "Save changes" : "Install"), "check", "main");
    Dictionary<string, object> settings;
    bool inspecting;
    string mouseId, keyboardId; IntPtr clicked; Label wanted; int moved; bool done;

    public SetupForm() : this(null) {}
    internal SetupForm(ControlCenter panel)
    {
        home=panel;
        if(unified) {
            home.SetBounds(Rail,0,FormWidth-Rail,FormHeight);
            table.Controls.Add(home);
        }
        settings=unified && !Setup.Preview ? ReadInstalled() : Setup.Current;
        profile = new JavaScriptSerializer().ConvertToType<SeatConfig>(settings);
        if (profile.refreshRates == null) profile.refreshRates = new Dictionary<string, int>();
        Design();
        cancel.Text=L10n.T("Cancel");
        if (Setup.Preview) {
            ShowPreview();
            if (unified) AttachHome();
            return;
        }
        Fill(monitor, Hardware.SpareMonitors(), Was("monitor"));
        Fill(sound, Hardware.Sounds(), Was("sound"));
        FillRates();
        var devices = profile.devices ?? new string[0];
        mouse.Text = keyboard.Text = L10n.T("Select Find");
        if (devices.Length > 0) { mouseId = devices[0]; keyboardId = devices[devices.Length - 1]; mouse.Text = mouseId; keyboard.Text = keyboardId; }
        var paused = profile.pauseDevices ?? new string[0]; pauseMouse.Checked = paused.Contains(mouseId); pauseKeyboard.Checked = paused.Contains(keyboardId);
        user.TextChanged += (s, e) => Explain();
        monitor.DropDown += (s, e) => Fill(monitor, Hardware.SpareMonitors(), null); sound.DropDown += (s, e) => Fill(sound, Hardware.Sounds(), null);
        monitor.SelectedIndexChanged += (s, e) => FillRates();
        refresh.SelectedIndexChanged += (s, e) => {
            var screen = monitor.SelectedItem as Choice; var rate = refresh.SelectedItem as Choice;
            if (fillingRates || screen == null || rate == null) return;
            int hz = int.Parse(rate.Value); UpdatePreview();
            if (hz == 0) profile.refreshRates.Remove(screen.Value); else profile.refreshRates[screen.Value] = hz;
        };
        refresh.DropDown += (s, e) => FillRates();
        pauseMouse.CheckedChanged += (s, e) => { if (Shared) pauseKeyboard.Checked = pauseMouse.Checked; };
        pauseKeyboard.CheckedChanged += (s, e) => { if (Shared) pauseMouse.Checked = pauseKeyboard.Checked; };
        findMouse.Click += (s, e) => Find(mouse, "Move the second mouse."); findKeyboard.Click += (s, e) => Find(keyboard, "Press a key on the second keyboard.");
        go.Click += async (s, e) => { if (done) Close(); else await Install(); };

        user.Items.AddRange(Account.Others(Account.AtTheScreen())); user.Text = Was("user") ?? ""; if (user.Text == "" && user.Items.Count == 1) user.SelectedIndex = 0; Explain();
        if (monitor.Items.Count == 0) Say("Connect and turn on a second monitor.", true);
        else Say("", false);
        if (unified) AttachHome();
    }

    void ShowPreview()
    {
        Text = "Second Seat  /  "+L10n.T("Preview");
        monitor.Items.Add(new Choice { Name="Gaming Display", Value="DEMO", Path="DEMO#", Size=new Size(1920,1080) });
        monitor.SelectedIndex=0;
        foreach (var hz in new[] {200,180,165,144,120,60}) refresh.Items.Add(new Choice { Name=hz+" Hz", Value=hz.ToString() });
        refresh.SelectedIndexChanged+=(s,e)=>UpdatePreview();
        refresh.SelectedIndex=0;
        sound.Items.Add(new Choice { Name="Windows default", Value="" }); sound.SelectedIndex=0;
        user.SelectedIndex=user.Items.Add("Player 2"); user.Enabled=password.Enabled=false;
        about.Text=L10n.T("Sign-in is available in the installer.");
        mouse.Text=keyboard.Text=L10n.T("Sample device");
        identify.Enabled=false;
        go.Text=L10n.T("Close preview"); if (!unified) go.Click+=(s,e)=>Close(); cancel.Visible=false;
        Say("Preview only. Nothing is installed or saved.",false);
    }

    bool Shared { get { return mouseId != null && mouseId == keyboardId; } }

    void FillRates()
    {
        var screen = monitor.SelectedItem as Choice;
        int current; var rates = Hardware.Rates(screen, out current);
        int wanted = screen == null ? 0 : profile.RateFor(screen.Value);
        fillingRates = true; refresh.BeginUpdate();
        try {
            refresh.Items.Clear();
            refresh.Items.Add(new Choice { Name = current > 1 ? "Auto · " + current + " Hz" : "Auto", Value = "0" });
            foreach (int hz in rates) refresh.Items.Add(new Choice { Name = hz + " Hz", Value = hz.ToString() });
            refresh.SelectedIndex = rates.IndexOf(wanted) + 1;
            refresh.Enabled = rates.Count > 0;
        } finally { refresh.EndUpdate(); fillingRates = false; }
        UpdatePreview();
    }

    string Was(string key) { return settings.ContainsKey(key) ? settings[key] as string : null; }

    bool Remembered { get { return Setup.KnowsPassword && user.Text.Trim() == Was("user"); } }

    void Explain()
    {
        var name = user.Text.Trim(); var exists = user.Items.Cast<string>().Any(u => u.Equals(name, StringComparison.OrdinalIgnoreCase));
        about.Text = name == "" ? L10n.T("Choose an existing local account.") : !exists ? L10n.T("Choose an existing account from the list.") : Remembered ? L10n.T("Leave blank to keep your saved password.") : L10n.F("Enter the Windows password for {0}.",name);
    }

    void Fill(ComboBox box, List<Choice> choices, string chosen)
    {
        if (box.SelectedItem != null) chosen = ((Choice)box.SelectedItem).Value;
        var same = chosen == null ? null : choices.FirstOrDefault(c => chosen == "" ? c.Value == "" : ((c.Path ?? "") + c.Value).IndexOf(chosen, StringComparison.OrdinalIgnoreCase) >= 0);
        if (same == null && chosen != null) choices.Insert(0, same = new Choice { Name = chosen + " (disconnected)", Value = chosen, Path = chosen });
        box.Items.Clear(); box.Items.AddRange(choices.ToArray()); box.SelectedItem = same ?? (choices.Count == 1 ? choices[0] : null);
    }

    void Say(string text, bool bad)
    {
        if (text == "") text = Setup.Installed ? "When the seat opens, your apps move\nto the main display." :
            "Stop the older service before installing.";
        notice=text; RefreshNotice(); said.ForeColor = bad ? Color.Firebrick : Ink.Sub;
    }

    void Flash(Choice choice)
    {
        if (Setup.Preview || inspecting) return;
        var screen = choice == null ? null : Hardware.ScreenOf(choice); if (screen == null) return;
        var sign = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = screen.Bounds, BackColor = Ink.Rail, TopMost = true, ShowInTaskbar = false };
        sign.Controls.Add(new SeatLabel { Text = "02  /  " + choice.Name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ink.Orange, Font = new Font("Bahnschrift", 44, FontStyle.Bold) });
        var end = new System.Windows.Forms.Timer { Interval = 1500, Enabled = true }; end.Tick += (s, e) => { end.Dispose(); sign.Dispose(); }; sign.Show(this); Activate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!Setup.Preview && !unified) WatchInput(true);
    }

    void WatchInput(bool active)
    {
        if(Setup.Preview || watching==active)return;
        const int EvenInBackground = 0x100, Remove = 1; const ushort Mouse = 2, Keyboard = 6;
        if(RegisterRawInputDevices(new[] { Mouse, Keyboard }.Select(u => new Watch { Page = 1, Usage = u, Flags = active ? EvenInBackground : Remove, Window = active ? Handle : IntPtr.Zero }).ToArray(), 2, Marshal.SizeOf(typeof(Watch)))) watching=active;
    }

    void Find(Label what, string how) { wanted = what; moved = 0; if (what == mouse) mouseId = null; else keyboardId = null; what.Text = L10n.T("Listening…"); Say(how, false); ActiveControl = null; }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg==ControlCenter.ReturnToOwner && unified) { PlaceOnFirstSeat(false); return; }
        if (m.Msg==0xff) Heard(m.LParam);
        base.WndProc(ref m);
        if (m.Msg==0x007e || (m.Msg==0x001a && m.WParam==(IntPtr)0x2f)) QueuePlacement();
    }

    // In the find mode the second keyboard must not press the buttons of this window.
    protected override bool ProcessCmdKey(ref Message m, Keys key)
    {
        if (unified && homeTab.Chosen && key==Keys.Escape) {home.CancelAsk(); return true;}
        return wanted == keyboard || base.ProcessCmdKey(ref m, key);
    }

    void Heard(IntPtr input)
    {
        const int Header = 24; var size = 256; var data = new byte[size]; if (GetRawInputData(input, 0x10000003, data, ref size, Header) <= Header) return;
        var isMouse = BitConverter.ToInt32(data, 0) == 0; var device = (IntPtr)BitConverter.ToInt64(data, 8); if (device == IntPtr.Zero) return;
        if (isMouse)
        {
            if ((BitConverter.ToUInt16(data, Header + 4) & 1) != 0 && wanted != mouse) clicked = device;
            if (wanted != mouse || device == clicked) return;
            moved += Math.Abs(BitConverter.ToInt32(data, Header + 12)) + Math.Abs(BitConverter.ToInt32(data, Header + 16)); if (moved < 40) return;
        }
        else if (wanted != keyboard) return;
        Found(device);
    }

    void Found(IntPtr device)
    {
        var what = wanted; wanted = null; var path = Hardware.InputPath(device); var id = Hardware.UsbId(path); var name = Hardware.ProductName(path); var count = id == null ? 0 : UsbDevice.Count(id); what.Text = L10n.T("Select Find");
        if (id == null) Say("Use a USB cable or receiver.", true);
        else if (count != 1) Say("Connect exactly one USB device with ID " + id + ". Found " + count + ".", true);
        else if (id == Hardware.UsbId(Hardware.InputPath(clicked))) Say("Your main mouse uses this receiver. Choose another device.", true);
        else { what.Text = (name == "" ? "" : name + " ") + "(" + id + ")"; Say("", false); if (what == mouse) mouseId = id; else keyboardId = id;
            if (Shared) { pauseMouse.Checked = pauseKeyboard.Checked = pauseMouse.Checked || pauseKeyboard.Checked; Say("Both devices use one receiver and pause together.", false); } }
    }

    string Missing(Choice screen, Choice ear, out int tab)
    {
        tab = AccountTab;
        if (user.Text.Trim() == "") return "Choose a Windows account.";
        if (password.Text == "" && !Remembered) return "Enter the Windows password.";
        tab = DisplayTab;
        if (screen == null) return "Choose a monitor.";
        if (ear == null) return "Choose an audio output.";
        if (!sharedInput.Checked) {
            tab = InputTab;
            if (mouseId == null) return "Find the second mouse.";
            if (keyboardId == null) return "Find the second keyboard.";
            tab = DisplayTab;
        }
        return ear.Value != "" && Hardware.Sounds().Count(s => s.Name.Contains(ear.Name)) > 1 ? "Multiple outputs match " + ear.Name + ". Rename one in Windows Sound settings." : null;
    }

    async Task Install()
    {
        if (saving || Setup.Preview || inspecting || (unified && !home.Editable)) return;
        var screen = monitor.SelectedItem as Choice; var ear = sound.SelectedItem as Choice;
        int tab; var missing = Missing(screen, ear, out tab);
        if (missing != null) { ShowPage(tab); Say(missing, true); return; }
        var rate = refresh.SelectedItem as Choice; int selected = rate == null ? 0 : int.Parse(rate.Value);
        int current;
        if (selected != 0 && !Hardware.Rates(screen, out current).Contains(selected)) { ShowPage(DisplayTab); FillRates(); Say("This mode is no longer available. Choose a different refresh rate.", true); return; }
        var updated = new Dictionary<string, object>(settings);
        if (Was("monitor") != screen.Value) { updated["size"] = screen.Size.Width + "x" + screen.Size.Height; updated["scale"] = screen.Scale; }
        updated["monitor"] = screen.Value; updated["sound"] = ear.Value; updated["user"] = user.Text.Trim();
        updated["shareInput"] = sharedInput.Checked;
        updated["allowTakeover"] = takeover.Checked;
        updated["appsOnly"] = onlyApps.Checked;
        updated["startApps"] = apps.Items.Cast<string>().ToArray();
        updated["stopComponents"] = SeatApps.Optional.Where((name,index)=>optional[index].Checked).ToArray();
        updated["reduceCpu"] = lowCpu.Checked;
        updated["autoStart"] = autoService.Checked;
        SaveUserServices(updated);
        if (!sharedInput.Checked || (mouseId != null && keyboardId != null)) {
            updated["devices"] = new[] { mouseId, keyboardId }.Distinct().ToArray();
            updated["pauseDevices"] = new[] { pauseMouse.Checked ? mouseId : null, pauseKeyboard.Checked ? keyboardId : null }.Where(x => x != null).Distinct().ToArray();
        }
        if (selected == 0) profile.refreshRates.Remove(screen.Value);
        updated["refreshRates"] = profile.refreshRates;
        var secret = password.Text; saving = true; table.Enabled = false; Say("Saving…", false);
        try {
            if(unified) {
                await Task.Run(()=>PanelSave.Send(updated,secret,version));
                password.Clear();
                settings=ReadInstalled();
                home.Unsaved=false; Explain(); home.RefreshProfile();
                ShowHome(); home.Saved();
                return;
            }
            await Task.Run(() => Setup.Install(updated, secret));
            password.Clear();
            done = true; UpdateList(); go.Text = L10n.T("Done"); cancel.Visible = false; Say("Saved. Changes apply on the next open.", false);
            foreach (Control c in table.Controls) if (c is SeatField || c is SeatSwitch || c == findMouse || c == findKeyboard) c.Enabled = false;
        }
        catch (Exception e) {
            if (!unified) File.AppendAllText(Setup.Log, "FAILED " + e);
            Say(e.Message, true);
        }
        finally { saving = false; table.Enabled = true; }
    }
}


static class LabPreview
{
    [STAThread] static void Main()
    {
        Setup.Preview=true;
        Application.EnableVisualStyles();
        Application.Run(new SetupForm());
    }
}
