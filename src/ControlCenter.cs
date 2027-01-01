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
    internal static readonly Color Green=Ink.Hex(0x71e0ad);
    internal const int W=704, H=250;
    public SeatBanner()
    {
        DoubleBuffered=true; BackColor=Ink.Rail;
        AccessibleRole=AccessibleRole.StatusBar;
    }
    internal static void Write(Graphics g, string value, float px, Color ink, int x, int y, int width, int height, bool bold=false)
    {
        using (var font=new Font(bold ? "Segoe UI Semibold" : "Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel))
        using (var brush=new SolidBrush(ink))
        using (var fmt=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            g.DrawString(value,font,brush,new RectangleF(x,y,width,height),fmt);
    }
    internal string Status
    {
        get {
            switch(PhaseName) {
                case "Open": return "Seat 2 is live";
                case "Opening": return "Opening seat 2";
                case "Closing": return "Closing seat 2";
                case "Closed": return "Ready to open";
                case "Parked": return "Devices paused";
                case "Offline": return "Service stopped";
                case "Failed": return "Seat needs attention";
                case "Unavailable": return "Service unavailable";
                default: return "Connecting";
            }
        }
    }

    internal void UpdateOutput(int? fps)
    {
        if (Output==fps) return;
        Output=fps;
        Invalidate(new Rectangle(0,Height*176/H,Width*430/W,Height*69/H));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.ScaleTransform(Width/(float)W,Height/(float)H);
        g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using (var bg=new LinearGradientBrush(new Point(0,0),new Point(W,H),Ink.Hex(0x1b2025),Ink.Hex(0x28333b))) g.FillRectangle(bg,0,0,W,H);
        if (e.ClipRectangle.Right > 440*Width/W) {
            using (var dot=new SolidBrush(Ink.Hex(0x47535d)))
                for (int i=0;i<16;i++) for (int j=0;j<12;j++) g.FillEllipse(dot,433+i*16,60+j*15,1.7f,1.7f);
            var art=g.Save(); g.TranslateTransform(451,-12); g.ScaleTransform(.61f,.61f);
            SeatPreview.Station(g); g.Restore(art);
        }
        Ink.Fill(g,Ink.Orange,30,23,21,15,3);
        Ink.Fill(g,BackColor,37,28,26,20,4);
        Ink.Fill(g,Color.White,40,31,20,14,2);
        Ink.Fill(g,Color.White,45,47,10,2,1);
        Write(g,"Second Seat",19,Color.White,70,17,134,34,true);
        Ink.Fill(g,Ink.Orange,193,23,43,22,4);
        Write(g,"LAB",13,Ink.Rail,201,22,39,23,true);
        var tint=PhaseName=="Open"?Green:PhaseName=="Closed"?Color.White:Ink.Orange;
        using(var brush=new SolidBrush(tint)) g.FillEllipse(brush,33,96,11,11);
        Write(g,Status,34,Color.White,53,71,390,56,true);
        var detail=string.Join("    /    ",new[]{User,SessionMode}.Where(x=>!string.IsNullOrEmpty(x)));
        Write(g,detail,16,Ink.Hex(0xc7d1d8),29,125,402,30);
        Write(g,Model,18,Color.White,29,177,177,30,true);
        Write(g,SizeInfo,14,Ink.Hex(0xb7c2ce),29,206,173,23);
        Write(g,Rate.HasValue?Rate.Value+" Hz":"Auto",19,Color.White,200,177,104,30,true);
        Write(g,"Refresh rate",14,Ink.Hex(0xb7c2ce),200,206,108,23);
        Write(g,Output.HasValue?Output.Value+" FPS":"—",19,Output.HasValue?Green:Color.White,321,177,115,30,true);
        Write(g,"Viewer output",14,Ink.Hex(0xb7c2ce),321,206,116,23);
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
        bool title=Kind=="window",solid=Kind=="main"||Kind=="warn",hot=hover && Enabled;
        Color bg=title?(hot?Ink.Hex(0x404c57):Ink.Rail):!Enabled?Ink.Hex(0xe4e7e8):
            Kind=="warn"?(hot?Ink.Hex(0x96281d):Ink.Hex(0xb43023)):
            solid?(hot?Ink.Hex(0xff904d):Ink.Orange):hot?Ink.Hex(0xeaeef0):Color.White;
        Color fg=title?Color.White:!Enabled?Ink.Sub:Kind=="warn"?Color.White:Kind=="danger"?Ink.Hex(0xa32a20):Ink.Text;
        if (pressed && hot) bg=ControlPaint.Dark(bg,.06f);
        g.Clear(title?Ink.Hex(0x263039):Ink.Paper);
        Ink.Fill(g,bg,0,0,Width,Height,8*s);
        if (!title && !solid && Enabled)
            using(var border=new Pen(Ink.Border,s)) using(var box=Ink.Box(s/2,s/2,Width-s,Height-s,8*s)) g.DrawPath(border,box);
        var icon=Symbol==null?0:Text.Length==0?20*s:26*s;
        float l=(Width-icon-(Text.Length==0?0:g.MeasureString(Text,Font).Width))/2;
        if (Symbol!=null) Ink.Symbol(g,Symbol,fg,Math.Max(2,l),(Height-19*s)/2,19*s);
        if (Text.Length>0) Ink.Write(g,Text,Font,new RectangleF(icon,0,Width-icon,Height),fg,StringAlignment.Center);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),fg,bg);
    }
}

sealed class ControlCenter : Form
{
    const string Caption="Second Seat Lab  /  Control";
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr dpi);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowW(string cls,string title);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr window,int how);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessageW(IntPtr w,int message,IntPtr wp,IntPtr lp);

    readonly SeatBanner header=new SeatBanner();
    readonly SeatLabel note=new SeatLabel(), service=new SeatLabel(), mode=new SeatLabel();
    readonly PanelButton main=new PanelButton("main"), alternate=new PanelButton("secondary"),
        settings=new PanelButton("secondary"), desktop=new PanelButton("secondary"), resume=new PanelButton("secondary"),
        power=new PanelButton("secondary"), minimize=new PanelButton("window"), dismiss=new PanelButton("window");
    readonly System.Windows.Forms.Timer meter=new System.Windows.Forms.Timer {Interval=1000};
    readonly ToolTip hints=new ToolTip();
    readonly ControlClient client;
    readonly Action<string> simulation;
    string phase="Connecting", detail="", confirmation="", displayId="";
    SeatConfig config=new SeatConfig();
    bool canResume, canRelease, automatic, busy, valid;
    int revision;

    [STAThread] static void Main()
    {
        bool first;
        using (var single=new Mutex(true,@"Local\SecondSeatLabControl",out first)) {
            SetProcessDpiAwarenessContext((IntPtr)(-4));
            if (!first) {
                var old=FindWindowW(null,Caption);
                if (old!=IntPtr.Zero) {ShowWindow(old,9); SetForegroundWindow(old);}
                return;
            }
            Application.EnableVisualStyles();
            using (var form=new ControlCenter(null)) Application.Run(form);
        }
    }

    // Tests inject a command recorder. Only the normal entry point creates
    // a real pipe connection. The test form never starts or stops a service.
    internal ControlCenter(Action<string> recorder)
    {
        simulation=recorder;
        Ink.StyleTips(hints);
        SuspendLayout();
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(704,505); StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.None; Text=Caption; BackColor=Ink.Paper; Font=Ink.Body;
        DoubleBuffered=true; KeyPreview=true;
        Icon=Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        header.SetBounds(0,0,704,250); Controls.Add(header);
        header.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left){
            ReleaseCapture(); SendMessageW(Handle,0xa1,(IntPtr)2,IntPtr.Zero);
        }};
        Place(main,30,272,283,48); Place(alternate,325,272,164,48); Place(settings,501,272,173,48);
        Place(note,31,325,642,48); note.Font=Ink.Body; note.ForeColor=Ink.Sub;
        Place(desktop,30,378,193,40); Place(resume,233,378,191,40);
        Place(mode,31,378,642,40); mode.Font=Ink.Body; mode.ForeColor=Ink.Sub;
        var line=new Panel { BackColor=Ink.Rule }; Place(line,0,438,704,1);
        Place(service,49,451,448,42); service.Font=Ink.Body; service.ForeColor=Ink.Text;
        Place(power,501,451,173,41);
        header.Controls.Add(minimize); header.Controls.Add(dismiss);
        minimize.SetBounds(615,12,35,35); dismiss.SetBounds(655,12,35,35);
        minimize.AccessibleName="Minimize"; minimize.Symbol="min";
        dismiss.AccessibleName="Close window"; dismiss.Symbol="close";
        dismiss.Click+=(s,e)=>Close(); minimize.Click+=(s,e)=>WindowState=FormWindowState.Minimized;
        hints.SetToolTip(dismiss,"Close the control window and leave the seat running.");
        foreach (var b in new[]{main,alternate,desktop,resume,settings,power})
            b.Click+=(s,e)=>Dispatch((string)((Button)s).Tag);
        meter.Tick+=(s,e)=>{ if(WindowState!=FormWindowState.Minimized) header.UpdateOutput(OutputMeter.Read()); };
        FormClosed+=(s,e)=>{if(client!=null)client.Dispose();meter.Dispose();hints.Dispose();};
        if (recorder==null) {
            client=new ControlClient((p,d)=>{
                try {if(IsHandleCreated && !IsDisposed) BeginInvoke((Action)(()=> {if(!IsDisposed) Observe(p,d);}));}
                catch(InvalidOperationException) {}
            });
            Shown+=(s,e)=>client.Start();
        }
        Render(); ResumeLayout(true);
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
        var g=e.Graphics; g.ScaleTransform(ClientSize.Width/704f,ClientSize.Height/505f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color lamp=phase=="Offline" || phase=="Unavailable" ? Ink.Sub : phase=="Connecting"?Ink.Orange:Ink.Hex(0x10815c);
        using(var b=new SolidBrush(lamp))g.FillEllipse(b,31,468,9,9);
    }

    async void ResolveMonitor(string id)
    {
        try {
            var name=await Task.Run(()=>Hardware.SpareMonitors().Where(m=>m.Value==id).Select(m=>m.Name).FirstOrDefault());
            if(!IsDisposed && displayId==id && !string.IsNullOrEmpty(name)){
                header.Model=name.Split('(')[0].Trim(); header.Invalidate();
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
            displayId=config.monitor; header.Model=displayId??"No display";
            if(simulation==null && !string.IsNullOrEmpty(displayId)) ResolveMonitor(displayId);
        }
        header.User=config.user??"";
        header.SizeInfo=(config.size??"").Replace("x"," × ");
        header.SessionMode=config.appsOnly?"Apps only":"Windows desktop";
        var rate=config.RateFor(config.monitor);
        var live=Regex.Match(detail,@"^(\d{2,4}) Hz\b");
        if(phase=="Open" && live.Success)rate=int.Parse(live.Groups[1].Value);
        header.Rate=rate==0?(int?)null:rate;
        header.PhaseName=phase; header.AccessibleName=header.Status+", "+header.User+", "+header.Model;
        header.Invalidate();
        meter.Enabled=simulation==null && phase=="Open";
        header.UpdateOutput(meter.Enabled?OutputMeter.Read():null);
        Render();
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
        button.Visible=text!=null;button.Text=text??"";button.Tag=command;button.Symbol=icon;
        button.Enabled=!busy && command!=null;button.AccessibleName=text??"";
        button.Invalidate();
    }

    void Tell(string value,bool warning=false)
    {
        note.Text=value;note.ForeColor=warning?Ink.Hex(0x9d3021):Ink.Sub;
        hints.SetToolTip(note,value);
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
        ButtonState(settings,Active?"View settings":"Settings",waiting?null:"settings","sliders");
        if(alternate.Text.Length==0)main.Width=alternate.Right-main.Left;
        else main.Width=alternate.Left-main.Left-(int)Math.Round(ClientSize.Width*12/704.0);
        ButtonState(desktop,open&&valid&&config.appsOnly?"Start desktop":null,"desktop","monitor");
        ButtonState(resume,open&&canResume?"Resume services":null,"resume-services");
        resume.Left=desktop.Text.Length==0?desktop.Left:desktop.Right+(int)Math.Round(ClientSize.Width*10/704.0);
        mode.Visible=desktop.Text.Length==0 && resume.Text.Length==0;
        var summary=config.shareInput?"Main mouse and keyboard":"Dedicated USB";
        if(config.reduceCpu)summary+="    /    Reduced RDP CPU";
        int apps=config.startApps==null?0:config.startApps.Length;
        if(apps>0)summary+="    /    "+apps+" startup app"+(apps==1?"":"s");
        mode.Text=valid && !waiting?summary:"";
        service.Text=phase=="Unavailable"?"Service unavailable":waiting?"Checking service":
            (offline?"Service stopped":"Service running")+(automatic?"    ·    Starts with Windows":"    ·    Manual start");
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
                main.Width=alternate.Left-main.Left-(int)Math.Round(ClientSize.Width*12/704.0);
                power.Enabled=false;
            }
            settings.Enabled=desktop.Enabled=resume.Enabled=false;
            Tell(stop?"The service will release connected USB devices. You can start it here again.":
                "Closing signs out the second user. Save any open work first.",true);
        } else if(waiting || failed || phase=="Opening" || phase=="Closing")
            Tell(detail.Length==0?"Waiting for the Lab service.":detail,failed||phase=="Unavailable");
        else if(!valid) Tell("The Lab profile could not be read. Check the installed settings.",true);
        else if(open) Tell(shared?"Use Ctrl + Alt + F10 to switch control between desktops.":"Dedicated USB input is active.");
        else if(offline) Tell("Start the service to make the second seat available.");
        else if(phase=="Parked") Tell("Dedicated devices stay paused until you release them or open seat 2.");
        else Tell("Opening seat 2 moves your windows to the main desktop.");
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
        busy=true;Render();
        string message=null;bool warning=false;
        var ticket=revision;
        try {
            if(command=="settings" && Active) {
                Setup.Inspect=true;
                try {using(var view=new SetupForm())view.ShowDialog(this);}
                finally {Setup.Inspect=false;}
            } else if (command=="settings" || command=="start" || command=="stop") {
                Tell("Waiting for Windows…");
                using(var p=ControlClient.Manage(command)){
                    await Task.Run(()=>p.WaitForExit());
                    if(IsDisposed)return;
                    if(p.ExitCode!=0)throw new InvalidOperationException("Windows could not finish this action.");
                }
                if(command=="settings") Observe(phase,detail);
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
                Render();
                if(ticket==revision && message!=null)Tell(message,warning);
            }
        }
    }
}
