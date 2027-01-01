using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Render only synthetic data. The recorder replaces every service action.
static class ControlTests
{
    [DllImport("user32")] static extern bool ShowWindow(IntPtr window,int how);
    static string folder;
    static void Check(bool ok,string name) { if(!ok) throw new Exception(name); }
    static void Save(ControlCenter panel,string name)
    {
        if(string.IsNullOrEmpty(folder))return;
        using(var image=new Bitmap(panel.Width,panel.Height)) {
            panel.DrawToBitmap(image,new Rectangle(Point.Empty,panel.Size));
            image.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    [STAThread] static int Main(string[] args)
    {
        ControlClientTests.Main();
        var now=new TimeSpan(12,0,2);
        string line="12:00:00.500 shown 180 skipped 15\r\nsound 3\r\n12:00:01.500 shown 197 skipped 2\r\n";
        Check(OutputMeter.Parse(line,now)==197,"viewer count");
        Check(OutputMeter.Parse(line,now.Add(TimeSpan.FromSeconds(5)))==null,"stale count");
        Check(OutputMeter.Parse(line.Replace("197","9999999999"),now)==null,"bad count");
        Check(OutputMeter.Parse("12:00:01.500 shown 20 skipped 0",now)==null,"one tick");
        Check(OutputMeter.Parse(line.Replace("12:00:00","23:59:59").Replace("12:00:01","00:00:00"),TimeSpan.FromSeconds(1))==197,"midnight");
        Check(OutputMeter.Parse(line.Replace("01.500","01.000"),now)==394,"elapsed time");
        if(args.Length==1) folder=args[0];
        Application.EnableVisualStyles();
        var sent=new List<string>();
        var profile=new SeatConfig { user="Player 2",monitor="Gaming Display",size="1920x1080",
            appsOnly=true,shareInput=true,reduceCpu=true,startApps=new[]{"Game.exe"} };
        profile.refreshRates[profile.monitor]=200;
        using(var panel=new ControlCenter(sent.Add)) {
            panel.StartPosition=FormStartPosition.Manual;
            panel.Location=new Point(-23000,-23000);
            panel.ShowInTaskbar=false;
            var h=panel.Handle;
            Check(panel.Left < -20000,"off screen");
            ShowWindow(h,4);panel.CreateControl();Application.DoEvents();
            var buttons=panel.Controls.OfType<Button>();
            Func<string,Button> button=text=>buttons.Single(b=>b.Text==text && b.Visible);
            Action<string> click=text=>{ Check(button(text).Enabled,text); button(text).PerformClick(); };
            Check(!button("Connecting…").Enabled,"connection");
            panel.Sample("Offline",profile,false); Save(panel,"panel-offline"); click("Start service");
            panel.Sample("Closed",profile,false); Save(panel,"panel-closed"); click("Stop service");
            Check(sent.Count==1,"stop confirmed first"); click("Go back");click("Stop service");click("Stop service now");
            click("Settings");click("Open seat");
            panel.Sample("Opening",profile,false);click("Cancel opening");click("Go back");
            panel.Sample("Open",profile,true);Save(panel,"panel");
            Check(!buttons.Any(b=>b.Visible && b.Text=="Stop service"),"disable stop while active");
            click("View settings");click("Control seat 2");click("Start desktop");click("Resume services");
            click("Close seat");Check(sent.Count==8 && !button("View settings").Enabled,"confirm sign out");
            Save(panel,"panel-confirm");click("Go back");click("Close seat");click("Sign out and close");
            panel.Sample("Closing",profile,false);Check(!button("Closing…").Enabled,"closing");
            panel.Sample("Parked",profile,false);click("Release devices");
            panel.Sample("Failed",profile,false);click("Try again");
            profile.appsOnly=profile.shareInput=false;panel.Sample("Open",profile,false);
            Check(button("Close seat").Enabled && !buttons.Any(b=>b.Visible && b.Text=="Start desktop"),"dedicated devices");
            var close=button("Close seat").Bounds;
            click("Close seat");
            Check(!close.IntersectsWith(button("Sign out and close").Bounds),"no accidental double click");
            panel.Sample("Closed",profile,false);
            Check(button("Open seat").Enabled,"stale confirmation discarded");
            panel.Sample("Unavailable",profile,false);
            Check(!buttons.Any(b=>b.Visible && b.Enabled),"unavailable");
            panel.Close();
        }
        Check(string.Join(",",sent)=="start,stop,settings,open,settings,switch,desktop,resume-services,close,release,open","button routing");
        Console.WriteLine("Passed viewer timing, control window states, confirmations, routing and close.");
        return 0;
    }
}
