using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// The service publishes transitions. The only timer is for the visible FPS
// readout. Read at most the tail of the viewer's log and skip audio telemetry.
static class OutputMeter
{
    static readonly Regex Tick = new Regex(@"(?m)^(\d\d:\d\d:\d\d\.\d+) shown (\d+) skipped \d+\r?$");
    internal static int? Parse(string tail, TimeSpan now)
    {
        var ticks = Tick.Matches(tail);
        if (ticks.Count < 2) return null;
        var last = ticks[ticks.Count-1]; var before = ticks[ticks.Count-2];
        TimeSpan a,b;
        int n;
        if (!TimeSpan.TryParseExact(before.Groups[1].Value,@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture,out a)
            || !TimeSpan.TryParseExact(last.Groups[1].Value,@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture,out b)
            || !int.TryParse(last.Groups[2].Value,out n)) return null;
        double age=(now-b).TotalSeconds, dt=(b-a).TotalSeconds;
        if (age < -86395) age+=86400;
        if (dt < -86395) dt+=86400;
        if (age < -0.15 || age > 4 || dt < .5 || dt > 4 || n > 4000) return null;
        return (int)Math.Round(n/dt);
    }

    internal static int? Read()
    {
        try {
            var path=Path.Combine(Files.Log,"show.log");
            using (var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                const int limit=1536;
                stream.Position=Math.Max(0,stream.Length-limit);
                var buf=new byte[limit];
                int n=stream.Read(buf,0,buf.Length);
                return Parse(Encoding.ASCII.GetString(buf,0,n),DateTime.Now.TimeOfDay);
            }
        } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
}

sealed class SeatBanner : Panel
{
    public string PhaseName="Connecting", User="", Model="", SizeInfo="", SessionMode="";
    public int? Rate, Output;
    internal static readonly Color Green=Ink.Hex(0x127652);
    internal const int W=492, H=174;
    public SeatBanner()
    {
        DoubleBuffered=true; BackColor=Ink.Paper;
        AccessibleRole=AccessibleRole.StatusBar;
    }
    internal static void Write(Graphics g, string value, float px, Color ink, int x, int y, int width, int height, bool bold=false)
    {
        using (var font=new Font(L10n.FontName(bold ? "Segoe UI Semibold" : "Segoe UI"),px,FontStyle.Regular,GraphicsUnit.Pixel))
        using (var brush=new SolidBrush(ink))
        using (var fmt=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            g.DrawString(value,font,brush,new RectangleF(x,y,width,height),fmt);
    }
    internal string Status
    {
        get {
            switch(PhaseName) {
                case "Open": return L10n.T("Seat 2 is live");
                case "Opening": return L10n.T("Opening seat 2");
                case "Closing": return L10n.T("Closing seat 2");
                case "Closed": return L10n.T("Ready to open");
                case "Parked": return L10n.T("Devices paused");
                case "Offline": return L10n.T("Service stopped");
                case "Failed": return L10n.T("Seat needs attention");
                case "Unavailable": return L10n.T("Service unavailable");
                default: return L10n.T("Connecting");
            }
        }
    }

    internal void UpdateOutput(int? fps)
    {
        if (Output==fps) return;
        Output=fps;
        Invalidate(new Rectangle(Width*350/W,Height*96/H,Width*126/W,Height*34/H));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.ScaleTransform(Width/(float)W,Height/(float)H);
        g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        var tint=PhaseName=="Open" || PhaseName=="Closed"?Green:PhaseName=="Offline"?Ink.Sub:Ink.Orange;
        using(var brush=new SolidBrush(tint)) g.FillEllipse(brush,22,22,9,9);
        Write(g,Status,22,Ink.Text,39,4,360,42,true);
        Write(g,string.Join("   ·   ",new[]{User,SessionMode}.Where(x=>!string.IsNullOrEmpty(x))),14,Ink.Sub,18,47,450,24);
        using(var rule=new Pen(Ink.Rule)) {g.DrawLine(rule,20,86,472,86);g.DrawLine(rule,20,166,472,166);}
        Write(g,Model,16,Ink.Text,18,99,180,28,true);
        Write(g,SizeInfo,13,Ink.Sub,18,127,178,22);
        Write(g,Rate.HasValue?L10n.F("{0} Hz",Rate.Value):L10n.T("Auto"),16,Ink.Text,211,99,120,28,true);
        Write(g,L10n.T("Refresh rate"),13,Ink.Sub,211,127,120,22);
        Write(g,Output.HasValue?Output.Value+" FPS":"—",16,Output.HasValue?Green:Ink.Text,357,99,115,28,true);
        Write(g,L10n.T("Viewer output"),13,Ink.Sub,357,127,116,22);
    }
}

sealed class PanelButton : Button
{
    bool hover, pressed;
    internal string Symbol, Kind;
    internal PanelButton(string kind)
    {
        DoubleBuffered=true; Kind=kind; Cursor=Cursors.Hand; FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
        Font=Ink.Strong; UseMnemonic=false;
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=pressed=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){pressed=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        float s=g.DpiX/96f;
        bool solid=Kind=="main"||Kind=="warn",hot=hover && Enabled;
        Color bg=!Enabled?Ink.Hex(0xe4e7e8):
            Kind=="warn"?(hot?Ink.Hex(0x96281d):Ink.Hex(0xb43023)):
            solid?(hot?Ink.Hex(0xff904d):Ink.Orange):hot?Ink.Hex(0xeaeef0):Color.White;
        Color fg=!Enabled?Ink.Sub:Kind=="warn"?Color.White:Kind=="danger"?Ink.Hex(0xa32a20):Ink.Text;
        if (pressed && hot) bg=ControlPaint.Dark(bg,.06f);
        g.Clear(Ink.Paper);
        Ink.Fill(g,bg,0,0,Width,Height,8*s);
        if (!solid && Enabled)
            using(var border=new Pen(Ink.Border,s)) using(var box=Ink.Box(s/2,s/2,Width-s,Height-s,8*s)) g.DrawPath(border,box);
        var icon=Symbol==null?0:Text.Length==0?20*s:26*s;
        float l=(Width-icon-(Text.Length==0?0:g.MeasureString(Text,Ink.LocalFont(Font)).Width))/2;
        if (Symbol!=null) Ink.Symbol(g,Symbol,fg,Math.Max(2,l),(Height-19*s)/2,19*s);
        if (Text.Length>0) Ink.Write(g,Text,Font,new RectangleF(icon,0,Width-icon,Height),fg,StringAlignment.Center);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),fg,bg);
    }
}

sealed class ControlCenter : Panel
{
    internal static string Caption { get {return L10n.T("Second Seat  /  Control");} }
    internal const int ReturnToOwner=0x8034;
    internal string SavedMonitor { get {return string.IsNullOrEmpty(displayId) ? null : displayId;} }
    [DllImport("user32")] static extern bool PostMessageW(IntPtr window,int msg,IntPtr wp,IntPtr lp);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr dpi);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowW(string cls,string title);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr window,int how);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessageW(IntPtr w,int message,IntPtr wp,IntPtr lp);

    readonly SeatBanner header=new SeatBanner();
    internal Control Header { get {return header;} }
    readonly SeatLabel note=new SeatLabel(), service=new SeatLabel(), mode=new SeatLabel();
    readonly PanelButton main=new PanelButton("main"), alternate=new PanelButton("secondary"),
        desktop=new PanelButton("secondary"), resume=new PanelButton("secondary"),
        power=new PanelButton("secondary");
    readonly System.Windows.Forms.Timer meter=new System.Windows.Forms.Timer {Interval=1000};
    readonly ToolTip hints=new ToolTip();
    readonly ControlClient client;
    readonly Action<string> simulation;
    string phase="Connecting", detail="", confirmation="", displayId="";
    string noteKey;
    bool noteWarning;
    SeatConfig config=new SeatConfig();
    bool canResume, canRelease, automatic, busy, valid;
    int revision;

    [STAThread] static void Main()
    {
        bool first;
        using (var single=new Mutex(true,@"Local\SecondSeatLabControl",out first)) {
            SetProcessDpiAwarenessContext((IntPtr)(-4));
            if (!first) {
                // The existing window may use another language.
                var old=L10n.ControlTitles.Select(title=>FindWindowW(null,title)).FirstOrDefault(w=>w!=IntPtr.Zero);
                if (old!=IntPtr.Zero) {
                    ShowWindow(old,9);
                    PostMessageW(old,ReturnToOwner,IntPtr.Zero,IntPtr.Zero);
                    SetForegroundWindow(old);
                }
                return;
            }
            Application.EnableVisualStyles();
            try {using (var form=new SetupForm(new ControlCenter(null))) Application.Run(form);}
            catch(Exception e){MessageBox.Show(L10n.Status(e.Message),"Second Seat",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
    }

    internal bool Editable { get {return !busy && (phase=="Closed" || phase=="Parked" || phase=="Failed" || phase=="Offline");} }
    internal event Action StateChanged;
    internal bool Unsaved;
    internal void Saved(){Tell("Saved. Changes apply when you next open the seat.");}
    internal void RefreshProfile() {Observe(phase,detail);}
    internal void Connect() {if(client!=null)client.Start();}
    internal void CancelAsk(){confirmation=""; Render();}

    // Repaint in place. Keep the live meter, unsaved edits, confirmations
    // and the latest transient notice without reconnecting to the service.
    internal void TranslateControl()
    {
        var title=FindForm();
        if(title!=null)title.Text=Caption;
        var key=noteKey; var warning=noteWarning;
        TranslateHeader();
        Render();
        if(key!=null)Tell(key,warning);
    }

    void TranslateHeader()
    {
        if(string.IsNullOrEmpty(displayId))header.Model=L10n.T("No display");
        header.SessionMode=valid ? L10n.T(config.appsOnly?"Apps only":"Windows desktop") : "";
        header.AccessibleName=header.Status+", "+header.User+", "+header.Model;
        header.Invalidate();
    }

    // Tests inject a command recorder. Only the normal entry point creates
    // a real pipe connection. The test form never starts or stops a service.
    internal ControlCenter(Action<string> recorder)
    {
        simulation=recorder; Ink.StyleTips(hints);
        SuspendLayout(); Size=new Size(492,444);
        BackColor=Ink.Paper; Font=Ink.Body; DoubleBuffered=true;
        header.SetBounds(0,0,492,174); Controls.Add(header);
        header.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left){
            ReleaseCapture(); SendMessageW(FindForm().Handle,0xa1,(IntPtr)2,IntPtr.Zero);
        }};
        Place(main,20,260,278,41); Place(alternate,307,260,165,41);
        Place(note,20,307,452,59); note.Font=Ink.Small; note.ForeColor=Ink.Sub;
        Place(desktop,20,189,220,36); Place(resume,251,189,221,36);
        Place(mode,20,180,452,55); mode.Font=Ink.Body; mode.ForeColor=Ink.Sub;
        Place(new Panel {BackColor=Ink.Rule},20,386,452,1);
        Place(service,35,393,266,45); service.Font=Ink.Small; service.ForeColor=Ink.Text;
        Place(power,307,398,165,34);
        foreach (var b in new[]{main,alternate,desktop,resume,power})
            b.Click+=(s,e)=>Dispatch((string)((Button)s).Tag);
        meter.Tick+=(s,e)=>header.UpdateOutput(OutputMeter.Read());
        VisibleChanged+=(s,e)=>UpdateMeter();
        Disposed+=(s,e)=>{if(client!=null)client.Dispose();meter.Dispose();hints.Dispose();};
        if (recorder==null) {
            client=new ControlClient((p,d)=>{
                try {if(IsHandleCreated && !IsDisposed) BeginInvoke((Action)(()=> {if(!IsDisposed) Observe(p,d);}));}
                catch(InvalidOperationException) {}
            });
        }
        Render(); ResumeLayout(true);
    }

    internal void UpdateMeter()
    {
        if(IsDisposed || simulation!=null)return;
        var form=FindForm();
        meter.Enabled=Visible && phase=="Open" && form!=null && form.WindowState!=FormWindowState.Minimized;
        header.UpdateOutput(meter.Enabled?OutputMeter.Read():null);
    }

    void Place(Control c,int x,int y,int w,int h)
    {
        c.SetBounds(x,y,w,h); Controls.Add(c);
        var label=c as Label;
        if(label!=null){label.UseMnemonic=false;label.TextAlign=ContentAlignment.MiddleLeft;}
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics; g.ScaleTransform(ClientSize.Width/492f,ClientSize.Height/444f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color lamp=phase=="Offline" || phase=="Unavailable" ? Ink.Sub : phase=="Connecting"?Ink.Orange:Ink.Hex(0x10815c);
        using(var b=new SolidBrush(lamp))g.FillEllipse(b,21,412,7,7);
    }

    async void ResolveMonitor(string id)
    {
        try {
            var name=await Task.Run(()=>Hardware.SpareMonitors().Where(m=>m.Value==id).Select(m=>m.Name).FirstOrDefault());
            if(!IsDisposed && displayId==id && !string.IsNullOrEmpty(name)){
                header.Model=name.Split('(')[0].Trim(); TranslateHeader();
            }
        } catch(Exception) { } // The saved display ID remains usable offline.
    }

    internal void Observe(string state,string text)
    {
        if(phase!=state){confirmation="";revision++;}
        phase=state; detail=text??"";
        if(simulation==null){
            try {
                var saved=Files.Config();
                if(saved==null) throw new InvalidDataException();
                config=saved; automatic=Setup.AutoStart;
                var journal=Files.Changed();
                canResume=journal!=null && journal.pausedServices!=0;
                canRelease=journal!=null && journal.devices!=null && journal.devices.Count>0;
                valid=true;
            } catch(Exception) {config=new SeatConfig(); valid=false; canRelease=canResume=false;}
        }
        if(displayId!=config.monitor) {
            displayId=config.monitor; header.Model=displayId;
            if(simulation==null && !string.IsNullOrEmpty(displayId)) ResolveMonitor(displayId);
        }
        header.User=config.user??"";
        header.SizeInfo=(config.size??"").Replace("x"," × ");
        var rate=config.RateFor(config.monitor);
        var live=Regex.Match(detail,@"^(\d{2,4}) Hz\b");
        if(phase=="Open" && live.Success)rate=int.Parse(live.Groups[1].Value);
        header.Rate=rate==0?(int?)null:rate;
        header.PhaseName=phase;
        TranslateHeader();
        UpdateMeter();
        Render();
        if(StateChanged!=null)StateChanged();
    }

    internal void Sample(string state,SeatConfig profile,bool pending)
    {
        if(simulation==null) throw new InvalidOperationException();
        config=profile; automatic=true; valid=true; canResume=pending; canRelease=state=="Parked";
        Observe(state,state=="Open"?"200 Hz":state=="Opening"?"Waiting for the desktop":"");
        if(state=="Open")header.UpdateOutput(60);
    }

    void ButtonState(PanelButton button,string text,string command,string icon=null)
    {
        if(text==null)command=null;
        button.Visible=text!=null;button.Text=text==null?"":L10n.T(text);button.Tag=command;button.Symbol=icon;
        button.Enabled=!busy && command!=null;button.AccessibleName=button.Text;
        button.Invalidate();
    }

    void Tell(string value,bool warning=false)
    {
        noteKey=value; noteWarning=warning;
        note.Text=L10n.Status(value);note.ForeColor=warning?Ink.Hex(0x9d3021):Ink.Sub;
        hints.SetToolTip(note,note.Text);
    }

    bool Active { get {return phase=="Open" || phase=="Opening" || phase=="Closing";} }

    void Render()
    {
        bool open=phase=="Open", offline=phase=="Offline", failed=phase=="Failed";
        bool waiting=phase=="Connecting"||phase=="Unavailable";
        bool ask=confirmation!="";
        bool shared=open && valid && config.CanUseMainInput;
        main.Kind="main"; power.Kind="secondary";
        string primary=offline?"Start service":open?(shared?"Control seat 2":"Close seat"):
            phase=="Opening"?"Cancel opening":phase=="Closing"?"Closing…":
            phase=="Unavailable"?"Unavailable":waiting?"Connecting…":failed?"Try again":"Open seat";
        string action=waiting || phase=="Closing"?null:offline?"start":open && shared?"switch":
            Active?"close":valid?"open":null;
        ButtonState(main,primary,action,action=="switch"?"keys":action=="open"?"monitor":null);
        ButtonState(alternate,shared?"Close seat":(canRelease && ControlClient.Allowed(phase,"release"))?"Release devices":null,
            shared?"close":"release");
        if(alternate.Text.Length==0)main.Width=alternate.Right-main.Left;
        else main.Width=alternate.Left-main.Left-(int)Math.Round(ClientSize.Width*9/492.0);
        ButtonState(desktop,open&&valid&&config.appsOnly?"Start desktop":null,"desktop","monitor");
        ButtonState(resume,open&&canResume?"Resume services":null,"resume-services");
        resume.Left=desktop.Text.Length==0?desktop.Left:desktop.Right+(int)Math.Round(ClientSize.Width*11/492.0);
        mode.Visible=desktop.Text.Length==0 && resume.Text.Length==0;
        var summary=L10n.T(config.shareInput?"Main mouse & keyboard":"Dedicated USB");
        if(config.reduceCpu)summary+="   ·   "+L10n.T("Reduced RDP CPU");
        int apps=config.startApps==null?0:config.startApps.Length;
        if(apps>0)summary+="\n"+L10n.F(apps==1?"{0} startup app":"{0} startup apps",apps);
        mode.Text=valid && !waiting?summary:"";
        service.Text=phase=="Unavailable"?L10n.T("Service unavailable"):waiting?L10n.T("Checking service"):
            L10n.T(offline?"Service stopped":"Service running")+"    ·    "+L10n.T(automatic?"Starts with Windows":"Manual start");
        ButtonState(power,waiting || Active || offline?null:"Stop service","stop");
        if(ask) {
            var stop=confirmation=="stop";
            // The destructive action must never appear under the first click.
            var accept=stop || shared ? main : power;
            var back=accept==main ? alternate : main;
            accept.Kind="warn"; back.Kind="secondary";
            ButtonState(accept,stop?"Stop service now":"Sign out and close","confirm");
            ButtonState(back,"Go back","cancel");
            if(accept==main) {
                main.Width=alternate.Left-main.Left-(int)Math.Round(ClientSize.Width*9/492.0);
                power.Enabled=false;
            }
            desktop.Enabled=resume.Enabled=false;
            Tell(stop?"The service will release connected USB devices. You can start it here again.":
                "Closing signs out the second user. Save any open work first.",true);
        } else if(waiting || failed || phase=="Opening" || phase=="Closing")
            Tell(detail.Length==0?"Waiting for the service.":detail,failed||phase=="Unavailable");
        else if(!valid) Tell("The profile could not be read. Check the installed settings.",true);
        else if(open) Tell(shared?"Use Ctrl + Alt + F10 to switch control between desktops.":"Dedicated USB input is active.");
        else if(Unsaved) Tell("Edits are pending. Opening a seat uses the saved settings.",true);
        else if(offline) Tell("Start the service to make the second seat available.");
        else if(phase=="Parked") Tell("Dedicated devices stay paused until you release them or open seat 2.");
        else Tell("Windows on the second display move to your main desktop.");
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key==Keys.Escape && confirmation!="") {Dispatch("cancel"); return true;}
        return base.ProcessCmdKey(ref msg,key);
    }

    async void Dispatch(string command)
    {
        if (busy || command==null) return;
        if(command=="cancel"){confirmation="";Render();return;}
        if(command=="close"||command=="stop"){
            confirmation=command;Render();((string)main.Tag=="cancel"?main:alternate).Focus();return;
        }
        if(command=="confirm"){
            if(confirmation=="")return;
            command=confirmation;confirmation="";
        }
        if(simulation!=null){simulation(command);Render();return;}
        busy=true;Render();if(StateChanged!=null)StateChanged();
        string message=null;bool warning=false;
        var ticket=revision;
        try {
            if (command=="start" || command=="stop") {
                Tell("Waiting for Windows…");
                using(var p=ControlClient.Manage(command)){
                    await Task.Run(()=>p.WaitForExit());
                    if(IsDisposed)return;
                    if(p.ExitCode!=0)throw new InvalidOperationException("Windows could not finish this action.");
                }
            } else if(!client.Send(command)){
                warning=true;message=command=="switch"?"Input is not ready. Try Ctrl + Alt + F10 on the main keyboard.":"The service is no longer ready for that action.";
            } else {
                if(command=="desktop")message="Requested the Windows desktop on seat 2.";
                if(command=="switch")message="If a banner appears, click it. Ctrl + Alt + F10 returns control.";
                await Task.Delay(650);
            }
        } catch(System.ComponentModel.Win32Exception e) {
            warning=true;message=e.NativeErrorCode==1223?"Windows approval was cancelled.":e.Message;
        } catch(Exception e) {warning=true;message=e.Message;}
        finally {
            busy=false;
            if(!IsDisposed){
                Render(); if(StateChanged!=null)StateChanged();
                if(ticket==revision && message!=null)Tell(message,warning);
            }
        }
    }
}
