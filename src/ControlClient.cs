using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Only the installed service owns the seat. The panel subscribes to its
// normal tray broadcasts and never opens a link or reads credentials.
// Keep messages as English keys until rendered. Language can change
// while a connection is active or an error is still on screen.
sealed class ControlClient : IDisposable
{
    const string Service = "SeatLab";
    static readonly string Bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Service);
    static readonly string Exe = Path.Combine(Bin, "SeatLab.exe");
    static readonly string Setup = Path.Combine(Bin, "Setup.exe");

    [StructLayout(LayoutKind.Sequential)]
    struct Status
    {
        public uint Type;
        public ServiceControllerStatus State;
        public uint Controls, Error, Specific, Checkpoint, Hint, Pid, Flags;
    }

    [DllImport("advapi32", CharSet=CharSet.Unicode)] static extern IntPtr OpenSCManager(string host, string db, uint access);
    [DllImport("advapi32", CharSet=CharSet.Unicode)] static extern IntPtr OpenService(IntPtr scm, string name, uint access);
    [DllImport("advapi32")] static extern bool QueryServiceStatusEx(IntPtr service, int level, out Status result, int size, out int used);
    [DllImport("advapi32")] static extern bool CloseServiceHandle(IntPtr handle);
    [DllImport("kernel32")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);
    [DllImport("kernel32")] static extern bool CancelIoEx(SafePipeHandle handle, IntPtr overlapped);
    [DllImport("kernel32")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);

    static bool AtConsole()
    {
        using (var me = Process.GetCurrentProcess())
            return me.SessionId != 0 && me.SessionId == WTSGetActiveConsoleSessionId();
    }

    static void CheckFile(string path)
    {
        if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("The installed Second Seat files could not be verified.");
    }

    static Status Inspect()
    {
        if (!AtConsole()) throw new InvalidOperationException("Use the panel on the main desktop.");
        if (!Path.IsPathRooted(Bin)) throw new InvalidOperationException("Cannot locate Program Files.");
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SeatLab"))
        using (var user = WindowsIdentity.GetCurrent()) {
            if (key == null) throw new InvalidOperationException("Second Seat is not installed.");
            string expected = "\"" + Exe + "\" service " + user.User.Value;
            if (!string.Equals(key.GetValue("ImagePath",null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string,
                               expected,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("This installation could not be verified for the current account.");
        }
        CheckFile(Exe);
        if ((File.GetAttributes(Bin) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("The installation folder is redirected.");

        // Request only SC_MANAGER_CONNECT and SERVICE_QUERY_STATUS.
        IntPtr scm = OpenSCManager(null,null,1), svc = IntPtr.Zero;
        try {
            if (scm != IntPtr.Zero) svc = OpenService(scm,Service,4);
            Status result; int used;
            if (svc == IntPtr.Zero || !QueryServiceStatusEx(svc,0,out result,Marshal.SizeOf(typeof(Status)),out used)
                || result.Type != 0x10)
                throw new InvalidOperationException("Cannot verify the Second Seat service.");
            return result;
        } finally {
            if (svc != IntPtr.Zero) CloseServiceHandle(svc);
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }
    }

    public static Process Manage(string action)
    {
        if (action != "start" && action != "stop")
            throw new ArgumentException("Unknown service action.", "action");
        var state = Inspect().State;
        CheckFile(Setup);
        if (state != ServiceControllerStatus.Running && state != ServiceControllerStatus.Stopped ||
            action == "start" && state != ServiceControllerStatus.Stopped ||
            action == "stop" && state != ServiceControllerStatus.Running)
            throw new InvalidOperationException("The service state has changed. Check its status and try again.");
        string args = action == "start" ? "/start-service" : "/stop-service";
        return Process.Start(new ProcessStartInfo(Setup,args) { UseShellExecute=true, WorkingDirectory=Bin });
    }

    static bool AllowInput()
    {
        int pid;
        IntPtr window = FindWindow(null,SharedInput.Title);
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window,out pid) == 0) return false;
        using (var input = Process.GetProcessById(pid)) {
            if (input.SessionId != WTSGetActiveConsoleSessionId() ||
                !string.Equals(input.MainModule.FileName,Exe,StringComparison.OrdinalIgnoreCase)) return false;
            // Windows can still require a click on the link's input strip.
            AllowSetForegroundWindow(pid);
            return true;
        }
    }

    readonly Action<string,string> publish;
    readonly object gate = new object();
    NamedPipeClientStream connected;
    StreamWriter writer;
    string phase, detail;
    bool started;
    volatile bool disposed;

    public ControlClient(Action<string,string> publish)
    {
        if (publish == null) throw new ArgumentNullException("publish");
        this.publish = publish;
    }

    public void Start()
    {
        lock (gate) {
            if (started || disposed) return;
            started = true;
            Task.Run((Func<Task>)Listen);
        }
    }

    internal static bool Allowed(string state, string command)
    {
        switch (command) {
            case "open": return state == "Closed" || state == "Parked" || state == "Failed";
            case "close": return state == "Open" || state == "Opening";
            case "release": return state == "Parked" || state == "Failed";
            case "switch": case "desktop": case "resume-services": return state == "Open";
            default: return false;
        }
    }

    // A successful write is not a service acknowledgement. Never replay a
    // command over a replacement connection, especially a toggle or sign-out.
    public bool Send(string command)
    {
        lock (gate) {
            if (disposed || writer == null || !Allowed(phase,command)) return false;
            try {
                if (!AtConsole() || (command == "switch" && !AllowInput())) return false;
                writer.WriteLine(command);
                return true;
            } catch (IOException) { }
              catch (InvalidOperationException) { }
              catch (ArgumentException) { }
              catch (Win32Exception) { }
            return false;
        }
    }

    void Report(string state, string text, StreamWriter output = null)
    {
        lock (gate) {
            if (disposed) return;
            writer = output;
            if (state == phase && text == detail) return;
            phase = state; detail = text;
        }
        publish(state,text);
    }

    async Task Read()
    {
        using (var pipe = new NamedPipeClientStream(".",SeatDoor.Name,PipeDirection.InOut,
                PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
            if (disposed) return;
            pipe.Connect(1200);
            if (disposed) return;
            uint host;
            var service = Inspect();
            if (service.State != ServiceControllerStatus.Running || service.Pid == 0 ||
                !GetNamedPipeServerProcessId(pipe.SafePipeHandle,out host) || host != service.Pid)
                throw new InvalidOperationException("Cannot verify the Second Seat connection.");
            var from = Pipes.Reader(pipe);
            var to = Pipes.Writer(pipe);
            lock (gate) { if (disposed) return; connected = pipe; }
            try {
                while (!disposed) {
                    var line = await from.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break;
                    int at = line.IndexOf('|');
                    if (at <= 0 || !Enum.IsDefined(typeof(Phase),line.Substring(0,at)))
                        throw new InvalidOperationException("Unrecognized Second Seat status.");
                    Report(line.Substring(0,at),line.Substring(at+1),to);
                }
            } finally { lock (gate) { writer = null; connected = null; } }
        }
    }

    async Task Listen()
    {
        while (!disposed) {
            try {
                var state = Inspect().State;
                if (state == ServiceControllerStatus.Stopped) Report("Offline","The service is stopped.");
                else if (state == ServiceControllerStatus.Running) {
                    if (phase != "Unavailable") Report("Connecting","Connecting to Second Seat…");
                    await Read().ConfigureAwait(false);
                    Report("Connecting","The connection to Second Seat closed.");
                } else if (state==ServiceControllerStatus.StartPending || state==ServiceControllerStatus.StopPending)
                    Report("Connecting","Waiting for the service.");
                else Report("Unavailable","The service is not running.");
            } catch (InvalidOperationException e) { Report("Unavailable",e.Message); }
              catch (Exception) { Report("Unavailable","Unable to connect to the Second Seat service."); }
            if (!disposed) await Task.Delay(2000).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        NamedPipeClientStream pipe;
        lock (gate) {
            if (disposed) return;
            disposed = true;
            writer = null;
            pipe = connected;
        }
        if (pipe != null) {
            try { CancelIoEx(pipe.SafePipeHandle,IntPtr.Zero); }
            catch (InvalidOperationException) { } // Already disconnected.
            pipe.Dispose();
        }
    }
}
