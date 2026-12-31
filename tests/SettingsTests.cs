using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

class SettingsTests
{
    static int errors;
    static void Check(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); errors++; } }
    static int Main()
    {
        var json = new JavaScriptSerializer();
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
