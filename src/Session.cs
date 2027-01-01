using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

class Child
{
    [DllImport("kernel32", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr handle, uint wait);
    [DllImport("kernel32", SetLastError = true)] static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr process, out int code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    readonly IntPtr handle; public readonly uint Pid;
    public Child(IntPtr handle, uint pid) { this.handle = handle; Pid = pid; }
    ~Child() { CloseHandle(handle); }

    public int Code { get { int code; GetExitCodeProcess(handle, out code); return code; } }
    public bool ExitedWithin(uint milliseconds) { return WaitForSingleObject(handle, milliseconds) == 0; }
    public bool Alive { get { return !ExitedWithin(0); } }
    public void Kill() { TerminateProcess(handle, 1); WaitForSingleObject(handle, 3000); }
}

static class Session
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup { public int Size; public string Reserved, Desktop, Title; public int X, Y, W, H, CharsX, CharsY, Fill, Flags; public short Show, More; public IntPtr Extra, In, Out, Err; }
    [StructLayout(LayoutKind.Sequential)] struct Started { public IntPtr Process, Thread; public uint Pid, Tid; }

    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSQueryUserToken(uint session, out IntPtr token);
    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSLogoffSession(IntPtr server, uint session, bool wait);
    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSQuerySessionInformationW(IntPtr server, uint session, int what, out IntPtr answer, out int size);
    [DllImport("wtsapi32")] static extern void WTSFreeMemory(IntPtr memory);
    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSEnableChildSessions(bool enable);
    [DllImport("advapi32", SetLastError=true)] static extern bool GetTokenInformation(IntPtr token, int type, IntPtr data, int length, out int used);
    [DllImport("wtsapi32", SetLastError = true)] static extern bool WTSIsChildSessionsEnabled(out bool enabled);
    [DllImport("userenv", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr block, IntPtr token, bool inherit);
    [DllImport("userenv")] static extern bool DestroyEnvironmentBlock(IntPtr block);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessAsUserW(IntPtr token, string exe, StringBuilder line, IntPtr process, IntPtr thread, bool inherit, uint flags, IntPtr environment, string folder, ref Startup how, out Started started);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    static void Check(bool ok, string what) { if (!ok) { var e = new Win32Exception(); throw new Exception(what + ": " + e.Message); } }

    public static bool ChildrenAllowed
    {
        get { bool on; Check(WTSIsChildSessionsEnabled(out on), "WTSIsChildSessionsEnabled"); return on; }
        set { Check(WTSEnableChildSessions(value), "WTSEnableChildSessions"); }
    }

    public static SecurityIdentifier User(uint session)
    {
        IntPtr token; if (!WTSQueryUserToken(session, out token)) return null;
        try { using (var who = new WindowsIdentity(token)) return who.User; } finally { CloseHandle(token); }
    }

    public static bool Disconnected(uint session)
    {
        const int State = 8, Off = 4; IntPtr answer; int size; if (!WTSQuerySessionInformationW(IntPtr.Zero, session, State, out answer, out size)) return false;
        try { return Marshal.ReadInt32(answer) == Off; } finally { WTSFreeMemory(answer); }
    }

    // Distinguish a reconnect from a new logon that reused the session number.
    public static ulong Logon(uint session)
    {
        IntPtr token;
        if (session == 0 || !WTSQueryUserToken(session, out token)) return 0;
        var info = Marshal.AllocHGlobal(128);
        try {
            int used;
            return GetTokenInformation(token, 10, info, 128, out used) && used >= 16
                ? unchecked((ulong)Marshal.ReadInt64(info,8)) : 0;
        } finally { Marshal.FreeHGlobal(info); CloseHandle(token); }
    }

    public static bool Locked(uint session)
    {
        const int Extended = 25, Flags = 16, Lock = 0; IntPtr answer; int size; if (!WTSQuerySessionInformationW(IntPtr.Zero, session, Extended, out answer, out size)) return false;
        try { return Marshal.ReadInt32(answer, Flags) == Lock; } finally { WTSFreeMemory(answer); }
    }

    public static void LogOff(uint session) { WTSLogoffSession(IntPtr.Zero, session, false); }

    public static Child Start(uint session, string exe, string arguments)
    {
        IntPtr token, environment = IntPtr.Zero; Check(WTSQueryUserToken(session, out token), "WTSQueryUserToken " + session);
        try
        {
            Check(CreateEnvironmentBlock(out environment, token, false), "CreateEnvironmentBlock");
            const uint UnicodeEnvironment = 0x400; Started started; var how = new Startup { Size = Marshal.SizeOf(typeof(Startup)), Desktop = @"winsta0\default" };
            Check(CreateProcessAsUserW(token, exe, new StringBuilder("\"" + exe + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, UnicodeEnvironment, environment, Path.GetDirectoryName(exe), ref how, out started), "CreateProcessAsUser " + exe);
            CloseHandle(started.Thread); return new Child(started.Process, started.Pid);
        }
        finally { if (environment != IntPtr.Zero) DestroyEnvironmentBlock(environment); CloseHandle(token); }
    }
}
