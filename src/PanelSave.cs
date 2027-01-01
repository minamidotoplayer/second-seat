using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// The unelevated panel serves a single request to its own installed Setup
// child. No settings, account names or passwords in process arguments.
internal static class PanelSave
{
    const string Prefix = "seat-lab-edit-";
    const int Limit = 128 * 1024, Timeout = 15000;
    const int Untrusted = 10, Stale = 11, Password = 12, Active = 13, Invalid = 14, Failed = 15;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    static readonly string[] Flags = { "shareInput","allowTakeover","reduceCpu","appsOnly","autoStart","pauseUserServices" };
    static readonly string[] Editable = Flags.Concat(new[] {
        "user","monitor","sound","size","scale","refreshRates","devices","pauseDevices",
        "startApps","stopComponents","userServices"
    }).ToArray();

    internal static string Fingerprint(byte[] profile)
    {
        using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(profile)).Replace("-","");
    }

    static Dictionary<string,object> Profile(string hash)
    {
        string path=Path.Combine(Files.Data,"seat.json");
        if (((File.GetAttributes(Files.Data)|File.GetAttributes(path))&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("The installed settings path is redirected.");
        var raw=File.ReadAllBytes(path);
        if (Fingerprint(raw)!=hash) return null;
        return Json().Deserialize<Dictionary<string,object>>(Utf8.GetString(raw).TrimStart('\ufeff'));
    }

    static JavaScriptSerializer Json()
    {
        return new JavaScriptSerializer { MaxJsonLength=Limit, RecursionLimit=10 };
    }

    static Dictionary<string,object> Changes(Dictionary<string,object> proposed)
    {
        return Editable.Where(proposed.ContainsKey).ToDictionary(key=>key,key=>proposed[key]);
    }

    static string Text(Dictionary<string,object> values, string name, int maximum)
    {
        object item;
        var value=values.TryGetValue(name,out item) ? item as string : null;
        if (value==null || value.Length>maximum || value.Any(char.IsControl) ||
            (name!="sound" && string.IsNullOrWhiteSpace(value)))
            throw new InvalidDataException("Check the "+name+" setting.");
        return value;
    }

    static string[] Items(Dictionary<string,object> values,string name,int limit,Func<string,bool> valid)
    {
        object item;
        if (!values.TryGetValue(name,out item)) return new string[0];
        var list=item as IList;
        if (list==null || list.Count>limit || list.Cast<object>().Any(v=>!(v is string) || !valid((string)v)))
            throw new InvalidDataException("Check the "+name+" selection.");
        return list.Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    static bool MonitorId(string id) { return id!=null && Regex.IsMatch(id,@"\A[a-zA-Z0-9_][a-zA-Z0-9_.+&#-]{0,511}\z"); }
    static bool Device(string id) { return Regex.IsMatch(id,@"\A[0-9A-Fa-f]{4}:[0-9A-Fa-f]{4}\z"); }

    // Rebuild the edit from the existing profile. Unexposed options such as
    // tuning, game lists and hold paths can only come from the installed file.
    internal static Dictionary<string,object> Merge(Dictionary<string,object> existing,
        Dictionary<string,object> proposed,string password)
    {
        var result=new Dictionary<string,object>(existing);
        foreach (var key in result.Keys.Where(k=>k.Equals("password",StringComparison.OrdinalIgnoreCase)).ToArray())
            result.Remove(key);
        foreach (var item in Changes(proposed)) result[item.Key]=item.Value;
        foreach (var flag in Flags)
            if (!result.ContainsKey(flag) || !(result[flag] is bool)) throw new InvalidDataException("Check the "+flag+" option.");

        var user=Text(result,"user",256);
        if (user!=user.Trim() || user.IndexOfAny(new[]{'\\','/'})>=0) throw new InvalidDataException("Choose a local Windows account.");
        object prior;
        if (password==null || password.Length>512 || password.IndexOf('\0')>=0 ||
            (password.Length==0 && (!existing.TryGetValue("user",out prior) ||
                !string.Equals(user,prior as string,StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Enter the Windows password for this account.");

        Text(result,"sound",512);
        object scale;
        if (!MonitorId(Text(result,"monitor",512)) ||
            !Regex.IsMatch(Text(result,"size",11),@"\A[1-9][0-9]{2,4}x[1-9][0-9]{2,4}\z") ||
            ((string)result["size"]).Split('x').Any(s=>int.Parse(s,CultureInfo.InvariantCulture)>32768) ||
            !result.TryGetValue("scale",out scale) || !(scale is int) || (int)scale<100 || (int)scale>500)
            throw new InvalidDataException("Check the monitor, resolution and scale.");
        object map;
        var rates=result.TryGetValue("refreshRates",out map) ? map as IDictionary : null;
        if (rates==null || rates.Count>128) throw new InvalidDataException("Check the saved refresh rates.");
        foreach (DictionaryEntry pair in rates)
            if (!MonitorId(pair.Key as string) || !(pair.Value is int) || (int)pair.Value<24 || (int)pair.Value>1000)
                throw new InvalidDataException("Check the saved refresh rates.");

        var devices=Items(result,"devices",2,Device);
        if (!(bool)result["shareInput"] && devices.Length==0)
            throw new InvalidDataException("Select dedicated USB devices or use shared input.");
        result["devices"]=devices;
        result["pauseDevices"]=Items(result,"pauseDevices",2,id=>devices.Contains(id,StringComparer.OrdinalIgnoreCase));
        result["startApps"]=Items(result,"startApps",24,SeatApps.ValidProgram);
        result["stopComponents"]=Items(result,"stopComponents",SeatApps.Optional.Length,SeatApps.MayStop);
        result["userServices"]=Items(result,"userServices",UserServices.Names.Length,
            name=>UserServices.Names.Contains(name,StringComparer.OrdinalIgnoreCase));
        return result;
    }

    [DllImport("kernel32")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("kernel32")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint id);
    [DllImport("kernel32")] static extern bool GetNamedPipeServerSessionId(SafePipeHandle pipe,out uint session);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int length);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(int access,bool inherit,uint pid);
    [DllImport("advapi32")] static extern bool OpenProcessToken(IntPtr process,int access,out IntPtr token);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    static readonly string Bin=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SeatLab");
    static readonly string Panel=Path.Combine(Bin,"SeatLabControl.exe"), Helper=Path.Combine(Bin,"Setup.exe");

    static SecurityIdentifier CheckInstall(bool panel)
    {
        var assembly=Assembly.GetExecutingAssembly();
        using (var process=Process.GetCurrentProcess())
        using (var identity=WindowsIdentity.GetCurrent())
        using (var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SeatLab")) {
            if (process.SessionId==0 || process.SessionId!=WTSGetActiveConsoleSessionId() ||
                !string.Equals(assembly.Location,panel?Panel:Helper,StringComparison.OrdinalIgnoreCase) ||
                !Path.IsPathRooted(Bin) || key==null ||
                new[]{Bin,Panel,Helper}.Any(path=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) ||
                AssemblyName.GetAssemblyName(panel?Helper:Panel).Version!=assembly.GetName().Version)
                throw new InvalidOperationException("Use the matching installed Lab panel and setup.");
            var owner=Account.AtTheScreen();
            string expected="\""+Path.Combine(Bin,"SeatLab.exe")+"\" service "+owner.Value;
            if (!string.Equals(key.GetValue("ImagePath") as string,expected,StringComparison.OrdinalIgnoreCase) ||
                (panel ? identity.User!=owner : !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)))
                throw new InvalidOperationException("Use the Lab panel from the main account.");
            return owner;
        }
    }

    static bool Peer(uint pid,string path,SecurityIdentifier owner)
    {
        IntPtr process=OpenProcess(0x1000,false,pid),token=IntPtr.Zero; // QUERY_LIMITED_INFORMATION
        if (process==IntPtr.Zero) return false;
        try {
            int n=1024; var name=new StringBuilder(n);
            if (!QueryFullProcessImageName(process,0,name,ref n) ||
                !path.Equals(name.ToString(),StringComparison.OrdinalIgnoreCase)) return false;
            if (owner==null) return true; // Setup may run as a different administrator.
            if (!OpenProcessToken(process,8,out token)) return false;
            using (var user=new WindowsIdentity(token)) return user.User==owner;
        } finally {
            if (token!=IntPtr.Zero) CloseHandle(token);
            CloseHandle(process);
        }
    }

    static byte[] Receive(Stream pipe,int size,Stopwatch elapsed)
    {
        if (size<1 || size>Limit) throw new InvalidDataException();
        var bytes=new byte[size];
        for (int offset=0;offset<size;) {
            var remaining=Timeout-elapsed.ElapsedMilliseconds;
            if (remaining<=0) throw new TimeoutException();
            var op=pipe.ReadAsync(bytes,offset,size-offset);
            if (!op.Wait((int)remaining)) throw new TimeoutException();
            if (op.Result==0) throw new EndOfStreamException();
            offset+=op.Result;
        }
        return bytes;
    }

    // Length-prefixed UTF-8. JSON escapes embedded newlines. The final field
    // is kept out of the settings dictionary and may itself contain newlines.
    internal static byte[] Pack(string hash,string json,string password)
    {
        var prefix=hash+"\n"+json+"\n";
        int size=Utf8.GetByteCount(prefix)+Utf8.GetByteCount(password);
        if (size>Limit) throw new InvalidDataException("The selected settings are too large.");
        var bytes=new byte[size+4];
        BitConverter.GetBytes(size).CopyTo(bytes,0);
        int at=4+Utf8.GetBytes(prefix,0,prefix.Length,bytes,4);
        Utf8.GetBytes(password,0,password.Length,bytes,at);
        return bytes;
    }

    internal static Dictionary<string,object> ReadRequest(Stream pipe,out string hash,out string password)
    {
        var elapsed=Stopwatch.StartNew();
        var packet=Receive(pipe,BitConverter.ToInt32(Receive(pipe,4,elapsed),0),elapsed);
        try {
            int first=Array.IndexOf(packet,(byte)10), second=Array.IndexOf(packet,(byte)10,first+1);
            if (first!=64 || second<=first+1) throw new InvalidDataException();
            hash=Utf8.GetString(packet,0,first);
            password=Utf8.GetString(packet,second+1,packet.Length-second-1);
            return Json().Deserialize<Dictionary<string,object>>(Utf8.GetString(packet,first+1,second-first-1));
        } finally { Array.Clear(packet,0,packet.Length); }
    }

    static void CheckResult(int code)
    {
        if (code==0) return;
        throw new InvalidOperationException(
            code==Stale ? "Settings changed. Reopen the panel before saving." :
            code==Active ? "Close seat 2 before saving." :
            code==Password ? "Check the second Windows account and password." :
            code==Invalid ? "Check the settings and try again." :
            code==Untrusted ? "Cannot verify the installed Lab editor." :
            "Windows could not save the Lab settings.");
    }

    internal static void Send(Dictionary<string,object> settings,string password,string originalHash)
    {
        var owner=CheckInstall(true);
        var current=Profile(originalHash);
        if (current==null) CheckResult(Stale);
        Merge(current,settings,password);
        var json=Json().Serialize(Changes(settings));

        var acl=new PipeSecurity();
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        acl.AddAccessRule(new PipeAccessRule(owner,PipeAccessRights.ReadWrite,AccessControlType.Allow));
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),
            PipeAccessRights.ReadWrite,AccessControlType.Allow));
        var nonce=Guid.NewGuid().ToString("N");
        using (var self=Process.GetCurrentProcess())
        using (var pipe=new NamedPipeServerStream(Prefix+nonce,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,4096,4096,acl)) {
            var info=new ProcessStartInfo(Helper,"/apply-panel "+nonce+" "+self.Id.ToString(CultureInfo.InvariantCulture))
                { UseShellExecute=true,WorkingDirectory=Bin };
            Process helper;
            try { helper=Process.Start(info); }
            catch (Win32Exception error) {
                if (error.NativeErrorCode==1223) throw new OperationCanceledException("Save canceled. Your settings are unchanged.");
                throw;
            }
            if (helper==null) throw new InvalidOperationException("Could not start the Lab editor.");
            using (helper) {
                var connection=pipe.BeginWaitForConnection(null,null);
                var elapsed=Stopwatch.StartNew();
                while (!connection.AsyncWaitHandle.WaitOne(150)) {
                    if (helper.HasExited || elapsed.ElapsedMilliseconds>=Timeout) CheckResult(Untrusted);
                }
                pipe.EndWaitForConnection(connection);
                var pid=Pipes.ProcessOf(pipe);
                if (helper.HasExited || pid!=helper.Id || Pipes.SessionOf(pipe)!=self.SessionId ||
                    !Peer(pid,Helper,null)) CheckResult(Untrusted);
                var bytes=Pack(originalHash,json,password);
                try {
                    if (!pipe.WriteAsync(bytes,0,bytes.Length).Wait(Timeout)) throw new TimeoutException();
                } finally { Array.Clear(bytes,0,bytes.Length); }
                if (!helper.WaitForExit(60000)) throw new TimeoutException("Saving is taking longer than expected. Reopen the panel to check.");
                CheckResult(helper.ExitCode);
            }
        }
    }

    internal static int Apply(string[] args)
    {
        uint expected;
        if (args==null || args.Length!=3 || args[0]!="/apply-panel" || args[1]==null ||
            !Regex.IsMatch(args[1],@"\A[0-9a-f]{32}\z") ||
            !uint.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out expected) || expected==0) return Untrusted;
        try {
            var owner=CheckInstall(false);
            using (var pipe=new NamedPipeClientStream(".",Prefix+args[1],PipeDirection.InOut,
                PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
                pipe.Connect(Timeout);
                uint pid,session;
                if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid) || pid!=expected ||
                    !GetNamedPipeServerSessionId(pipe.SafePipeHandle,out session) || session!=WTSGetActiveConsoleSessionId() ||
                    !Peer(pid,Panel,owner)) return Untrusted;
                string hash,password;
                var edits=ReadRequest(pipe,out hash,out password);
                if (CheckInstall(false)!=owner) return Untrusted;
                var current=Profile(hash);
                if (current==null) return Stale;
                if (password.Length==0 && !Setup.KnowsPassword) return Password;
                var updated=Merge(current,edits,password);
                // editOnly prevents install, unpack and service restarts.
                // Setup.Install verifies every supplied password with Account.Ready.
                Setup.Install(updated,password,true);
                return 0;
            }
        } catch (InvalidDataException) { return Invalid; }
          catch (Exception e) {
            if (e.Message=="Close the seat first.") return Active;
            if (e.Message.StartsWith("Windows did not accept this account") ||
                e.Message.StartsWith("Choose an existing second") || e.Message.StartsWith("The second seat needs")) return Password;
            return Failed;
        }
    }
}
