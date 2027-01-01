using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Web.Script.Serialization;

// This build never controls the original Seat service or imports its profile.
static class LabIsolation
{
    internal const string Name = "SeatLab";
    internal static string Conflict(bool stableStopped, Changed other, string[] devices)
    {
        if (!stableStopped) return "Close the regular seat and choose Stop service in its tray first.";
        if (other == null) return null;
        if (!other.parked || !other.Inactive || other.devices == null)
            return "Finish recovery in the regular Second Seat first.";
        if (other.devices.Intersect(devices, StringComparer.OrdinalIgnoreCase).Any())
            return "Release those devices in the regular Second Seat first.";
        return null;
    }

    internal static void RequireExclusive(string[] devices)
    {
        bool stopped = true;
        foreach (var service in ServiceController.GetServices())
            using (service) if (string.Equals(service.ServiceName,"Seat",StringComparison.OrdinalIgnoreCase))
                stopped = service.Status == ServiceControllerStatus.Stopped;

        Changed state = null;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Seat","changed.json");
        try {
            state = new JavaScriptSerializer().Deserialize<Changed>(File.ReadAllText(path));
            if (state == null) throw new InvalidDataException("Unable to check the regular seat.");
        } catch (FileNotFoundException) { } catch (DirectoryNotFoundException) { }

        string conflict = Conflict(stopped,state,devices);
        if (conflict != null) throw new InvalidOperationException(conflict);
    }
}

// Deliberately fixed capability list. No service name from a file or pipe
// reaches the Service Control Manager. Keep bit positions in sync with Rust.
static class UserServices
{
    internal static readonly string[] Names = { "CaptureService", "BcastDVRUserService", "CDPUserSvc", "OneSyncSvc" };
    internal static uint Mask(bool enabled,string[] selected)
    {
        uint result = 0;
        if (enabled && selected != null)
            for (int i=0; i<Names.Length; ++i)
                if (selected.Contains(Names[i], StringComparer.OrdinalIgnoreCase)) result |= 1u << i;
        return result;
    }

    const DllImportSearchPath SafePath = DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32;
    [DefaultDllImportSearchPaths(SafePath), DllImport("seatlab.dll",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    internal static extern ulong LabChildLogon(uint owner,uint child);
    [DefaultDllImportSearchPaths(SafePath), DllImport("seatlab.dll",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern ulong LabInstanceSuffix(uint owner,uint child,ulong logon);
    [DefaultDllImportSearchPaths(SafePath), DllImport("seatlab.dll",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern uint LabPauseLogon(uint owner,uint child,uint mask,ulong logon,ulong suffix);
    [DefaultDllImportSearchPaths(SafePath), DllImport("seatlab.dll",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern uint LabResumeLogon(uint owner,uint child,uint mask,ulong logon,ulong suffix);

    internal static bool Matches(Changed state,uint owner,uint child,ulong logon)
    {
        return state != null && owner != 0 && child != 0 && owner != child &&
            state.owner == owner && state.session == child && state.logon != 0 && state.logon == logon;
    }

    // Only the service thread calls this, once after startup. There is no
    // resident polling loop and no attempt to suppress Windows trigger starts.
    internal static string Describe(uint mask)
    {
        var list = Names.Where((n,i) => (mask & (1u << i)) != 0).ToArray();
        return list.Length == 0 ? "none" : string.Join(", ",list);
    }

    internal static void Pause(uint owner,uint child,uint mask)
    {
        if (mask==0) return;
        var state=Files.Changed();
        if (!Matches(state,owner,child,LabChildLogon(owner,child))) return;
        state.serviceSuffix=LabInstanceSuffix(owner,child,state.logon);
        if (state.serviceSuffix==0) { Files.Note("No unambiguous user service instance. Nothing paused."); return; }
        PauseChecked(state,mask,Files.Remember,LabPauseLogon);
        Files.Note("User services selected " + Describe(mask) + ", stop accepted for " + Describe(state.pausedServices));
    }

    internal static void PauseChecked(Changed state,uint mask,Action<Changed> save,Func<uint,uint,uint,ulong,ulong,uint> stop)
    {
        if (mask==0 || state.serviceSuffix==0 || state.pausedServices!=0 || !Matches(state,state.owner,state.session,state.logon)) return;
        // A crash mid-call is covered by sign-out of this exact logon during
        // recovery. Never manually start a service without an accepted stop request.
        state.serviceRequest = mask & 15u;
        if (state.serviceRequest == 0) return;
        save(state);
        state.pausedServices = stop(state.owner,state.session,state.serviceRequest,state.logon,state.serviceSuffix) & state.serviceRequest;
        state.serviceRequest = 0;
        save(state);
    }

    internal static void Resume(Changed state)
    {
        if (state == null || state.pausedServices==0 || !Matches(state,state.owner,state.session,LabChildLogon(state.owner,state.session))) return;
        ResumeChecked(state, Files.Remember, LabResumeLogon);
        Files.Note("User services still pending " + Describe(state.pausedServices));
    }

    internal static void ResumeChecked(Changed state,Action<Changed> save,Func<uint,uint,uint,ulong,ulong,uint> start)
    {
        if (state.serviceSuffix==0 || !Matches(state,state.owner,state.session,state.logon)) return;
        uint stopped = state.pausedServices & 15u;
        if (stopped==0) return;
        state.pausedServices = stopped & ~start(state.owner,state.session,stopped,state.logon,state.serviceSuffix);
        save(state);
    }
}
