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
    static void Save(Form panel,string name)
    {
        if(string.IsNullOrEmpty(folder))return;
        using(var image=new Bitmap(panel.Width,panel.Height)) {
            panel.DrawToBitmap(image,new Rectangle(Point.Empty,panel.Size));
            image.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    [STAThread] static int Main(string[] args)
    {
        L10n.Select("zh-Hans",false);
        Check(L10n.Zh && L10n.T("Language")=="语言","simplified Chinese");
        L10n.Select("ru",false);
        Check(L10n.Status("Enter the Windows password for Alice.")=="Введите пароль Windows для Alice.","account text stays intact");
        Check(L10n.Status("200 Hz · 12:34")=="200 Гц · 12:34","live status");
        Check(L10n.Status("Unknown")=="Unknown","unknown status");
        L10n.Select("unsupported",false);
        Check(L10n.Code=="en","unknown preference falls back to English");
        ControlClientTests.Main();
        PanelSaveTests.Run();
        var work=new Rectangle(-1920,30,1920,1050);
        var box=new Size(664,444);
        var stranded=new Rectangle(2548,1413,664,444);
        var returned=FirstSeatDisplay.Fit(work,stranded,box,false);
        Check(returned==new Rectangle(-1292,333,664,444),"recover off-screen control panel");
        Check(FirstSeatDisplay.Fit(work,returned,box,false)==returned,"preserve owner position");
        Check(FirstSeatDisplay.Fit(work,new Rectangle(-50,800,664,444),box,false)==new Rectangle(-664,636,664,444),"clamp at edge");
        Check(FirstSeatDisplay.Fit(new Rectangle(0,0,500,360),stranded,box,true)==new Rectangle(0,0,500,360),"small owner screen");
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
        Setup.Preview=true;
        var home=new ControlCenter(sent.Add);
        using(var panel=new SetupForm(home)) {
            panel.StartPosition=FormStartPosition.Manual;
            panel.Location=new Point(-23000,-23000);
            panel.ShowInTaskbar=false;
            var h=panel.Handle;
            Check(panel.Left < -20000,"off screen");
            ShowWindow(h,4);panel.CreateControl();Application.DoEvents();
            var buttons=home.Controls.OfType<Button>();
            Func<string,Button> button=text=>buttons.Single(b=>b.Text==text && b.Visible);
            Action<string> click=text=>{ Check(button(text).Enabled,text); button(text).PerformClick(); };
            Check(!button("Connecting…").Enabled,"connection");
            home.Sample("Offline",profile,false); Save(panel,"panel-offline"); click("Start service");
            home.Sample("Closed",profile,false); Save(panel,"panel-closed"); click("Stop service");
            Check(sent.Count==1,"stop confirmed first"); click("Go back");click("Stop service");click("Stop service now");
            var flags=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Func<string,object> field=k=>typeof(SetupForm).GetField(k,flags).GetValue(panel);
            var tabs=(SeatSection[])field("sections");
            var auto=(CheckBox)field("autoService");
            Check(panel.homeTab.Chosen && home.Visible && tabs.Length==6,"one dashboard");
            for(int i=0;i<tabs.Length;i++){
                tabs[i].PerformClick();
                Check(tabs[i].Chosen && !home.Visible && panel.Handle==h && !panel.homeTab.Chosen,"inline page");
                Save(panel,"compact"+i);
            }
            Check(auto.Visible && auto.Enabled,"editable when closed");
            auto.Checked=true;
            panel.homeTab.PerformClick();
            Check(home.Unsaved && home.Visible && !auto.Visible,"draft retained");
            Save(panel,"panel-draft");
            click("Open seat");
            home.Sample("Opening",profile,false);click("Cancel opening");click("Go back");
            home.Sample("Open",profile,true);Save(panel,"panel");
            var menu=(ContextMenuStrip)field("languages");
            Action<string> select=code=>{
                var item=menu.Items.OfType<ToolStripMenuItem>().Single(i=>(string)i.Tag==code);
                item.PerformClick();
                Check(item.Checked && menu.Items.OfType<ToolStripMenuItem>().Count(i=>i.Checked)==1,"one checked language");
                Check(panel.Text==ControlCenter.Caption && home.Unsaved && panel.Handle==h && auto.Checked,"translated in place");
                Check(button(L10n.T("Close seat")).Enabled && sent.Count==3,"switch without service requests");
            };
            select("ru"); Save(panel,"home-ru");
            select("zh-CN"); Save(panel,"home-zh");
            select("en");
            Check(!buttons.Any(b=>b.Visible && b.Text=="Stop service"),"disable stop while active");
            tabs[5].PerformClick();
            Check(auto.Visible && !auto.Enabled && auto.Checked,"read only, retained values");
            panel.homeTab.PerformClick();
            click("Control seat 2");click("Start desktop");click("Resume services");
            click("Close seat");Check(sent.Count==6 && !button("Start desktop").Enabled,"confirm sign out");
            Save(panel,"panel-confirm");click("Go back");click("Close seat");click("Sign out and close");
            home.Sample("Closing",profile,false);Check(!button("Closing…").Enabled,"closing");
            home.Sample("Parked",profile,false);click("Release devices");
            home.Sample("Failed",profile,false);click("Try again");
            profile.appsOnly=profile.shareInput=false;home.Sample("Open",profile,false);
            Check(button("Close seat").Enabled && !buttons.Any(b=>b.Visible && b.Text=="Start desktop"),"dedicated devices");
            var close=button("Close seat").Bounds;
            click("Close seat");
            Check(!close.IntersectsWith(button("Sign out and close").Bounds),"no accidental double click");
            home.Sample("Closed",profile,false);
            Check(button("Open seat").Enabled,"stale confirmation discarded");
            home.Sample("Unavailable",profile,false);
            Check(!buttons.Any(b=>b.Visible && b.Enabled),"unavailable");
            panel.Close();
        }
        Check(string.Join(",",sent)=="start,stop,open,switch,desktop,resume-services,close,release,open","button routing");
        Console.WriteLine("Passed viewer timing, control window states, confirmations, routing and close.");
        return 0;
    }
}
