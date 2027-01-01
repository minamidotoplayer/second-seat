using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class UsbDevice
{
    static readonly Guid Door = new Guid("49AD5527-3AFD-4735-B85B-4A13103901A7");

    [StructLayout(LayoutKind.Sequential)] struct Node { public int Size; public Guid Class; public uint Inst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct Opening { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Install { public int Size, Flags, FlagsEx; public IntPtr Parent, Handler, Context, Queue, ClassReserved; public int Reserved; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Driver { public int Size, Type; public IntPtr Reserved; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Text; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Maker; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider; public long Date, Version; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct FaceInfo { public byte Length, Type, Number, Alternate, Endpoints, Class, SubClass, Protocol, Name; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Setup { public byte Type, Request; public ushort Value, Index, Length; }

    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(IntPtr cls, string enumerator, IntPtr parent, int flags);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(ref Guid cls, string enumerator, IntPtr parent, int flags);
    [DllImport("setupapi", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref Node node);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref Node node, char[] id, int size, out int needed);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref Node node, ref Install p);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref Node node, ref Install p);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref Node node, int property, string value, int size);
    [DllImport("setupapi", SetLastError = true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref Node node, int type);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref Node node, int type, int index, ref Driver driver);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDriverInfoDetailW(IntPtr set, ref Node node, ref Driver driver, IntPtr detail, int size, out int needed);
    [DllImport("setupapi", SetLastError = true)] static extern IntPtr SetupDiOpenDevRegKey(IntPtr set, ref Node node, int scope, int profile, int type, int access);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiCreateDevRegKeyW(IntPtr set, ref Node node, int scope, int profile, int type, IntPtr inf, string section);
    [DllImport("setupapi", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr node, ref Guid cls, int index, ref Opening opening);
    [DllImport("setupapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref Opening opening, IntPtr detail, int size, out int needed, IntPtr node);
    [DllImport("setupapi")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("newdev", SetLastError = true)] static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref Node node, ref Driver driver, int flags, out bool reboot);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string path, uint access, int share, IntPtr security, int how, uint flags, IntPtr template);

    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr face);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_Free(IntPtr face);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_GetAssociatedInterface(IntPtr face, byte index, out IntPtr other);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_QueryInterfaceSettings(IntPtr face, byte alternate, out FaceInfo info);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_GetDescriptor(IntPtr face, byte type, byte index, ushort language, byte[] buffer, int size, out int read);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_ReadPipe(IntPtr face, byte pipe, byte[] buffer, int size, out int read, IntPtr overlapped);
    [DllImport("winusb", SetLastError = true)] public static extern bool WinUsb_AbortPipe(IntPtr face, byte pipe);
    [DllImport("winusb", SetLastError = true)] static extern bool WinUsb_ControlTransfer(IntPtr face, Setup setup, byte[] buffer, int size, out int read, IntPtr overlapped);

    public static void Check(bool ok, string what) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), what + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message); }

    public static byte[] Ask(IntPtr face, byte type, byte request, int value, int index, int length)
    {
        var b = new byte[length]; int n; var s = new Setup { Type = type, Request = request, Value = (ushort)value, Index = (ushort)index, Length = (ushort)length };
        return WinUsb_ControlTransfer(face, s, b, length, out n, IntPtr.Zero) ? b.Take(n).ToArray() : null;
    }

    public static bool Tell(IntPtr face, byte type, byte request, int value, int index, byte[] data)
    {
        int n; return WinUsb_ControlTransfer(face, new Setup { Type = type, Request = request, Value = (ushort)value, Index = (ushort)index, Length = (ushort)data.Length }, data, data.Length, out n, IntPtr.Zero);
    }

    static string Prefix(string id) { var p = id.ToUpperInvariant().Split(':'); return "VID_" + p[0] + "&PID_" + p[1]; }

    static List<KeyValuePair<Node, string>> Find(IntPtr set, string id)
    {
        var found = new List<KeyValuePair<Node, string>>(); var node = new Node { Size = Marshal.SizeOf(typeof(Node)) }; var name = new char[400]; int n;
        for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref node); i++)
            if (SetupDiGetDeviceInstanceIdW(set, ref node, name, name.Length, out n)) { var full = new string(name, 0, n - 1); if (full.StartsWith("USB\\" + Prefix(id) + "\\", StringComparison.OrdinalIgnoreCase)) found.Add(new KeyValuePair<Node, string>(node, full)); }
        return found;
    }

    static IntPtr Connected() { return SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, 6); }

    public static int Count(string id) { var set = Connected(); try { return Find(set, id).Count; } finally { SetupDiDestroyDeviceInfoList(set); } }

    static void With(string id, Action<IntPtr, Node, string> work)
    {
        var set = Connected();
        try
        {
            var found = Find(set, id); if (found.Count != 1) throw new Exception("found " + found.Count + " devices, need exactly one");
            work(set, found[0].Key, found[0].Value);
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    static string Section(IntPtr set, ref Node node, ref Driver driver)
    {
        var b = Marshal.AllocHGlobal(8192); int n;
        try { Marshal.WriteInt32(b, 1584); SetupDiGetDriverInfoDetailW(set, ref node, ref driver, b, 8192, out n); return Marshal.PtrToStringUni(b + 32); } finally { Marshal.FreeHGlobal(b); }
    }

    static string Service(string instance) { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instance)) return k == null ? "" : (string)k.GetValue("Service", ""); }

    static void SetClass(IntPtr set, ref Node node, Guid cls) { var g = cls.ToString("B"); Check(SetupDiSetDeviceRegistryPropertyW(set, ref node, 8, g, (g.Length + 1) * 2), "device class"); }

    static void Choose(IntPtr set, ref Node node, out Driver driver)
    {
        var p = new Install { Size = Marshal.SizeOf(typeof(Install)) }; Check(SetupDiGetDeviceInstallParamsW(set, ref node, ref p), "install params");
        p.Flags |= 0x10000; p.FlagsEx |= 0x800; p.DriverPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\INF\winusb.inf";
        Check(SetupDiSetDeviceInstallParamsW(set, ref node, ref p), "single inf"); Check(SetupDiBuildDriverInfoList(set, ref node, 1), "driver list");
        driver = new Driver { Size = Marshal.SizeOf(typeof(Driver)) };
        for (int i = 0; SetupDiEnumDriverInfoW(set, ref node, 1, i, ref driver); i++) if (Section(set, ref node, ref driver).Equals("WINUSB", StringComparison.OrdinalIgnoreCase)) return;
        throw new Exception("WinUSB is not in winusb.inf");
    }

    static void Pnp(string arguments)
    {
        using (var p = Process.Start(new ProcessStartInfo(Environment.SystemDirectory + @"\pnputil.exe", arguments) { UseShellExecute = false, CreateNoWindow = true })) if (!p.WaitForExit(20000)) throw new TimeoutException("pnputil " + arguments);
    }

    static bool Wait(Func<bool> ready, int seconds) { for (int i = 0; i < seconds * 10; i++) { if (ready()) return true; Thread.Sleep(100); } return false; }

    public static bool UsesWinUsb(string id)
    {
        bool used = false;
        With(id, (set, node, name) => used = Service(name).Equals("WINUSB",StringComparison.OrdinalIgnoreCase));
        return used;
    }

    public static bool Claimed(string id)
    {
        bool claimed = false;
        With(id, (set, node, name) => claimed = Service(name).Equals("WINUSB", StringComparison.OrdinalIgnoreCase));
        return claimed && Path(id) != null;
    }

    public static void Take(string id)
    {
        string instance = null;
        With(id, (set, node, name) =>
        {
            instance = name; var was = node.Class; SetClass(set, ref node, new Guid("88BAE032-5A81-49F0-BC3D-A4FF138216D6"));
            try { Driver d; bool reboot; Choose(set, ref node, out d); Check(DiInstallDevice(IntPtr.Zero, set, ref node, ref d, 0, out reboot), "DiInstallDevice"); if (reboot) throw new Exception("Windows wants a reboot"); }
            catch { SetClass(set, ref node, was); throw; }
            var key = SetupDiOpenDevRegKey(set, ref node, 1, 0, 1, 0x2001f); if (key == (IntPtr)(-1)) key = SetupDiCreateDevRegKeyW(set, ref node, 1, 0, 1, IntPtr.Zero, null);
            using (var k = RegistryKey.FromHandle(new SafeRegistryHandle(key, true))) k.SetValue("DeviceInterfaceGUIDs", new[] { Door.ToString("B") }, RegistryValueKind.MultiString);
        });
        Pnp("/restart-device \"" + instance + "\"");
        if (!Wait(() => Path(id) != null, 8)) throw new Exception("device did not open its door, service " + Service(instance));
    }

    public static void Give(string id)
    {
        string instance = null; Exception why = null;
        if (!Wait(() => { try { With(id, (set, node, name) => instance = name); return true; } catch (Exception e) { why = e; return false; } }, 5)) throw why;
        if (!Service(instance).Equals("WINUSB", StringComparison.OrdinalIgnoreCase)) return;
        Pnp("/remove-device \"" + instance + "\""); Pnp("/scan-devices");
        if (!Wait(() => { var s = Service(instance); return s != "" && !s.Equals("WINUSB", StringComparison.OrdinalIgnoreCase); }, 10)) throw new Exception("Windows did not take the device back, service '" + Service(instance) + "'");
    }

    static string Path(string id)
    {
        var door = Door; var set = SetupDiGetClassDevsW(ref door, null, IntPtr.Zero, 0x12); var o = new Opening { Size = Marshal.SizeOf(typeof(Opening)) }; var b = Marshal.AllocHGlobal(2048);
        try
        {
            for (int i = 0, n; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref door, i, ref o); i++)
            {
                Marshal.WriteInt32(b, 8); if (!SetupDiGetDeviceInterfaceDetailW(set, ref o, b, 2048, out n, IntPtr.Zero)) continue;
                var path = Marshal.PtrToStringUni(b + 4); if (path.IndexOf(Prefix(id), StringComparison.OrdinalIgnoreCase) >= 0) return path;
            }
            return null;
        }
        finally { Marshal.FreeHGlobal(b); SetupDiDestroyDeviceInfoList(set); }
    }

    public static SafeFileHandle Open(string id)
    {
        var path = Path(id); if (path == null) throw new IOException("device is not here");
        var f = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); Check(!f.IsInvalid, "open"); return f;
    }
}
