using System;

// Offline checks. Compile with SeatDoor.cs and ControlClient.cs. Do not start
// the reader, open a real pipe or pass a supported action to the setup helper.
static class ControlClientTests
{
    internal static int Main()
    {
        int checks = 0;
        var commands = new[] { "open", "close", "switch", "release", "desktop", "resume-services" };
        var states = new[] {
            "Closed", "Opening", "Open", "Closing", "Failed", "Parked",
            "Offline", "Connecting", "Unavailable", "", null
        };
        foreach (var state in states) {
            string[] expected = new string[0];
            if (state=="Closed") expected = new[] { "open" };
            if (state=="Opening") expected = new[] { "close" };
            if (state=="Open") expected = new[] { "close", "switch", "desktop", "resume-services" };
            if (state=="Parked" || state=="Failed") expected = new[] { "open", "release" };
            foreach (var command in commands) {
                if (ControlClient.Allowed(state,command) != (Array.IndexOf(expected,command)>=0))
                    throw new Exception("Unexpected action " + command + " in " + state);
                ++checks;
            }
            foreach (var command in new[] { null, "", "test", "see", "cpu on", "cpu off", "close\nopen",
                                            "switch\r\n", "OPEN", "open ", "start", "/stop-service" }) {
                if (ControlClient.Allowed(state,command)) throw new Exception("Unexpected command accepted.");
                ++checks;
            }
        }
        using (var client = new ControlClient((phase,text) => { throw new Exception("Unexpected event"); })) {
            foreach (var command in commands) {
                if (client.Send(command)) throw new Exception("Sent while disconnected.");
                ++checks;
            }
        }
        Console.WriteLine("Second Seat control policy passed {0} checks.",checks);
        return 0;
    }
}
