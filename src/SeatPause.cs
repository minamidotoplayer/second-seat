using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

// While a game runs in the seat the file `hold` exists, so that background GPU jobs know the card is taken.
class SeatPause
{
    const string Why = "SeatLab: a game is running in the second seat"; static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);
    readonly Timer timer; readonly object sync = new object();
    SeatConfig profile; Phase? phase; DateTime played;

    public SeatPause() { timer = new Timer(_ => Tick()); }

    // Called on service state changes. The default profile needs no recurring
    // timer, process enumeration or disk reads while the seat is idle.
    public void Observe(Phase? now)
    {
        lock (sync)
        {
            phase = now;
            profile = null;
            timer.Change(now.HasValue && now != Phase.Opening ? 0 : Timeout.Infinite, Timeout.Infinite);
        }
    }

    void Tick()
    {
        lock (sync)
        {
            if (phase == null || phase == Phase.Opening) return;
            try
            {
                if (profile == null) profile = Files.Config();
                if (profile.TracksGames) Look(profile);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally
            {
                if (phase == Phase.Open && (profile == null || profile.TracksGames))
                    timer.Change(5000, Timeout.Infinite);
            }
        }
    }

    void Look(SeatConfig seat)
    {
        if (!Directory.Exists(Path.GetDirectoryName(seat.hold))) return;
        if (phase == Phase.Open && Playing(seat.games)) { played = DateTime.UtcNow; if (!File.Exists(seat.hold)) using (var f = new StreamWriter(File.Open(seat.hold, FileMode.CreateNew))) f.Write(Why); }
        else if ((phase != Phase.Open || DateTime.UtcNow - played > Patience) && File.Exists(seat.hold) && File.ReadAllText(seat.hold) == Why) File.Delete(seat.hold);
    }

    static bool Playing(string[] games)
    {
        int mine; using (var me = Process.GetCurrentProcess()) mine = me.SessionId; const int Services = 0;
        return games.SelectMany(g => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(g))).Aggregate(false, (found, p) => { using (p) return found | (p.SessionId != mine && p.SessionId != Services); });
    }
}
