using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// Synthetic profiles only. Never invoke Send, Install or a valid helper request.
internal static class PanelSaveTests
{
    static int checks;
    static void Check(bool ok,string detail)
    {
        if (!ok) throw new Exception("Panel save: "+detail);
        ++checks;
    }

    internal static void Run()
    {
        checks=0;
        var old=new Dictionary<string,object> {
            {"user","Player2"}, {"size","1920x1080"}, {"scale",100}, {"monitor","ABC1234"}, {"sound",""},
            {"refreshRates",new Dictionary<string,int>{{"ABC1234",200},{"ABC1234#7&df67&UID108#",180}}},
            {"devices",new[]{"1234:ABCD"}},{"pauseDevices",new string[0]},
            {"allowTakeover",true},{"shareInput",false},{"reduceCpu",true},{"autoStart",true},
            {"appsOnly",false},{"pauseUserServices",false},{"unknownOnDisk",17},{"tune","gfx=1 ack=1"}
        };
        var proposed=new Dictionary<string,object>(old) {
            {"startApps",new[]{@"C:\Games\Demo.exe"}}, {"stopComponents",new[]{"Widgets"}},
            {"userServices",new[]{"CaptureService","OneSyncSvc"}},{"password","ignored"},{"extra","ignored"}
        };
        proposed["unknownOnDisk"]=99; proposed["tune"]="not editable";
        proposed["pauseDevices"]=new[]{"1234:ABCD"};
        var json=new JavaScriptSerializer();
        var wire=json.Deserialize<Dictionary<string,object>>(json.Serialize(proposed));
        var updated=PanelSave.Merge(old,wire,"");
        Check((int)updated["unknownOnDisk"]==17 && (string)updated["tune"]=="gfx=1 ack=1","preserve hidden fields");
        Check(!updated.ContainsKey("extra") && !updated.ContainsKey("password"),"reject unsolicited fields");
        Check(((string[])updated["pauseDevices"]).Length==1 && ((string[])old["pauseDevices"]).Length==0,"immutable source");
        Check(((string[])updated["userServices"]).Length==2,"per-user service options");
        Check((bool)PanelSave.Merge(old,proposed,"")["allowTakeover"],"typed UI values");
        var invalid=new Dictionary<string,object> {
            {"user","DifferentUser"},{"monitor","display\" another"},{"sound","bad\0audio"},
            {"scale",0},{"size","1920x0"},{"shareInput","true"},{"devices",new string[0]},
            {"pauseDevices",new[]{"0000:1234"}},{"stopComponents",new[]{"explorer"}},
            {"startApps",new[]{@"\\share\file.exe"}},{"userServices",new[]{"TermService"}},
            {"refreshRates",new Dictionary<string,int>{{"ABC1234",1001}}}
        };
        foreach (var item in invalid) {
            var request=new Dictionary<string,object>(wire);
            request[item.Key]=item.Value;
            bool refused=false;
            try { PanelSave.Merge(old,request,""); } catch (InvalidDataException) { refused=true; }
            Check(refused,"invalid "+item.Key);
        }
        var a=PanelSave.Fingerprint(Encoding.UTF8.GetBytes("{}"));
        Check(a.Length==64 && a!=PanelSave.Fingerprint(Encoding.UTF8.GetBytes("{ }")),"stale profile detection");
        foreach (var secret in new[] { "", "example\n\u3042\u00a3{test}" }) {
            string hash,received;
            using (var memory=new MemoryStream(PanelSave.Pack(a,json.Serialize(old),secret))) {
                var request=PanelSave.ReadRequest(memory,out hash,out received);
                Check(hash==a && secret==received && memory.Position==memory.Length,"wire fields");
                Check(!request.ContainsKey("password") && (string)request["user"]=="Player2","credentials separated");
            }
        }
        foreach (var bad in new[] { new byte[4],BitConverter.GetBytes(int.MaxValue),BitConverter.GetBytes(-1),
                                     new byte[]{1,0,0,0,10},new byte[]{2,0,0,0,42} }) {
            bool refused=false;
            try {
                string hash,received;
                using (var memory=new MemoryStream(bad)) PanelSave.ReadRequest(memory,out hash,out received);
            } catch (InvalidDataException) { refused=true; } catch (EndOfStreamException) { refused=true; }
            Check(refused,"invalid framing");
        }
        Check(PanelSave.Apply(new[]{"/apply-panel",@"..\other","123"})!=0,"invalid nonce");
        Check(PanelSave.Apply(new[]{"/apply-panel",new string('a',32),"0"})!=0,"invalid PID");
        Check(PanelSave.Apply(new[]{"/apply-panel",new string('a',32),"1","extra"})!=0,"extra argument");
        Console.WriteLine("Panel save passed {0} offline checks.",checks);
    }

#if PANEL_SAVE_OFFLINE
    static void Main() { Run(); }
#endif
}
