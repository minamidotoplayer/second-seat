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
        if (errors == 0) Console.WriteLine("Settings and device tests passed.");
        return errors;
    }
}
