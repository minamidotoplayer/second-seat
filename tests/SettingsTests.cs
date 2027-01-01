using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

class SettingsTests
{
    static int errors;
    static void Check(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); errors++; } }
    static void CheckLab(JavaScriptSerializer json)
    {
        var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var command="\"" + System.IO.Path.Combine(programFiles,"SeatLab","SeatLab.exe") + "\" service S-1-5-21-1-2-3-1001";
        Check(Setup.IsLabCommand(command) && !Setup.IsLabCommand(command.Replace("SeatLab","Seat")) &&
            !Setup.IsLabCommand(command+" extra") && !Setup.IsLabCommand(null), "only update this Lab installation");
        var dedicated = new SeatConfig { devices=new[]{"AAAA:0001","BBBB:0002"} };
        Check(dedicated.InputCommands().SequenceEqual(new[]{"devices AAAA:0001 BBBB:0002"}),"dedicated seats can opt out of takeover");
        dedicated.allowTakeover=true;
        var both = json.Deserialize<SeatConfig>(json.Serialize(dedicated));
        Check(both.InputCommands().SequenceEqual(new[]{"devices AAAA:0001 BBBB:0002","shared"}),"temporary takeover keeps dedicated devices available");
        both.shareInput=true; both.allowTakeover=false;
        Check(both.InputCommands().SequenceEqual(new[]{"shared"}) && both.ActiveDevices.Length==0,"main devices alone never claim USB");
        Check(SeatDoor.Name=="seat-lab" && System.IO.Path.GetFileName(Files.Data)=="SeatLab", "lab namespace");
        Check(!json.Deserialize<SeatConfig>("{}").pauseUserServices, "service pause defaults off");
        var profile=new SeatConfig {userServices=new[]{"CDPUserSvc","unknown","TermService","CaptureService","CDPUserSvc"}};
        Check(profile.ServiceMask==0, "master off keeps choices inactive");
        profile.pauseUserServices = true;
        Check(json.Deserialize<SeatConfig>(json.Serialize(profile)).ServiceMask==5,"allowlist and profile round trip");
        Check(UserServices.Mask(true,new[]{"OneSyncSvc","BcastDVRUserService"})==10 && UserServices.Mask(true,null)==0, "service bit layout");
        Check(UserServices.Mask(true,new[]{"CaptureService_abc","AudioSrv","Seat","SeatLab","WinDefend","TermService"})==0,"no instance names or common services");
        var state=new Changed {owner=1,session=6,logon=1234,serviceSuffix=0x187};
        Check(UserServices.Matches(state,1,6,1234),"session matches");
        Check(!UserServices.Matches(state,1,6,2222) && !UserServices.Matches(state,6,1,1234),"reject recycled and swapped IDs");
        var steps=new List<string>();
        Action<Changed> save=x=>steps.Add("save "+x.serviceRequest+"/"+x.pausedServices);
        UserServices.PauseChecked(state,0x105,save,(o,c,m,l,s)=>{
            Check(o==1 && c==6 && m==5 && l==1234 && s==0x187,"verify target and masked options");
            steps.Add("pause");return 0x104;
        });
        Check(steps.SequenceEqual(new[]{"save 5/0","pause","save 0/4"}),"write ahead and record only successful changes");
        state=json.Deserialize<Changed>(json.Serialize(state));
        UserServices.ResumeChecked(state,save,(o,c,m,l,s)=>{Check(m==4 && s==0x187,"resume only confirmed stops");return 0u;});
        Check(state.pausedServices==4,"failed resumes remain retryable");
        UserServices.ResumeChecked(state,save,(o,c,m,l,s)=>m);
        UserServices.ResumeChecked(state,save,(o,c,m,l,s)=>{throw new Exception("repeated start");});
        Check(state.pausedServices==0,"resume idempotent");
        foreach (var invalid in new[]{new Changed(),new Changed{owner=2,session=2,logon=9,serviceSuffix=1},new Changed{owner=1,session=2,logon=0,serviceSuffix=1}}) {
            UserServices.PauseChecked(invalid,15,save,(o,c,m,l,s)=>{throw new Exception("invalid pause");});
        }
        var stable = new Changed { parked=true, devices=new List<string>{"ABCD:0001"} };
        Check(LabIsolation.Conflict(false,null,new string[0])!=null,"block running production service");
        Check(LabIsolation.Conflict(true,stable,new string[0])==null,"parked production devices unrelated to shared mode");
        Check(LabIsolation.Conflict(true,stable,new[]{"abcd:0001"})!=null,"block overlapping USB assignments");
        stable.owner=9;
        Check(LabIsolation.Conflict(true,stable,new string[0])!=null,"block live or recovering production desktop");

        var board=new Board();
        long revision=0;
        Check(board.Next(ref revision,()=>false)=="Closed|","initial pipe message");
        bool gone=false;
        string next="unexpected";
        var thread=new System.Threading.Thread(()=>{next=board.Next(ref revision,()=>System.Threading.Volatile.Read(ref gone));});
        thread.IsBackground=true; thread.Start();
        System.Threading.Volatile.Write(ref gone,true); board.Disconnect();
        Check(thread.Join(1200) && next==null, "disconnected readers leave without a polling timer");
        board.Show(Phase.Open,"test");
        Check(board.Next(ref revision,()=>false)=="Open|test","state changes wake readers");
    }

    static int Main()
    {
        var json = new JavaScriptSerializer();
        CheckLab(json);
        var text = "{\"monitor\":\"M1\",\"devices\":[\"0001:0001\",\"0002:0002\"],\"refreshRates\":{\"M1\":200,\"M2\":144},\"pauseDevices\":[\"0001:0001\"]}";
        var seat = json.Deserialize<SeatConfig>(text);
        var saved = json.Serialize(seat);
        Check(seat.CaptureArguments(200).EndsWith("200 audio") && seat.ViewArguments().EndsWith("audio \"\""), "audio shares the two video workers");
        seat.tune = "ear=0";
        Check(!seat.CaptureArguments(200).Contains("audio") && !seat.ViewArguments().Contains("audio"), "legacy sound skips both audio threads");
        seat.tune = "";
        seat.sound = "Test \"display\" Audio";
        Check(seat.ViewArguments().EndsWith("audio \"Test \\\"display\\\" Audio\""), "quoted output names");
        Check(!seat.TracksGames, "no periodic game scan in the default profile");
        Check(saved.Contains("\"refreshRates\"") && saved.Contains("\"M2\":144"), "monitor preferences survive a settings round trip");
        Check(saved.Contains("\"pauseDevices\":[\"0001:0001\"]"), "only the selected USB device stays off");
        Check(Enum.GetNames(typeof(Phase)).Contains("Parked"), "tray distinguishes closed seat with inactive devices");
        Check(typeof(Changed).GetMethod("ReturnDevices") != null, "recovery has a separate manual release path");
        Check(typeof(SetupForm).GetField("refresh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null, "monitor has a refresh selector");
        Check(typeof(SeatTray).GetField("release", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null, "tray has a release command");
        Check(seat.RateFor("M1") == 200 && seat.RateFor("M2") == 144 && seat.RateFor("other") == 0, "selection by monitor");
        Check(SeatConfig.Interval(200) == 5 && SeatConfig.Interval(144) == 6 && SeatConfig.Interval(60) == 16, "child compositor feeds selected physical rate");
        var old = json.Deserialize<SeatConfig>("{\"monitor\":\"old\"}");
        Check(old.RateFor("old") == 0 && old.pauseDevices.Length == 0, "existing profiles follow Windows and return input");
        var undo = new Changed { monitor = "M1", devices = seat.devices.ToList() };
        var returned = new List<string>();
        var failed = undo.ReturnDevices(seat.pauseDevices, returned.Add, Console.WriteLine);
        Check(failed.Count == 0 && returned.SequenceEqual(new[]{"0002:0002"}) && undo.parked && undo.devices.SequenceEqual(seat.pauseDevices), "only keyboard returned");
        undo = json.Deserialize<Changed>(json.Serialize(undo));
        Check(undo.monitor == "M1" && json.Deserialize<Changed>("{}").monitor == null, "remember the seat display and support old journals");
        undo.ReturnDevices(null, returned.Add, Console.WriteLine);
        Check(!undo.parked && undo.devices.Count == 0 && returned.Last() == "0001:0001", "manual release after reading journal");
        undo = new Changed { devices = new List<string> { "shared", "shared" } };
        undo.ReturnDevices(new[]{"shared","unrelated"}, returned.Add, Console.WriteLine);
        Check(undo.parked && undo.devices.SequenceEqual(new[]{"shared"}), "shared receiver stays as a single device");
        var log = new List<string>();
        failed = undo.ReturnDevices(null, id => { throw new Exception("disconnected"); }, log.Add);
        Check(!undo.parked && failed.Count == 1 && log.Count == 1 && undo.devices.SequenceEqual(failed), "failed return remains recoverable");
        undo.ReturnDevices(null, returned.Add, Console.WriteLine);
        Check(!undo.parked && undo.devices.Count == 0, "retry clears recovery state");
        undo = new Changed { devices = seat.devices.ToList() };
        undo.ReturnDevices(seat.devices, returned.Add, Console.WriteLine);
        Check(undo.parked && undo.devices.SequenceEqual(seat.devices), "both devices remain off");
        Check(!old.shareInput && !old.appsOnly && old.startApps.Length == 0 && !old.reduceCpu, "older profiles retain desktop and input behavior");
        seat.shareInput = true;
        Check(seat.ActiveDevices.Length == 0 && seat.devices.Length == 2, "shared mode leaves the old USB picks intact");
        seat.shareInput = false;
        Check(seat.ActiveDevices.Length == 2, "dedicated devices can return without reselection");
        var empty = new Changed { devices = new List<string>{"offline"} };
        empty.ReturnDevices(null, x => { throw new Exception(); }, Console.WriteLine, x => false);
        Check(empty.parked && empty.devices.Single() == "offline" && empty.Inactive, "do not lose unplugged WinUSB recovery state");
        empty.session = 4;
        Check(!empty.Inactive, "an active child always blocks updates");
        Check(!SeatConfig.CanStop(Phase.Open) && !SeatConfig.CanStop(Phase.Opening) && SeatConfig.CanStop(Phase.Parked), "service stop guard");
        Check(!SeatApps.ValidProgram(@"\\server\apps\demo.exe") && !SeatApps.ValidProgram("cmd.exe") &&
              !SeatApps.ValidProgram(@"C:\bin\x.exe -unsafe") && SeatApps.ValidProgram(@"C:\Local Tools\Player.exe"), "local application paths only");
        Check(!SeatApps.MayStop("lsass") && !SeatApps.MayStop("dwm") && !SeatApps.MayStop("explorer") && SeatApps.MayStop("Widgets"), "optional components are explicitly scoped");
        Check(!SeatApps.IsTarget(1,1,1) && !SeatApps.IsTarget(0,0,1) && SeatApps.IsTarget(7,7,1) && !SeatApps.IsTarget(1,7,1), "only the second session");
        var toggles = new List<string>();
        var keys = new SharedButtons((k,down,repeat) => toggles.Add(k + "/" + down + "/" + repeat), (flags,x,y) => toggles.Add("mouse" + flags));
        keys.Key(17, true); keys.Key(17, true); keys.Key(70, false); keys.Buttons(1); keys.Release(); keys.Release();
        Check(toggles.SequenceEqual(new[]{"17/1/0","17/1/1","mouse36864","17/0/0","mouse4096"}), "focus loss releases held keyboard and mouse exactly once");
        Check(SharedButtons.Scan(0x14b0000) == 0x14b && SharedButtons.Scan(0x1e0000) == 0x1e, "extended keys and letters");
        if (errors == 0) Console.WriteLine("Settings and device tests passed.");
        return errors;
    }
}
