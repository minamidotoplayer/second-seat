using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The form keeps native editors, tab navigation, accessibility and password masking.
// All artwork is drawn locally, only when the settings window is open.
static class Ink
{
    public static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
    public static readonly Color Paper = Hex(0xf8f8f6), Text = Hex(0x1a1e22), Sub = Hex(0x596068),
        Rule = Hex(0xdcdedc), Border = Hex(0xc9cece), Rail = Hex(0x1b2025), Orange = Hex(0xff7339);
    public static readonly Font Body = new Font("Segoe UI", 10.5f), Strong = new Font("Segoe UI Semibold", 10.5f),
        Small = new Font("Segoe UI", 9.5f), Heading = new Font("Bahnschrift", 15, FontStyle.Bold),
        Title = new Font("Bahnschrift", 23, FontStyle.Bold), Mono = new Font("Consolas", 10.5f);

    // Keep the original font on each control so changing languages never rebuilds editors.
    static class Chinese
    {
        public static readonly Font Body = new Font("Microsoft YaHei UI",10.5f),
            Strong = new Font("Microsoft YaHei UI",10.5f,FontStyle.Bold),
            Small = new Font("Microsoft YaHei UI",9.5f),
            Heading = new Font("Microsoft YaHei UI",15,FontStyle.Bold);
    }

    public static Font LocalFont(Font font)
    {
        if (!L10n.Zh) return font;
        if (font==Strong) return Chinese.Strong;
        if (font==Small) return Chinese.Small;
        if (font==Heading) return Chinese.Heading;
        return font==Body || font==Mono ? Chinese.Body : font;
    }

    // Keep text smoothing local to the app, even with system font smoothing turned off.
    public static void Write(Graphics g, string text, Font font, RectangleF area, Color color,
        StringAlignment align = StringAlignment.Near, bool wrap = false, StringTrimming trim = StringTrimming.EllipsisCharacter)
    {
        if (string.IsNullOrEmpty(text) || area.Width <= 0 || area.Height <= 0) return;
        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var b = new SolidBrush(color))
        using (var format = new StringFormat {
            Alignment = align, LineAlignment = StringAlignment.Center, Trimming = trim,
            FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap
        }) g.DrawString(text, LocalFont(font), b, area, format);
        g.TextRenderingHint = old;
    }

    public static void StyleTips(ToolTip tip)
    {
        tip.OwnerDraw=true;
        tip.Popup += (s,e) => {
            if (e.AssociatedControl == null) return;
            using (var g=e.AssociatedControl.CreateGraphics()) {
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                var size=Size.Ceiling(g.MeasureString(tip.GetToolTip(e.AssociatedControl),LocalFont(Small),(int)(460*g.DpiX/96f)));
                e.ToolTipSize=new Size(size.Width+16,size.Height+12);
            }
        };
        tip.Draw += (s,e) => {
            e.DrawBackground(); e.DrawBorder();
            Write(e.Graphics,e.ToolTipText,Small,Rectangle.Inflate(e.Bounds,-7,-5),tip.ForeColor,wrap:true);
        };
    }

    public static GraphicsPath Box(float x, float y, float w, float h, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }
    public static void Fill(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        using (var shape = Box(x, y, w, h, r)) using (var b = new SolidBrush(c)) g.FillPath(b, shape);
    }
    public static void Frame(Graphics g, Control owner, Color bg, Color line, bool focus)
    {
        float scale = g.DpiX / 96f, pen = (focus ? 2 : 1) * scale, p = pen / 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var box = Box(p, p, owner.Width - pen, owner.Height - pen, 7 * scale))
        using (var b = new SolidBrush(bg)) using (var edge = new Pen(focus ? Hex(0xd75216) : line, pen))
        { g.FillPath(b, box); g.DrawPath(edge, box); }
    }

    // Small line icons share a 20-unit grid.
    public static void Symbol(Graphics g, string icon, Color color, float x, float y, float size)
    {
        var before = g.Save();
        g.TranslateTransform(x, y); g.ScaleTransform(size / 20, size / 20); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            switch (icon)
            {
                case "home":
                    g.DrawLines(p,new[] {new Point(1,9),new Point(10,2),new Point(19,9)});
                    g.DrawLines(p,new[] {new Point(3,8),new Point(3,18),new Point(8,18),new Point(8,12),
                        new Point(12,12),new Point(12,18),new Point(17,18),new Point(17,8)}); break;
                case "user":
                    g.DrawEllipse(p, 6, 1, 8, 8);
                    g.DrawArc(p, 2, 12, 16, 13, 180, 180); break;
                case "sliders":
                    for (int i=0; i<3; ++i) {
                        int cx=i==1 ? 14 : 6, cy=4+i*6;
                        g.DrawLine(p,2,cy,cx-2,cy); g.DrawLine(p,cx+2,cy,18,cy); g.DrawEllipse(p,cx-2,cy-2,4,4);
                    }
                    break;
                case "apps":
                    foreach (int i in new[]{2,11}) foreach (int j in new[]{2,11}) g.DrawRectangle(p,i,j,6,6);
                    break;
                case "plus": g.DrawLine(p,3,10,17,10); g.DrawLine(p,10,3,10,17); break;
                case "monitor":
                    using (var box = Box(1.5f, 3, 17, 11, 2)) g.DrawPath(p, box);
                    g.DrawLine(p, 10, 14, 10, 17); g.DrawLine(p, 6, 17, 14, 17); break;
                case "speed":
                    g.DrawArc(p, 2, 3, 16, 16, 150, 240); g.DrawLine(p, 10, 12, 14, 7);
                    g.DrawEllipse(p, 9, 11, 2, 2); break;
                case "sound":
                    g.DrawPolygon(p, new[] { new Point(2,7), new Point(5,7), new Point(10,3), new Point(10,17), new Point(5,13), new Point(2,13) });
                    g.DrawArc(p, 6, 5, 9, 10, -45, 90); g.DrawArc(p, 3, 2, 15, 16, -45, 90); break;
                case "mouse":
                    using (var box = Box(4, 1.5f, 12, 17, 6)) g.DrawPath(p, box);
                    g.DrawLine(p, 10, 5, 10, 8); break;
                case "keys":
                    using (var box = Box(1, 4, 18, 12, 2)) g.DrawPath(p, box);
                    for (int i = 4; i <= 16; i += 3) { g.DrawLine(p, i, 7, i + .2f, 7); g.DrawLine(p, i, 10, i + .2f, 10); }
                    g.DrawLine(p, 7, 13, 13, 13); break;
                case "lock":
                    using (var box = Box(4, 8, 12, 10, 2)) g.DrawPath(p, box);
                    g.DrawArc(p, 6, 1, 8, 10, 180, 180); g.DrawLine(p, 6, 6, 6, 8); g.DrawLine(p, 14, 6, 14, 8);
                    g.DrawLine(p, 10, 12, 10, 14); break;
                case "find":
                    g.DrawEllipse(p, 3, 3, 10, 10); g.DrawLine(p, 12, 12, 17, 17); break;
                case "target":
                    g.DrawEllipse(p, 3, 3, 14, 14); g.DrawEllipse(p, 9, 9, 2, 2);
                    g.DrawLine(p, 10, 1, 10, 5); g.DrawLine(p, 10, 15, 10, 19);
                    g.DrawLine(p, 1, 10, 5, 10); g.DrawLine(p, 15, 10, 19, 10); break;
                case "down": g.DrawLines(p, new[] {new Point(5,8),new Point(10,13),new Point(15,8)}); break;
                case "check": g.DrawLines(p, new[] {new Point(3,10),new Point(8,15),new Point(17,5)}); break;
                case "close": g.DrawLine(p, 5, 5, 15, 15); g.DrawLine(p, 5, 15, 15, 5); break;
                case "min": g.DrawLine(p, 4, 10, 16, 10); break;
            }
        }
        g.Restore(before);
    }
}

sealed class SeatButton : Button
{
    readonly string icon, style; bool hot, pressed;
    public SeatButton(string text, string symbol, string variant)
    {
        Text = text; style = variant; icon = symbol; Cursor = Cursors.Hand; Font = Ink.Strong;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool dark = style == "rail", main = style == "main", flat = style == "flat";
        Color bg = dark ? Ink.Hex(hot ? 0x3e474f : 0x292f35) :
            main ? Ink.Hex(pressed ? 0xe9672f : hot ? 0xff8a55 : 0xff753d) :
            hot ? Ink.Hex(0xe7eae8) : flat ? Parent.BackColor : Color.White;
        Color fg = !Enabled ? Ink.Sub : dark ? Color.White : Ink.Text;
        g.Clear(Parent.BackColor);
        Ink.Frame(g, this, bg, dark ? Ink.Hex(0x495057) : main || flat ? bg : Ink.Border, Focused && ShowFocusCues);
        float s = g.DpiX / 96f, space = icon == null ? 0 : (Text == "" ? 18 : 25) * s;
        if (icon != null) {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float start = (Width - space - g.MeasureString(Text, Ink.LocalFont(Font)).Width) / 2;
            Ink.Symbol(g, icon, fg, Math.Max(0, start), (Height - 18 * s) / 2, 18 * s);
        }
        Ink.Write(g, Text, Font, new RectangleF(space, 0, Width - space, Height), fg, StringAlignment.Center);
    }
}

sealed class SeatSwitch : CheckBox
{
    bool hot;
    public SeatSwitch(string device)
    {
        AccessibleName = "Pause " + device + " on close"; Cursor = Cursors.Hand; AutoSize = false;
        DoubleBuffered = true; SetStyle(ControlStyles.UserPaint, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(Width / 52f, Height / 32f);
        Ink.Fill(g, !Enabled ? Ink.Rule : Checked ? Ink.Hex(hot ? 0xe75a1c : 0xfa692c) :
            Ink.Hex(hot ? 0x828b93 : 0xa2abb1), 5, 4, 42, 24, 12);
        g.FillEllipse(Brushes.White, Checked ? 26 : 8, 7, 18, 18);
        if (Checked) Ink.Symbol(g, "check", Ink.Hex(0xb14415), 29, 10, 12);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(1,1,50,30));
    }
}

// Clip just the stock combo frame. Windows still handles editing, the dropdown,
// keyboard navigation, selection and screen-reader access.
sealed class SeatField : Panel
{
    readonly Control editor;
    readonly ComboBox combo;
    readonly string field;
    readonly Panel clip = new Panel { BackColor = Color.White };
    public SeatField(Control input, string name)
    {
        field = name; editor = input; combo = input as ComboBox; DoubleBuffered = true;
        input.AccessibleName = name; input.ForeColor = Ink.Text; input.BackColor = Color.White; input.Font = Ink.Body;
        if (combo != null)
        {
            combo.FlatStyle = FlatStyle.Flat; combo.IntegralHeight = true; combo.MaxDropDownItems = 12; Cursor = Cursors.Hand;
            if (combo.DropDownStyle == ComboBoxStyle.DropDownList)
            {
                combo.DrawMode = DrawMode.OwnerDrawFixed;
                combo.ItemHeight = input.Font.Height + 7;
                combo.DrawItem += DrawOption;
            }
        }
        else ((TextBox)input).BorderStyle = BorderStyle.None;
        Controls.Add(clip); clip.Controls.Add(input);
        input.GotFocus += (s,e) => Invalidate(); input.LostFocus += (s,e) => Invalidate();
        input.EnabledChanged += (s,e) => Invalidate();
        clip.Click += (s,e) => Pick(); Click += (s,e) => Pick();
    }
    // Format only the display text. The saved monitor, audio and rate identifiers
    // must keep their original values, as must real device and account names.
    internal static string RateName(Choice rate, bool summary)
    {
        if (rate==null || rate.Name=="Auto") return L10n.T("Auto");
        const string prefix="Auto · ";
        bool auto=rate.Name.StartsWith(prefix,StringComparison.Ordinal);
        string value=auto ? rate.Name.Substring(prefix.Length) : rate.Name;
        if (value.EndsWith(" Hz",StringComparison.Ordinal))
            value=L10n.F("{0} Hz",value.Substring(0,value.Length-3));
        return auto ? L10n.T("Auto")+(summary ? " " : " · ")+value : value;
    }

    internal static string DeviceName(Choice choice)
    {
        if (choice.Value=="" && choice.Name=="Windows default") return L10n.T("Windows default");
        if (Setup.Preview && choice.Name=="Gaming Display") return L10n.T("Gaming Display");
        if (choice.Name==choice.Value+" (disconnected)") return L10n.F("{0} (disconnected)",choice.Value);
        return choice.Name;
    }

    void DrawOption(object sender, DrawItemEventArgs e)
    {
        bool list = (e.State & DrawItemState.ComboBoxEdit) == 0;
        bool active = list && (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(active ? Ink.Hex(0xffe6d9) : Color.White)) e.Graphics.FillRectangle(b, e.Bounds);
        var item=e.Index<0 ? null : combo.Items[e.Index];
        var choice=item as Choice;
        string value=item==null ? L10n.T("Choose "+field.ToLowerInvariant()) :
            choice==null ? combo.GetItemText(item) : field=="Refresh rate" ? RateName(choice,false) : DeviceName(choice);
        var area = e.Bounds;
        if (list) { area.X += 7; area.Width -= 14; }
        Ink.Write(e.Graphics, value, editor.Font, area, e.Index < 0 ? Ink.Sub : Ink.Text);
    }
    void Pick() { if (editor.Enabled) { editor.Focus(); if (combo != null) combo.DroppedDown = true; } }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e); if (editor == null || Width < 60) return;
        int inset = Height * 3 / 10, bleed = combo == null ? 0 : Math.Max(2, Height / 13);
        int h = editor.Height - bleed * 2;
        clip.SetBounds(inset, (Height - h) / 2, Width - inset - Height, h);
        editor.SetBounds(-bleed, -bleed, clip.Width + SystemInformation.VerticalScrollBarWidth + bleed * 3, editor.Height);
        if (combo != null) combo.DropDownWidth = Width;
        else editor.Width = clip.Width;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent.BackColor);
        Ink.Frame(e.Graphics, this, Color.White, Ink.Border, editor.Focused);
        float size = Height * .46f;
        Ink.Symbol(e.Graphics, combo == null ? "lock" : "down", Ink.Sub, Width - Height * .78f, (Height - size) / 2, size);
    }
}

// The same compact navigation stays visible on Home and in settings.
sealed class SeatRail : Panel
{
    public SeatRail()
    {
        BackColor=Ink.Rail; DoubleBuffered=true;
        AccessibleName="Second Seat"; AccessibleRole=AccessibleRole.Grouping;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        float s=Width/172f;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Ink.Fill(g,Ink.Orange,13*s,19*s,16*s,12*s,2*s);
        Ink.Fill(g,Ink.Rail,18*s,23*s,19*s,14*s,3*s);
        Ink.Fill(g,Color.White,20*s,25*s,15*s,10*s,2*s);
        Ink.Fill(g,Color.White,24*s,37*s,7*s,1.5f*s,s/2);
        Ink.Write(g,"Second Seat",Ink.Strong,new RectangleF(40*s,13*s,119*s,30*s),Color.White);
    }
}

sealed class SeatSection : Button
{
    readonly string icon;
    bool hover;
    public bool Chosen;
    public SeatSection(string title,string symbol)
    {
        Text=title; icon=symbol; Cursor=Cursors.Hand; Font=Ink.Strong; UseMnemonic=false;
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; DoubleBuffered=true;
        AccessibleRole=AccessibleRole.PageTab;
    }
    protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover=false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.Clear(Ink.Rail);
        var fg=Chosen ? Color.White : Ink.Hex(0xc4cbd0);
        float s=Width/156f; g.SmoothingMode=SmoothingMode.AntiAlias;
        if (Chosen || hover) Ink.Fill(g,Ink.Hex(Chosen ? 0x363e45 : 0x282e34),0,0,Width,Height,6*s);
        if (Chosen) Ink.Fill(g,Ink.Orange,0,(Height-20*s)/2,3*s,20*s,1.4f*s);
        Ink.Symbol(g,icon,Chosen ? Ink.Orange : fg,10*s,(Height-17*s)/2,17*s);
        Ink.Write(g,Text,Font,new RectangleF(33*s,0,Width-38*s,Height),fg);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(4,3,Width-8,Height-6),fg,Ink.Rail);
    }
}


sealed class SeatLabel : Label
{
    public SeatLabel()
    {
        DoubleBuffered = true; UseMnemonic = false; TextAlign = ContentAlignment.MiddleLeft;
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var align = TextAlign == ContentAlignment.MiddleRight ? StringAlignment.Far :
            TextAlign == ContentAlignment.MiddleCenter ? StringAlignment.Center : StringAlignment.Near;
        Ink.Write(e.Graphics, Text, Font, new RectangleF(-2, 0, Width + 4, Height),
            ForeColor, align, Height >= Ink.LocalFont(Font).GetHeight(e.Graphics) * 2);
    }
}

// Match the viewer's choice of the owner's screen before and after it changes
// the display layout. Windows can still call the second seat "primary".
static class FirstSeatDisplay
{
    internal static Rectangle WorkingArea(string monitor)
    {
        var primary=Screen.PrimaryScreen;
        if (primary==null) return SystemInformation.WorkingArea;
        if (!string.IsNullOrEmpty(monitor) && Screen.AllScreens.Length>1) {
            var second=Hardware.ScreenOf(new Choice {Path=monitor});
            if ((second!=null && second.Primary) || string.Equals(primary.DeviceName,monitor,StringComparison.OrdinalIgnoreCase)) {
                var other=Screen.AllScreens.FirstOrDefault(screen=>!screen.Primary);
                if (other!=null) return other.WorkingArea;
            }
        }
        return primary.WorkingArea;
    }

    internal static Rectangle Fit(Rectangle work, Rectangle current, Size size, bool center)
    {
        int width=Math.Min(work.Width,size.Width), height=Math.Min(work.Height,size.Height);
        if (center || !current.IntersectsWith(work))
            return new Rectangle(work.X+(work.Width-width)/2,work.Y+(work.Height-height)/2,width,height);
        return new Rectangle(Math.Max(work.Left,Math.Min(current.X,work.Right-width)),
            Math.Max(work.Top,Math.Min(current.Y,work.Bottom-height)),width,height);
    }
}

partial class SetupForm
{
    const int Rail=172, LeftEdge=Rail+20, FormWidth=664, FormHeight=444, ContentWidth=FormWidth-LeftEdge-20;
    readonly Panel table = new Panel {BackColor = Ink.Paper};
    readonly SeatRail rail = new SeatRail();
    internal readonly SeatSection homeTab = new SeatSection("Home","home");
    readonly Button minimizeWindow = new SeatButton("", "min", "flat") { AccessibleName = "Minimize", TabStop = false };
    readonly Button closeWindow = new SeatButton("", "close", "flat") { AccessibleName = "Close", TabStop = false };
    readonly Button identify = new SeatButton("Identify", "target", "light") { AccessibleName = "Identify monitor" };
    readonly Button cancel = new SeatButton("Cancel", null, "flat");
    readonly ToolTip tip = new ToolTip { InitialDelay = 350, AutoPopDelay = 10000 };
    readonly System.Collections.Generic.List<Action> designText = new System.Collections.Generic.List<Action>();
    bool saving;
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wparam, IntPtr lparam);

    void Drag(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture(); SendMessageW(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
    }
    T Put<T>(T c, int x, int y, int w, int h) where T : Control
    {
        c.SetBounds(x,y,w,h); c.TabIndex = table.Controls.Count; table.Controls.Add(c);
        if (page >= 0) { pages[page].Add(c); if (unified) c.Visible=false; }
        return c;
    }

    // Bind only captions and accessibility metadata. Replaying a translation
    // must not change the active tab, draft settings, input capture or password.
    void BindCaption(Control control,string key)
    {
        if (key.Length>0) designText.Add(()=>control.Text=L10n.T(key));
    }
    void BindName(Control control,string key)
    {
        designText.Add(()=>control.AccessibleName=L10n.T(key));
    }
    void BindTip(Control control,string key)
    {
        designText.Add(()=>tip.SetToolTip(control,L10n.T(key)));
    }
    void TranslateDesign()
    {
        foreach (var apply in designText) apply();
        foreach (var section in sections)
            section.AccessibleDescription=section.Chosen ? L10n.T("Selected") : null;
        homeTab.AccessibleDescription=homeTab.Chosen ? L10n.T("Selected") : null;
        int index=Array.FindIndex(sections,c=>c.Chosen);
        if (index>=0) pageTitle.Text=index==AccountTab ? L10n.T("Windows account") : sections[index].Text;
        UpdateServiceCount();
        UpdateInputHints();
        UpdateDisplayText();
        table.Invalidate(true);
    }

    Label Caption(string text, int x, int y, int width, int height, Font font, Color ink)
    {
        var label = new SeatLabel { AutoEllipsis = true, Font = font, ForeColor = ink };
        BindCaption(label,text);
        return Put(label, x,y,width,height);
    }
    void IconAt(string name, int x, int y, int size)
    {
        var pic = Put(new Panel(), x, y, size, size);
        pic.Paint += (s,e) => Ink.Symbol(e.Graphics, name, Ink.Sub, 0, 0, pic.Width);
    }
    void Field(string name, Control input, string icon, int x, int y, int width)
    {
        if (icon != null) IconAt(icon, x, y+3, 16);
        int indent = icon == null ? 0 : 22;
        Caption(name, x+indent, y, width-indent, 22, Ink.Strong, Ink.Text);
        Put(new SeatField(input, name), x, y+25, width, 35);
        BindName(input,name);
    }
    void InputRow(int y, string icon, string name, Label device, Button find, CheckBox pause)
    {
        IconAt(icon, LeftEdge, y+8, 17);
        Caption(name, LeftEdge+23, y, 90, 33, Ink.Strong, Ink.Text);
        device.Font = Ink.Mono; device.ForeColor = Ink.Sub; device.AutoEllipsis = true;
        device.TextAlign = ContentAlignment.MiddleLeft; device.UseMnemonic = false;
        Put(device, 309,y,151,33);
        device.TextChanged+=(s,e)=>tip.SetToolTip(device,device.Text);
        BindCaption(find,"Find");
        BindName(find,"Find "+name.ToLowerInvariant());
        BindName(pause,"Pause "+name.ToLowerInvariant()+" on close");
        Put(find, 469,y+1,84,31); Put(pause, 599,y+2,45,28);
        BindTip(pause,"Keep this device inactive after closing the seat.");
    }
    void Line(int y) { Put(new Panel {BackColor = Ink.Rule}, LeftEdge,y,ContentWidth,1); }

    readonly CheckBox takeover = new SeatSwitch("takeover");
    readonly CheckBox sharedInput = new SeatSwitch("shared"), onlyApps = new SeatSwitch("apps"), lowCpu = new SeatSwitch("CPU"), autoService = new SeatSwitch("service");
    readonly CheckBox[] optional = SeatApps.Optional.Select(name => (CheckBox)new SeatSwitch(name)).ToArray();
    const int AccountTab=0, DisplayTab=1, InputTab=2, SessionTab=3, ServicesTab=4, SystemTab=5;
    readonly SeatSection[] sections = {
        new SeatSection("Account","user"), new SeatSection("Display & sound","monitor"),
        new SeatSection("Input","mouse"), new SeatSection("Session & apps","apps"),
        new SeatSection("User services","sliders"), new SeatSection("System","speed")
    };
    readonly System.Collections.Generic.List<Control>[] pages = Enumerable.Range(0,SystemTab+1).Select(i=>new System.Collections.Generic.List<Control>()).ToArray();
    readonly ListBox apps = new ListBox { BorderStyle=BorderStyle.None, IntegralHeight=false, DrawMode=DrawMode.OwnerDrawFixed, BackColor=Color.White, AccessibleName="Startup apps" };
    readonly Button addApp = new SeatButton("Add app","plus","light"), removeApp = new SeatButton("Remove",null,"flat");
    Label pageTitle, appHint, shareHint, takeoverHint, displayMode;
    int page=-1;
    void ShowPage(int index)
    {
        if (index < 0 || index >= sections.Length) return;
        if (wanted != null) { wanted.Text=L10n.T("Select Find"); wanted=null; }
        table.SuspendLayout();
        for (int i=0;i<sections.Length;i++) {
            bool current=i==index;
            sections[i].Chosen=current;
            sections[i].AccessibleDescription=current ? L10n.T("Selected") : null;
            sections[i].Invalidate();
            foreach (var c in pages[i]) c.Visible=current;
        }
        pageTitle.Text=index==AccountTab ? L10n.T("Windows account") : sections[index].Text;
        UpdateList();
        if (unified) {
            homeTab.Chosen=false; homeTab.AccessibleDescription=null; homeTab.Invalidate();
            ShowSettings(index);
        }
        table.ResumeLayout(true);
    }

    Label ToggleRow(CheckBox field,string title,string hint,int top)
    {
        Caption(title,LeftEdge,top,397,22,Ink.Strong,Ink.Text);
        BindName(field,title);
        Put(field,599,top+7,45,28);
        return Caption(hint,LeftEdge,top+22,397,20,Ink.Small,Ink.Sub);
    }

    void UpdateList()
    {
        appHint.Visible=sections[SessionTab].Chosen && apps.Items.Count==0;
        apps.Visible=sections[SessionTab].Chosen && apps.Items.Count>0;
        removeApp.Enabled=apps.SelectedIndex>=0 && !done && !inspecting;
        addApp.Enabled=apps.Items.Count<24 && !done && !inspecting;
    }
    void PickApps()
    {
        using (var file = new OpenFileDialog { Filter=L10n.T("Windows apps")+" (*.exe)|*.exe", Multiselect=true, CheckFileExists=true, Title=L10n.T("Choose apps for the second seat"), RestoreDirectory=true }) {
            if (file.ShowDialog(this)!=DialogResult.OK) return;
            foreach (var path in file.FileNames) {
                if (apps.Items.Count>=24) { Say("Choose up to 24 apps.",true); break; }
                if (!SeatApps.ValidProgram(path)) { Say("Choose a local .exe file.",true); continue; }
                if (!apps.Items.Cast<string>().Contains(path,StringComparer.OrdinalIgnoreCase)) apps.SelectedIndex=apps.Items.Add(path);
            }
            UpdateList();
        }
    }

    readonly CheckBox pauseUsers = new SeatSwitch("user services");
    readonly CheckBox[] serviceOptions = UserServices.Names.Select(name => (CheckBox)new SeatSwitch(name)).ToArray();
    Label serviceCount;

    void SaveUserServices(System.Collections.Generic.Dictionary<string,object> target)
    {
        target["pauseUserServices"] = pauseUsers.Checked;
        target["userServices"] = UserServices.Names.Where((name,index)=>serviceOptions[index].Checked).ToArray();
    }

    void UpdateUserServices()
    {
        foreach (var option in serviceOptions) option.Enabled=pauseUsers.Checked && !done && !inspecting;
        UpdateServiceCount();
    }

    void UpdateServiceCount()
    {
        int count=serviceOptions.Count(option=>option.Checked);
        serviceCount.Text = !pauseUsers.Checked ? L10n.T("OFF") : count == 0 ? L10n.T("CHOOSE SERVICES") :
            L10n.F("{0} OF {1} SELECTED",count,serviceOptions.Length);
        serviceCount.ForeColor = pauseUsers.Checked ? Ink.Hex(0x99501c) : Ink.Sub;
    }

    void ServicesPage()
    {
        ToggleRow(pauseUsers,"Pause selected services","Check seat 2 once, 10 seconds after it opens.",57);
        BindTip(pauseUsers,"Only running services owned by the second session are eligible.");
        Line(112);
        Caption("Second account only",LeftEdge,120,222,25,Ink.Strong,Ink.Text);
        serviceCount=Caption("",420,120,224,25,Ink.Mono,Ink.Sub);
        serviceCount.TextAlign=ContentAlignment.MiddleRight;
        string[] labels={ "Screen capture", "Game DVR", "Connected devices", "Mail & calendar sync" };
        string[] details={
            "Screen recording may stop.",
            "Xbox Game Bar may stop saving clips.",
            "Phone Link may disconnect.",
            "Mail, contact and calendar updates may be delayed."
        };
        for(int i=0;i<serviceOptions.Length;i++) {
            var option=serviceOptions[i];
            ToggleRow(option,labels[i],details[i],149+i*48);
            option.Checked=(profile.userServices ?? new string[0]).Contains(UserServices.Names[i],StringComparer.OrdinalIgnoreCase);
            option.CheckedChanged+=(s,e)=>UpdateUserServices();
            string service=UserServices.Names[i];
            designText.Add(()=>tip.SetToolTip(option,service+"  /  "+L10n.T("Second account only")));
        }
        Caption("Windows may restart services. Use Resume services to restore them.",LeftEdge,340,ContentWidth,40,Ink.Small,Ink.Sub);
        pauseUsers.Checked=profile.pauseUserServices;
        pauseUsers.CheckedChanged+=(s,e)=>UpdateUserServices();
        UpdateUserServices();
    }

    void SessionPage()
    {
        ToggleRow(onlyApps,"Apps only","Skip Explorer when possible. Start desktop brings it back.",54);
        Line(106);
        Caption("Startup apps",LeftEdge,114,208,31,Ink.Strong,Ink.Text);
        Put(removeApp,445,114,79,31); Put(addApp,530,114,114,31);
        BindCaption(addApp,"Add app"); BindCaption(removeApp,"Remove"); BindName(apps,"Startup apps");
        BindTip(addApp,"Launch these apps as the second user when seat 2 opens.");
        appHint=Caption("No startup apps selected.",LeftEdge,152,ContentWidth,88,Ink.Body,Ink.Sub);
        appHint.TextAlign=ContentAlignment.MiddleCenter; appHint.BackColor=Color.White;
        Put(apps,LeftEdge,152,ContentWidth,88);
        apps.ItemHeight=Ink.Body.Height+Ink.Small.Height+6;
        apps.DrawItem+=(s,e)=>{
            if (e.Index<0 || e.Index>=apps.Items.Count) return;
            var path=(string)apps.Items[e.Index]; var rect=e.Bounds;
            bool selected=(e.State & DrawItemState.Selected)!=0;
            using (var b=new SolidBrush(selected ? Ink.Hex(0xffe6d9) : Color.White)) e.Graphics.FillRectangle(b,rect);
            Ink.Symbol(e.Graphics,"apps",Ink.Sub,rect.Height/4,rect.Top+rect.Height*.30f,rect.Height*.4f);
            int x=rect.Height;
            Ink.Write(e.Graphics,Path.GetFileNameWithoutExtension(path),Ink.Strong,new Rectangle(x,rect.Top+3,rect.Width-x-8,rect.Height/2),Ink.Text);
            Ink.Write(e.Graphics,path,Ink.Small,new Rectangle(x,rect.Top+rect.Height/2-2,rect.Width-x-8,rect.Height/2),Ink.Sub,trim:StringTrimming.EllipsisPath);
            if ((e.State & DrawItemState.Focus)!=0) e.DrawFocusRectangle();
        };
        apps.SelectedIndexChanged+=(s,e)=>UpdateList();
        addApp.Click+=(s,e)=>PickApps();
        removeApp.Click+=(s,e)=>{ if (apps.SelectedIndex>=0) apps.Items.RemoveAt(apps.SelectedIndex); UpdateList(); };
        foreach (var p in (profile.startApps ?? new string[0]).Where(SeatApps.ValidProgram)) apps.Items.Add(p);
        onlyApps.Checked=profile.appsOnly;
        Caption("Close after sign-in",LeftEdge,249,ContentWidth,23,Ink.Strong,Ink.Text);
        string[] labels={"Windows Widgets","Phone Link","Xbox Game Bar"};
        for (int i=0;i<optional.Length;i++){
            int top=278+i*34;
            Caption(labels[i],LeftEdge,top,397,28,Ink.Body,Ink.Text);
            var option=Put(optional[i],599,top,45,28);
            string app=labels[i];
            designText.Add(()=>{
                option.AccessibleName=L10n.F("Close {0}",L10n.T(app));
                tip.SetToolTip(option,L10n.F("Close {0} only on seat 2. Windows may restart it.",L10n.T(app)));
            });
            option.Checked=(profile.stopComponents ?? new string[0]).Contains(SeatApps.Optional[i]);
        }
    }
    void AccountPage()
    {
        Caption("Use a separate local Windows account for seat 2.",LeftEdge,54,ContentWidth,24,Ink.Body,Ink.Sub);
        Field("Local account",user,"user",LeftEdge,98,ContentWidth);
        Field("Windows password",password,"lock",LeftEdge,176,ContentWidth);
        about.ForeColor=Ink.Sub; about.Font=Ink.Small;
        Put(about,LeftEdge,239,ContentWidth,34);
        Line(292);
        Caption("Windows Hello PINs won’t work here. Second Seat encrypts and saves the password on this PC for automatic sign-in.",LeftEdge,304,ContentWidth,57,Ink.Small,Ink.Sub);
    }

    void DisplayPage()
    {
        Field("Monitor",monitor,"monitor",LeftEdge,66,286);
        Field("Refresh rate",refresh,"speed",492,66,152);
        Put(identify,510,140,134,32);
        identify.Click += (s,e) => Flash(monitor.SelectedItem as Choice);
        BindCaption(identify,"Identify"); BindName(identify,"Identify monitor");
        BindTip(identify,"Show the monitor name on the selected display.");
        displayMode=Caption("",LeftEdge,140,310,32,Ink.Mono,Ink.Text);
        Caption("Auto follows Windows. Each monitor keeps its own refresh rate.",LeftEdge,184,ContentWidth,25,Ink.Small,Ink.Sub);
        Line(224);
        Field("Audio output",sound,"sound",LeftEdge,246,ContentWidth);
        BindTip(sound,"Choose speakers or headphones for seat 2. Windows default follows your system settings.");
    }

    void InputPage()
    {
        shareHint=ToggleRow(sharedInput,"Use main mouse and keyboard only","",61);
        sharedInput.Checked=profile.shareInput;
        sharedInput.CheckedChanged+=(s,e)=>AdjustInput();
        Line(121);
        Caption("Dedicated USB",LeftEdge,132,216,25,Ink.Strong,Ink.Text);
        Caption("Pause on close",465,132,179,25,Ink.Small,Ink.Sub).TextAlign=ContentAlignment.MiddleRight;
        InputRow(166,"mouse","Mouse",mouse,findMouse,pauseMouse);
        InputRow(210,"keys","Keyboard",keyboard,findKeyboard,pauseKeyboard);
        Caption("Paused devices stay off until you reopen seat 2 or choose Release devices.",LeftEdge,249,ContentWidth,41,Ink.Small,Ink.Sub);
        Line(302);
        takeoverHint=ToggleRow(takeover,"Allow takeover from main controls","",319);
        takeover.Checked=profile.allowTakeover;
        AdjustInput();
    }

    void AdjustInput()
    {
        foreach (var c in new Control[]{mouse,keyboard,findMouse,findKeyboard,pauseKeyboard,pauseMouse}) c.Enabled=!sharedInput.Checked && !done && !Setup.Preview && !inspecting;
        takeover.Enabled=!sharedInput.Checked && !done && !inspecting;
        UpdateInputHints();
        if (sharedInput.Checked && wanted!=null) { wanted.Text=L10n.T("Select Find"); wanted=null; }
    }

    void UpdateInputHints()
    {
        shareHint.Text=sharedInput.Checked ? L10n.F("Press {0} to switch between seats.",SharedInput.Shortcut) :
            L10n.T("Choose Find, then move the mouse or press a key.");
        takeoverHint.Text=sharedInput.Checked ? L10n.T("Available with a dedicated USB pair.") :
            L10n.F("Press {0} to take over. Press again to return.",SharedInput.Shortcut);
    }

    void SystemPage()
    {
        ToggleRow(lowCpu,"Reduce RDP CPU usage","Keep the display at its selected refresh rate.",67);
        BindTip(lowCpu,"Limit the extra RDP video stream to reduce CPU usage.");
        lowCpu.Checked=profile.reduceCpu;
        Line(132);
        ToggleRow(autoService,"Start service with Windows","Seat 2 stays closed until you open it.",155);
        BindTip(autoService,"Start the service at boot and show the tray icon at sign-in.");
        autoService.Checked=!Setup.Preview && Setup.AutoStart;
        Line(220);
        Caption("Service controls",LeftEdge,243,ContentWidth,24,Ink.Strong,Ink.Text);
        Caption("Close seat 2 before choosing Stop service on Home. Stopping the service releases paused USB devices.",LeftEdge,273,ContentWidth,43,Ink.Small,Ink.Sub);
        Caption("Use Start service on Home to bring it back.",LeftEdge,322,ContentWidth,25,Ink.Small,Ink.Sub);
    }

    bool placing, moving, placementPending;
    void PlaceOnFirstSeat(bool center)
    {
        if (placing || moving || IsDisposed || Disposing || WindowState!=FormWindowState.Normal) return;
        if (!center && (!Visible || Setup.Preview)) return;
        placing=true;
        try {
            // A selection in the editor is only a draft until Save succeeds.
            var selected=done ? monitor.SelectedItem as Choice : null;
            string saved=unified ? home.SavedMonitor : selected!=null ? selected.Value : null;
            var work=FirstSeatDisplay.WorkingArea(saved ?? Was("monitor"));
            if (work.Width<=0 || work.Height<=0) return;
            var size=table.Size;
            if (size.Width>work.Width) size.Height+=SystemInformation.HorizontalScrollBarHeight;
            if (size.Height>work.Height) size.Width+=SystemInformation.VerticalScrollBarWidth;
            var target=FirstSeatDisplay.Fit(work,Bounds,size,center);
            AutoScroll=table.Width>work.Width || table.Height>work.Height;
            if (Bounds!=target) Bounds=target;
        } finally {placing=false;}
    }

    void QueuePlacement()
    {
        // Defer until WinForms has invalidated the previous screen list.
        if (placementPending || moving || placing || Setup.Preview || !Visible || !IsHandleCreated ||
            Disposing || WindowState!=FormWindowState.Normal) return;
        placementPending=true;
        BeginInvoke((Action)(()=>{placementPending=false; PlaceOnFirstSeat(false);}));
    }

    void Design()
    {
        SuspendLayout(); table.SuspendLayout(); Ink.StyleTips(tip);
        Text = "Second Seat"; Font = Ink.Body; ForeColor = Ink.Text; BackColor = Ink.Paper;
        FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; StartPosition = FormStartPosition.Manual;
        AutoScaleDimensions = new SizeF(96,96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(FormWidth, FormHeight);
        Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        table.Size = ClientSize; Controls.Add(table); table.MouseDown += Drag;
        Put(rail,0,0,Rail,FormHeight); rail.MouseDown+=Drag;
        AttachLanguage();
        BindCaption(homeTab,homeTab.Text);
        homeTab.Visible=unified;
        homeTab.SetBounds(8,59,156,39);
        homeTab.Click+=(s,e)=>ShowHome();
        rail.Controls.Add(homeTab);
        for(int i=0;i<sections.Length;i++) {
            int index=i;
            BindCaption(sections[i],sections[i].Text);
            sections[i].SetBounds(8,(unified ? 108 : 59)+i*46,156,39);
            sections[i].Click+=(s,e)=>ShowPage(index);
            rail.Controls.Add(sections[i]);
        }
        pageTitle = Caption("",LeftEdge,9,382,33,Ink.Heading,Ink.Text);
        pageTitle.MouseDown += Drag;
        Put(minimizeWindow,584,10,30,30); Put(closeWindow,620,10,30,30);
        minimizeWindow.Click += (s,e) => WindowState = FormWindowState.Minimized;
        closeWindow.Click += (s,e) => Close();
        page=AccountTab; AccountPage();
        page=DisplayTab; DisplayPage();
        page=InputTab; InputPage();
        page=SessionTab; SessionPage();
        page=ServicesTab; ServicesPage();
        page=SystemTab; SystemPage();
        page=-1;
        if (!unified) ShowPage(Setup.Preview ? ServicesTab : inspecting || Setup.Installed ? DisplayTab : AccountTab);
        Line(386);
        said.Font = Ink.Small; said.TextAlign = ContentAlignment.MiddleLeft;
        said.AutoEllipsis = true; said.UseMnemonic = false; Put(said,LeftEdge,388,238,54);
        Put(cancel,435,398,68,34); Put(go,510,398,134,34);
        if (!unified) {
            cancel.Click += (s,e) => Close(); CancelButton = cancel; AcceptButton = go;
        }
        BindName(closeWindow,"Close"); BindName(minimizeWindow,"Minimize");
        BindTip(closeWindow,"Close"); BindTip(minimizeWindow,"Minimize");
        TranslateDesign();
        FormClosing += (s,e) => { if (saving && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        Disposed += (s,e) => tip.Dispose();
        table.ResumeLayout(); ResumeLayout(true);
        PlaceOnFirstSeat(true);
        if (!Setup.Preview) {
            Load+=(s,e)=>PlaceOnFirstSeat(true);
            ResizeBegin+=(s,e)=>moving=true;
            ResizeEnd+=(s,e)=>{moving=false; QueuePlacement();};
            Resize+=(s,e)=>QueuePlacement();
            LocationChanged+=(s,e)=>QueuePlacement();
            table.EnabledChanged+=(s,e)=>{if(table.Enabled) QueuePlacement();};
        }
        if (!unified) ActiveControl = go;
    }

    void UpdatePreview()
    {
        var screen = monitor.SelectedItem as Choice;
        identify.Enabled = !Setup.Preview && !inspecting && screen != null && Hardware.ScreenOf(screen) != null;
        UpdateDisplayText();
    }

    void UpdateDisplayText()
    {
        var screen = monitor.SelectedItem as Choice;
        var rate = refresh.SelectedItem as Choice;
        displayMode.Text = screen == null ? L10n.T("No display selected") : screen.Size.IsEmpty ? L10n.T("Display disconnected") :
            screen.Size.Width + " × " + screen.Size.Height + "  /  " + SeatField.RateName(rate,true);
        tip.SetToolTip(monitor, screen == null ? L10n.T("Choose a display for the second seat.") : SeatField.DeviceName(screen));
    }
}
