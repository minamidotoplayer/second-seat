using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

class SeatConfig
{
    public string user, monitor, size, sound, hold; public int scale = 100; public string tune = ""; public string[] devices, games;
    public Dictionary<string, int> refreshRates = new Dictionary<string, int>();
    public string[] pauseDevices = new string[0];
    public bool shareInput, allowTakeover, reduceCpu, appsOnly, pauseUserServices;
    public string[] userServices = new string[0];
    public uint ServiceMask { get { return UserServices.Mask(pauseUserServices,userServices); } }
    public string[] startApps = new string[0], stopComponents = new string[0];
    public string[] ActiveDevices { get { return shareInput || devices == null ? new string[0] : devices; } }
    public bool CanUseMainInput { get { return shareInput || allowTakeover; } }
    internal IEnumerable<string> InputCommands()
    {
        if (ActiveDevices.Length > 0) yield return "devices " + string.Join(" ",ActiveDevices);
        if (CanUseMainInput) yield return "shared";
    }
    public static bool CanStop(Phase phase) { return phase == Phase.Closed || phase == Phase.Parked || phase == Phase.Failed; }
    public bool OwnSound { get { return !Regex.IsMatch(tune ?? "", @"\bear=0\b"); } }
    public bool TracksGames { get { return !string.IsNullOrEmpty(hold) && games != null && games.Length > 0; } }

    // Quote each argument for CommandLineToArgvW, including trailing backslashes.
    static string Quote(string value)
    {
        return "\"" + Regex.Replace(value ?? "", @"(\\*)(""|$)", m =>
            m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Value == "" ? "" : "\\\"")) + "\"";
    }

    public string CaptureArguments(int hz) { return hz + (OwnSound ? " audio" : ""); }
    public string ViewArguments() { return Quote(monitor) + (OwnSound ? " audio " + Quote(sound) : ""); }

    public int RateFor(string id)
    {
        int hz;
        return id != null && refreshRates != null && refreshRates.TryGetValue(id, out hz) && hz >= 24 && hz <= 1000 ? hz : 0;
    }
    // The remote compositor takes integer milliseconds. Round down so it can feed the physical output.
    public static int Interval(int hz) { return hz >= 24 && hz <= 1000 ? 1000 / hz : 16; }
}
class Setting { public string path, name; public int? value; }
class Changed
{
    public string monitor;
    public ulong logon, ownerLogon, serviceSuffix;
    public uint serviceRequest, pausedServices;
    public List<string> devices = new List<string>(); public List<Setting> settings = new List<Setting>(); public bool children, parked; public int boot; public uint session, owner;

    public bool Inactive { get { return session == 0 && owner == 0 && settings.Count == 0 && monitor == null && pausedServices == 0 && serviceRequest == 0; } }

    // Only keep devices already claimed by this seat. No WinUSB reader remains after the link exits.
    public List<string> ReturnDevices(string[] keep, Action<string> give, Action<string> log, Func<string, bool> present = null)
    {
        var pending = new List<string>(); var failed = new List<string>();
        foreach (var id in devices.Distinct())
        {
            if ((keep != null && keep.Contains(id)) || (present != null && !present(id))) { pending.Add(id); continue; }
            try { give(id); }
            catch (Exception e) { log(id + " did not return: " + e.Message); pending.Add(id); failed.Add(id); }
        }
        devices = pending; parked = pending.Count > 0 && failed.Count == 0;
        return failed;
    }
}

static class Files
{
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), LabIsolation.Name), Log = Path.Combine(Data, "log"), Bin = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string changed = Path.Combine(Data, "changed.json");
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();

    public static SeatConfig Config() { return json.Deserialize<SeatConfig>(File.ReadAllText(Path.Combine(Data, "seat.json"))); }
    public static string Password() { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(Data, "secret")), null, DataProtectionScope.LocalMachine)); }
    public static Changed Changed() { return File.Exists(changed) ? json.Deserialize<Changed>(File.ReadAllText(changed)) : null; }
    public static void Forget() { File.Delete(changed); }

    public static void Remember(Changed what)
    {
        var bytes = Encoding.UTF8.GetBytes(json.Serialize(what)); var fresh = changed + ".new";
        using (var f = File.Create(fresh)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
        if (File.Exists(changed)) File.Replace(fresh, changed, null); else File.Move(fresh, changed);
    }

    public static void Note(string text) { lock (json) File.AppendAllText(Path.Combine(Data, "service.log"), DateTime.Now.ToString("dd.MM HH:mm:ss.fff ") + text + "\r\n"); }
}

class Link
{
    readonly NamedPipeServerStream pipe; readonly Child process; readonly StreamWriter to; readonly StreamReader from;
    volatile string problem; long session = -1; volatile bool lost;

    public Link(uint owner)
    {
        var name = "seat-lab-link-" + Guid.NewGuid().ToString("N"); pipe = Pipes.Create(name, Session.User(owner));
        process = Session.Start(owner, Files.Bin + "SeatLab.exe", "link " + name + " \"" + Files.Log + "\"");
        var came = pipe.BeginWaitForConnection(null, null); if (!came.AsyncWaitHandle.WaitOne(15000)) { process.Kill(); throw new Exception("The link process did not start"); }
        pipe.EndWaitForConnection(came); if (Pipes.ProcessOf(pipe) != process.Pid) throw new Exception("Another program answered instead of the link process");
        to = Pipes.Writer(pipe); from = Pipes.Reader(pipe);
    }

    public void Connect(SeatConfig seat, string password, uint reconnect = 0)
    {
        to.WriteLine(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "reconnect", reconnect }, { "user", seat.user }, { "password", password }, { "size", seat.size }, { "scale", seat.scale }, { "sound", seat.sound ?? "" }, { "tune", seat.tune ?? "" }, { "appsOnly", seat.appsOnly }, { "reduceCpu", seat.reduceCpu } }));
        new Thread(() =>
        {
            try
            {
                string line; while ((line = from.ReadLine()) != null)
                    if (line.StartsWith("session ")) Interlocked.Exchange(ref session, long.Parse(line.Substring(8)));
                    else if (line.StartsWith("error ")) problem = line.Substring(6);
                    else if (line.StartsWith("lost")) lost = true;
            }
            catch (IOException) { } catch (ObjectDisposedException) { }
            lost = true;
        }) { IsBackground = true }.Start();
    }

    public void Tell(string what) { try { to.WriteLine(what); } catch (IOException) { } }
    public bool Lost { get { return lost || !process.Alive; } }
    public string Problem { get { return problem; } }
    public uint? Inside { get { var id = Interlocked.Read(ref session); return id < 0 ? (uint?)null : (uint)id; } }
    public void Close()
    {
        // Give the focused input surface a chance to release keys and restore the cursor.
        pipe.Dispose();
        if (!process.ExitedWithin(500)) process.Kill();
    }
}

class Kept
{
    readonly uint session; readonly string exe, arguments; Child process; DateTime next;
    public Kept(uint session, string exe, string arguments) { this.session = session; this.exe = exe; this.arguments = arguments; Start(); }

    void Start() { process = Session.Start(session, Files.Bin + exe, arguments); Files.Note(exe + " pid " + process.Pid + " in session " + session); next = DateTime.MinValue; }

    public void Check()
    {
        if (process.Alive) return;
        if (next == DateTime.MinValue) { Files.Note(exe + " pid " + process.Pid + " ended"); next = DateTime.UtcNow.AddSeconds(1); }
        else if (DateTime.UtcNow >= next) Start();
    }

    public void Kill() { process.Kill(); }
}

class Seat
{
    const string Frames = @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations", Forever = "2592000";
    const int RateBase = 65536; // seatview returns RateBase + the verified Windows mode.
    string[] pauseOnClose; int hz;
    SeatConfig currentProfile;
    uint pendingServices;
    DateTime pauseAfter;

    readonly Board board; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly List<Kept> kept = new List<Kept>();
    string asked; volatile bool stopping; uint owner, inside; Link link; bool open; DateTime returned, knocked; int knocks;

    public Seat(Board board) { this.board = board; }

    public void Command(string what, uint session)
    {
        if (session == 0 || (open && session != owner)) return;
        if (what != "resume-services" && what != "desktop" && what != "switch" && what != "cpu on" && what != "cpu off" && what != "open" && what != "close" && what != "release" && !Regex.IsMatch(what, @"^(test( load \d{1,4})?|see)$")) return;
        Files.Note(what + " asked from session " + session); if (what == "open") owner = session; Interlocked.Exchange(ref asked, what); wake.Set();
    }

    public void Stop() { stopping = true; wake.Set(); }

    public void Run()
    {
        // A conflict must not run Guard's automatic rollback against another session.
        bool ready = true;
        try {
            var pending = Files.Changed();
            if (pending != null) LabIsolation.RequireExclusive(pending.devices.ToArray());
        } catch (Exception e) { ready = false; board.Show(Phase.Failed,e.Message); }
        if (ready) Guard(() => {
            var was = Files.Changed();
            if (was != null && was.owner != 0 && was.boot == Boot()) {
                // A hard service crash can leave the presentation window alive.
                foreach (var p in Process.GetProcessesByName("seatview")) using (p) try {
                    if ((p.SessionId == was.owner || p.SessionId == was.session) &&
                        Path.Combine(Files.Bin,"seatview.exe").Equals(p.MainModule.FileName,StringComparison.OrdinalIgnoreCase))
                        p.Kill();
                } catch (Exception e) { Files.Note("Media cleanup: " + e.Message); }
            }
            if (Restore()) board.Show(Phase.Parked, "");
        });
        while (!stopping)
        {
            wake.WaitOne(open ? 500 : Timeout.Infinite);
            if (stopping) break;
            var now = Interlocked.Exchange(ref asked, null);
            SeatConfig opening = null;
            if (open && now == "resume-services") {
                pendingServices = 0;
                try { UserServices.Resume(Files.Changed()); ShowServices(true); }
                catch (Exception e) { Files.Note("Service resume skipped: " + e.Message); }
                now = null;
            }
            if (!open && (now=="open" || now=="release" || now=="close")) {
                try {
                    var prior = Files.Changed();
                    var ids = prior == null ? new string[0] : prior.devices.ToArray();
                    if (now=="open") opening = Files.Config();
                    LabIsolation.RequireExclusive(opening == null ? ids : ids.Concat(opening.ActiveDevices).ToArray());
                    ready = true;
                } catch (Exception e) { board.Show(Phase.Failed,e.Message); continue; }
            }
            if (open && now == "desktop") {
                try { Session.Start(inside, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), ""); }
                catch (Exception e) { Files.Note("Cannot start the desktop: " + e.Message); }
                now = null;
            }
            if (open && (now == "switch" || now == "cpu on" || now == "cpu off")) { link.Tell(now); now = null; }
            if (now == "see" && open) { link.Tell("see"); now = null; }
            if (now == "open" && !open) Guard(() => Open(opening));
            else if (now == "close") Guard(() => { var undo = Files.Changed(); if (open || undo == null || !undo.parked) Close("", open); });
            else if (now == "release" && !open) Guard(() => Close(""));
            else if (now != null && now.StartsWith("test") && open) Guard(() => Test(now));
            else if (open) Guard(Check);
        }
        Guard(() => { if (open) Close("");
            else if (ready && Files.Changed()!=null) {
                try { LabIsolation.RequireExclusive(Files.Changed().devices.ToArray()); }
                catch (Exception e) { Files.Note("Recovery deferred: " + e.Message); return; }
                Close("");
            } });
    }

    void Guard(Action work)
    {
        try { work(); }
        catch (Exception e)
        {
            var cancelled = e is OperationCanceledException; Files.Note(cancelled ? "cancelled" : "FAILED " + e); var text = cancelled ? "" : e.Message;
            try { Close(text); } catch (Exception worse) { Files.Note("FAILED to close: " + worse); text = worse.Message; }
            board.Show(text == "" ? Phase.Closed : Phase.Failed, text);
        }
    }

    void Until(Func<bool> ready, int seconds, string otherwise)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!ready())
        {
            if (stopping || Interlocked.CompareExchange(ref asked, null, "close") == "close") { throw new OperationCanceledException(); }
            if (link.Problem != null) throw new Exception(link.Problem);
            if (link.Lost) throw new Exception(otherwise + ": the connection to the seat was lost");
            if (DateTime.UtcNow > end) throw new Exception(otherwise + " within " + seconds + " s");
            Thread.Sleep(100);
        }
    }

    void Step(string text) { Files.Note(text); board.Show(Phase.Opening, text); }

    string openedAt;
    void ShowServices(bool resuming)
    {
        var state = Files.Changed();
        if (state == null) return;
        int count = UserServices.Names.Where((n,i) => (state.pausedServices & (1u << i)) != 0).Count();
        string status = count == 0 ? (resuming ? "Services restored" : "No services paused")
            : resuming ? count + " pending · Retry resume" : "Pause requested for " + count;
        board.Show(Phase.Open, hz + " Hz · " + openedAt + " · " + status);
    }

    void Open(SeatConfig seat)
    {
        Step("Looking for the monitor");
        var prior = Files.Changed();
        if (prior != null && !prior.parked) { Restore(); prior = Files.Changed(); }
        var who = (SecurityIdentifier)new NTAccount(Environment.MachineName, seat.user).Translate(typeof(SecurityIdentifier));
        if (Session.User(owner)==who) throw new Exception("Choose another account for the Lab seat.");
        var devices = seat.ActiveDevices;
        if (prior != null && !seat.shareInput && prior.devices.Except(devices).Any()) {
            Restore(); prior = Files.Changed();
        }
        // Missing devices must not get recorded as pending driver changes.
        foreach (var id in devices)
        {
            var count = UsbDevice.Count(id);
            if (count==1 && UsbDevice.UsesWinUsb(id) && (prior==null || !prior.devices.Contains(id) || !UsbDevice.Claimed(id)))
                throw new Exception("This USB device is already in use. Release it first.");
            if (count != 1) throw new Exception(count == 0 ? "Connect USB device " + id + "." : "Multiple devices match " + id + ".");
        }
        foreach (var old in Directory.GetFiles(Files.Log, "*.log")) File.Delete(old);
        link = new Link(owner);

        var frame = new Setting { path = Frames, name = "DWMFRAMEINTERVAL" };
        var changed = new Changed { owner = owner, ownerLogon = Session.Logon(owner), children = Session.ChildrenAllowed, boot = Boot(), devices = prior == null ? new List<string>() : prior.devices.ToList(), settings = new[] { frame }.Select(s => new Setting { path = s.path, name = s.name, value = Current(s) }).ToList() };
        if (changed.ownerLogon==0) throw new Exception("Cannot verify the first desktop.");
        Files.Remember(changed);
        Session.ChildrenAllowed = true;
        int requested = seat.RateFor(seat.monitor);
        int answer = Arrange("apart", owner, seat.monitor, requested);
        if (answer == 5) throw new Exception("The " + requested + " Hz mode is unavailable. Select Auto in Settings.");
        if (answer < RateBase + 24 || answer > RateBase + 1000) throw new Exception(answer == 3 ? "Monitor " + seat.monitor + " not found. Is it on?" : "Windows did not give up monitor " + seat.monitor);
        hz = answer - RateBase; frame.value = SeatConfig.Interval(hz);
        Apply(frame); Files.Note("display " + hz + " Hz, interval " + frame.value + " ms");

        Step("Signing in as " + seat.user); WakeRemoteDesktop(); link.Connect(seat, Files.Password());
        Until(() => link.Inside != null, 60, "Windows did not let " + seat.user + " in");
        inside = link.Inside.Value; Until(() => Session.User(inside) != null, 20, seat.user + " did not finish signing in");
        if (Session.User(inside) != who) throw new Exception("The wrong user is in the second seat");
        changed.logon = Session.Logon(inside);
        if (inside==0 || owner==inside || changed.logon==0 || changed.logon==changed.ownerLogon)
            throw new Exception("Cannot verify the second logon.");
        changed.session = inside; changed.monitor = seat.monitor; Files.Remember(changed);

        Step("Waiting for the desktop"); Until(() => SeatApps.HasDesktop(inside, seat.appsOnly), 120, "The desktop did not appear. If " + seat.user + " has never signed in on this PC, do it once the normal way and sign out");
        if (!seat.shareInput) Step("Taking the mouse and keyboard");
        foreach (var d in devices.Distinct())
        {
            if (changed.devices.Contains(d) && UsbDevice.Claimed(d)) continue;
            if (!changed.devices.Contains(d)) { changed.devices.Add(d); Files.Remember(changed); }
            UsbDevice.Take(d);
        }
        Step("Starting input and picture");
        foreach (var command in seat.InputCommands()) link.Tell(command);
        // One media process per session. A video restart also reconnects its audio pipe.
        kept.Add(new Kept(inside, "seatview.exe", "send \"" + Path.Combine(Files.Log, "send.log") + "\" " + Forever + " " + seat.CaptureArguments(hz)));
        kept.Add(new Kept(owner, "seatview.exe", "show \"" + Path.Combine(Files.Log, "show.log") + "\" " + Forever + " " + seat.ViewArguments()));
        pauseOnClose = seat.shareInput ? changed.devices.ToArray() : seat.pauseDevices;
        if (seat.appsOnly || (seat.startApps != null && seat.startApps.Length > 0) || (seat.stopComponents != null && seat.stopComponents.Length > 0))
            try { Session.Start(inside, Files.Bin + "SeatLab.exe", "workspace"); }
            catch (Exception e) { Files.Note("Cannot start workspace: " + e.Message); }
        currentProfile = seat;
        pendingServices = seat.ServiceMask;
        pauseAfter = DateTime.UtcNow.AddSeconds(10);
        openedAt = DateTime.Now.ToString("HH:mm");
        open = true; Files.Note("open in session " + inside + " on " + seat.monitor); board.Show(Phase.Open, hz + " Hz · " + openedAt);
    }

    void Test(string what)
    {
        var seen = Path.Combine(Files.Log, "eye.log"); File.Delete(seen); var load = what.Split(' ').Skip(2).FirstOrDefault(); Session.Start(inside, Files.Bin + "seateye.exe", "\"" + seen + "\"" + (load == null ? "" : " " + load + " load"));
        for (int i = 0; i < 100 && !File.Exists(seen); i++) Thread.Sleep(100); Thread.Sleep(1500); link.Tell(load == null ? "rehearse" : "stir " + load);
    }

    void Check()
    {
        if (!link.Lost) {
            foreach (var k in kept) k.Check();
            Unlock();
            if (pendingServices!=0 && DateTime.UtcNow>=pauseAfter) {
                var request = pendingServices; pendingServices = 0;
                try { UserServices.Pause(owner,inside,request); ShowServices(false); }
                catch (Exception e) { Files.Note("Service pause skipped: " + e.Message); }
            }
            return;
        }
        Files.Note("link lost"); var end = DateTime.UtcNow.AddSeconds(5); while (!Session.Disconnected(inside) && Session.User(inside) != null && DateTime.UtcNow < end) Thread.Sleep(100);
        if (!Session.Disconnected(inside)) Close("the session ended by itself"); else if (DateTime.UtcNow - returned < TimeSpan.FromMinutes(1)) Close("the connection keeps dropping"); else Return();
    }

    void Unlock()
    {
        const int Tries = 3; if (!Session.Locked(inside)) { if (knocks > 0) Files.Note("unlocked"); knocks = 0; return; }
        if (knocks == Tries || DateTime.UtcNow - knocked < TimeSpan.FromSeconds(6)) return;
        knocks++; knocked = DateTime.UtcNow; Files.Note("locked, try " + knocks); link.Tell("unlock");
    }

    void Return()
    {
        Step("Connection lost, going back"); var seat = currentProfile; var end = DateTime.UtcNow.AddSeconds(60);
        foreach (var log in new[] { "link", "freerdp" }) File.Copy(Path.Combine(Files.Log, log + ".log"), Path.Combine(Files.Log, log + ".lost.log"), true);
        while (true)
        {
            link.Close();
            try
            {
                WakeRemoteDesktop();
                link = new Link(owner); link.Connect(seat, Files.Password(), inside); Until(() => link.Inside != null, 20, "Windows did not let " + seat.user + " in"); break;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Files.Note("no way back yet: " + e.Message); if (DateTime.UtcNow > end) throw; Thread.Sleep(1000); }
        }
        var active = Files.Changed();
        if (link.Inside != inside || !UserServices.Matches(active,owner,inside,Session.Logon(inside)) ||
            Session.Logon(owner) != active.ownerLogon) throw new Exception("The old session did not come back");
        foreach (var command in seat.InputCommands()) link.Tell(command);
        returned = DateTime.UtcNow; knocks = 0; Files.Note("back in session " + inside); board.Show(Phase.Open, hz + " Hz · " + openedAt);
    }

    void Close(string why, bool keep = false)
    {
        board.Show(Phase.Closing, ""); open = false; pendingServices = 0; currentProfile = null;
        foreach (var k in kept) k.Kill(); kept.Clear();
        if (link != null) { link.Close(); link = null; }
        bool parked = Restore(keep ? pauseOnClose : null);
        pauseOnClose = null;
        Files.Note("closed" + (parked ? " with input paused" : "") + (why == "" ? "" : ": " + why));
        board.Show(parked ? Phase.Parked : Phase.Closed, why);
    }

    static int Arrange(string what, uint owner, string monitor, int requested = 0)
    {
        var work = Session.Start(owner, Files.Bin + "seatview.exe", what + " \"" + Path.Combine(Files.Log, what + ".log") + "\" 0 \"" + monitor + "\" " + requested); for (int i = 0; i < 150 && work.Alive; i++) Thread.Sleep(100);
        if (work.Alive) { work.Kill(); throw new System.TimeoutException("Windows did not finish changing the display mode"); }
        return work.Code;
    }

    static void WakeRemoteDesktop()
    {
        var end = DateTime.UtcNow.AddSeconds(20);
        using (var rdp = new ServiceController("TermService"))
            while (rdp.Status != ServiceControllerStatus.Running)
            {
                if (DateTime.UtcNow > end) throw new Exception("Windows Remote Desktop Services do not start: " + rdp.Status);
                if (rdp.Status == ServiceControllerStatus.Stopped) rdp.Start();
                Thread.Sleep(50); rdp.Refresh();
            }
    }

    static bool Restore(string[] keep = null)
    {
        var was = Files.Changed(); if (was == null) return false;
        bool sameBoot=was.boot==Boot();
        if (sameBoot && was.session!=0 && UserServices.Matches(was,was.owner,was.session,Session.Logon(was.session)))
        {
            // The instance disappears at sign-out. Only the explicit in-session
            // Resume command needs a service start, never start it just to log off.
            Session.LogOff(was.session);
            for (int i = 0; i < 200 && Session.Logon(was.session)==was.logon; i++) Thread.Sleep(100);
        }
        // Release hardware even if sign-out fails. Never target a reused session ID.
        ulong remaining = sameBoot && was.session!=0 ? Session.Logon(was.session) : 0;
        bool pending = sameBoot && was.session!=0 && (UserServices.Matches(was,was.owner,was.session,remaining) ||
            (remaining==0 && Session.User(was.session)!=null));
        if (sameBoot && was.ownerLogon!=0 && Session.Logon(was.owner)==was.ownerLogon) Arrange("back", was.owner, was.monitor ?? "");
        was.monitor = null;
        was.ownerLogon = 0;
        var stuck = was.ReturnDevices(keep, UsbDevice.Give, Files.Note, id => UsbDevice.Count(id) != 0);
        foreach (var s in was.settings) Apply(s);
        if (!was.children) Session.ChildrenAllowed = false;
        Files.Note("restored: " + string.Join(", ", was.settings.Select(s => s.name + "=" + Current(s))));
        was.settings.Clear(); was.children = true;
        if (pending) {
            was.parked = false;
            Files.Remember(was);
            throw new Exception("Sign-out is still pending. Finish signing out of the second account and try again.");
        }
        was.logon = was.serviceSuffix = 0;
        was.pausedServices = was.serviceRequest = 0;
        was.session = was.owner = 0;
        if (was.devices.Count == 0) Files.Forget();
        else Files.Remember(was);
        if (stuck.Count > 0) throw new Exception("Reconnect " + string.Join(", ", stuck) + " and choose Release devices in the tray.");
        return was.parked;
    }

    static int? Current(Setting s) { using (var k = Registry.LocalMachine.OpenSubKey(s.path)) return (int?)k.GetValue(s.name); }
    static void Apply(Setting s) { using (var k = Registry.LocalMachine.OpenSubKey(s.path, true)) if (s.value == null) k.DeleteValue(s.name, false); else k.SetValue(s.name, s.value.Value, RegistryValueKind.DWord); }
    static int Boot() { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters")) return (int)k.GetValue("BootId", 0); }
}

class SeatService : ServiceBase
{
    readonly SecurityIdentifier owner; Seat seat; Thread work;
    public SeatService(string owner) { this.owner = new SecurityIdentifier(owner); ServiceName = LabIsolation.Name; }

    protected override void OnStart(string[] a)
    {
        var board = new Board(); seat = new Seat(board); work = new Thread(seat.Run); work.Start(); new SeatDoor(owner, board, seat.Command);
    }

    protected override void OnStop() { seat.Stop(); for (int i = 0; i < 12 && !work.Join(5000); i++) RequestAdditionalTime(10000); }
}
