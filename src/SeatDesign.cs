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
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        float start = (Width - space - TextRenderer.MeasureText(g, Text, Font, Size, flags).Width) / 2;
        if (icon != null) Ink.Symbol(g, icon, fg, start, (Height - 18 * s) / 2, 18 * s);
        if (Text.Length > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(start + space), 0, Width, Height),
            fg, flags | TextFormatFlags.VerticalCenter);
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
    readonly Panel clip = new Panel { BackColor = Color.White };
    public SeatField(Control input, string name)
    {
        editor = input; combo = input as ComboBox; DoubleBuffered = true;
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
    void DrawOption(object sender, DrawItemEventArgs e)
    {
        bool list = (e.State & DrawItemState.ComboBoxEdit) == 0;
        bool active = list && (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(active ? Ink.Hex(0xffe6d9) : Color.White)) e.Graphics.FillRectangle(b, e.Bounds);
        string value = e.Index < 0 ? "Choose " + editor.AccessibleName.ToLowerInvariant() : combo.GetItemText(combo.Items[e.Index]);
        var area = e.Bounds;
        if (list) { area.X += 7; area.Width -= 14; }
        TextRenderer.DrawText(e.Graphics, value, editor.Font, area, e.Index < 0 ? Ink.Sub : Ink.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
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

// An orthographic illustration with a small live readout of the selected mode.
sealed class SeatPreview : Panel
{
    string model = "Select a monitor", mode = "No display selected";
    public SeatPreview() { BackColor = Ink.Rail; DoubleBuffered = true; AccessibleRole = AccessibleRole.Graphic; }
    public void ShowMode(Choice screen, Choice rate)
    {
        model = screen == null ? "Select a monitor" : screen.Name.Split('(')[0].Trim();
        mode = screen == null ? "No display selected" :
            screen.Size.Width + " × " + screen.Size.Height + "  /  " + (rate == null ? "Auto" : rate.Name.Replace("Auto · ", "Auto "));
        AccessibleName = model + ", " + mode;
        Invalidate();
    }

    static void Label(Graphics g, string text, string family, float size, Color ink, int x, int y, int width, bool strong)
    {
        using (var f = new Font(family, size, strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(ink))
        using (var fmt = new StringFormat {FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter})
            g.DrawString(text, f, b, new RectangleF(x, y, width, size * 1.65f), fmt);
    }
    static void Face(Graphics g, int color, params int[] corners)
    {
        var pts = new Point[corners.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = new Point(corners[2*i], corners[2*i+1]);
        using (var b = new SolidBrush(Ink.Hex(color))) g.FillPolygon(b, pts);
    }
    static void Station(Graphics g)
    {
        using (var wire = new Pen(Ink.Hex(0x697079), 1.5f))
        {
            g.DrawBezier(wire, 137, 367, 77, 318, 44, 377, 27, 316);
            g.DrawBezier(wire, 27, 316, 12, 268, 80, 313, 137, 278);
            g.DrawBezier(wire, 258, 351, 222, 317, 302, 328, 280, 290);
            g.DrawBezier(wire, 280, 290, 252, 251, 232, 329, 138, 281);
        }
        // Base, column and the charcoal back of the display.
        Face(g, 0x12161a, 82,336, 184,310, 226,334, 121,362);
        Face(g, 0x555f68, 84,330, 187,306, 218,324, 218,330, 115,355, 84,336);
        Face(g, 0xb8c2c7, 84,330, 187,306, 218,324, 115,349);
        Face(g, 0x818b93, 112,335, 142,289, 166,283, 181,319);
        Face(g, 0x3e4650, 112,335, 130,282, 146,279, 127,336);
        Face(g, 0x667079, 126,336, 148,280, 174,274, 158,328);
        var before = g.Save();
        using (var mat = new Matrix(1,-.236f,0,1,39,169)) g.MultiplyTransform(mat);
        Ink.Fill(g, Ink.Hex(0x717e86), 9, -5, 226, 145, 8);
        Ink.Fill(g, Ink.Hex(0x41494f), 5, -2, 229, 145, 8);
        Ink.Fill(g, Ink.Hex(0x101419), 0, 0, 230, 146, 8);
        using (var rim = Ink.Box(0,0,230,146,8)) using (var p = new Pen(Ink.Hex(0x9ca6ad),1)) g.DrawPath(p,rim);
        var display = g.Save();
        using (var glass = Ink.Box(7,7,216,126,3))
        using (var sky = new LinearGradientBrush(new Point(18,8),new Point(177,134),Ink.Hex(0xffaf63),Ink.Hex(0xff5322)))
        {
            g.SetClip(glass); g.FillRectangle(sky, 6, 6, 219, 129);
            using (var sun = new SolidBrush(Ink.Hex(0xffce88))) g.FillEllipse(sun, 134, 20, 66, 66);
            Face(g,0xff8844, 0,129, 83,88, 104,90, 133,66, 143,70, 180,50, 232,80, 232,140, 0,140);
            Face(g,0xf96227, 0,126, 46,98, 97,110, 142,84, 169,88, 225,52, 230,140, 0,140);
            Face(g,0xcb4124, 0,109, 57,116, 113,99, 128,108, 183,75, 235,78, 235,141, 0,141);
            Face(g,0x762727, 0,133, 87,122, 114,111, 153,116, 173,99, 194,94, 226,68, 229,140, 0,140);
            Face(g,0x35212a, 0,130, 113,126, 146,123, 173,110, 197,106, 225,94, 233,145, 0,145);
            Label(g, "02", "Bahnschrift", 80, Color.White, 14, 23, 149, true);
            using (var glint = new Pen(Color.FromArgb(22, Color.White)))
                for (int i = 9; i < 134; i += 4) g.DrawLine(glint, 7, i, 223, i);
        }
        g.Restore(display);
        Ink.Fill(g, Ink.Orange, 205, 138, 9, 2, 1);
        g.Restore(before);
        before = g.Save();
        using (var mat = new Matrix(1,-.24f,.89f,.56f,58,378)) g.MultiplyTransform(mat);
        Ink.Fill(g, Ink.Hex(0x101418), 1, 8, 142, 56, 6);
        Ink.Fill(g, Ink.Hex(0x677179), 0, 4, 143, 55, 5);
        Ink.Fill(g, Ink.Hex(0xb4bdc4), 0, 0, 144, 54, 5);
        for (int row = 0; row < 5; row++)
        for (int key = 0; key < 14; key++)
        {
            if (row == 4 && key > 3 && key < 9) continue;
            bool accent = key == 0 && row == 0 || key == 13 && row == 2;
            Ink.Fill(g, accent ? Ink.Orange : Ink.Hex(row == 0 || key == 0 || key == 13 ? 0x343b42 : 0x535f69),
                3 + key * 10, 3 + row * 10, row == 4 && key == 3 ? 58 : 8, 8, 1.5f);
        }
        g.Restore(before);
        before = g.Save(); g.TranslateTransform(265,358); g.RotateTransform(-53);
        Ink.Fill(g, Ink.Hex(0x101418), -16,-18,31,50,15);
        Ink.Fill(g, Ink.Hex(0xc0c8ce), -13,-22,30,47,15);
        Ink.Fill(g, Ink.Hex(0x87919b), 1,-22,1.2f,16,.6f);
        Ink.Fill(g, Ink.Hex(0x373f47), -.5f,-13,4,10,2);
        g.Restore(before);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.ScaleTransform(Width/318f, Height/684f);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var bg = new LinearGradientBrush(new Point(0,0), new Point(0,684), Ink.Hex(0x222930), Ink.Rail))
            g.FillRectangle(bg, 0, 0, 318, 684);
        using (var dot = new SolidBrush(Ink.Hex(0x42494e)))
            for (int j = 0; j < 12; j++) for (int i = 0; i < 20; i++) g.FillEllipse(dot, 7 + i*16, 292 + j*15, 1.6f,1.6f);
        using (var p = new Pen(Ink.Hex(0x707982), 1))
            foreach (int x in new[] {24,294}) foreach (int y in new[] {292,460}) {
                g.DrawLine(p, x-4,y,x+4,y); g.DrawLine(p,x,y-4,x,y+4);
            }
        Ink.Fill(g, Ink.Orange, 29, 27, 23, 17, 3);
        Ink.Fill(g, Ink.Hex(0x222930), 37, 32, 27, 22, 4);
        Ink.Fill(g, Color.White, 40, 35, 21, 15, 2);
        Ink.Fill(g, Color.White, 45, 52, 12, 2, 1);
        Label(g,"Second Seat","Bahnschrift",24,Color.White,70,26,160,true);
        Ink.Fill(g,Ink.Orange,239,29,49,22,4);
        Label(g,"LAB","Consolas",15,Ink.Rail,249,31,37,true);
        var old=g.Save(); g.TranslateTransform(67,220); g.ScaleTransform(.58f,.58f); Station(g); g.Restore(old);
        Label(g,"S E L E C T E D   D I S P L A Y","Consolas",12,Ink.Orange,29,482,267,true);
        Label(g,model,"Bahnschrift",27,Color.White,27,509,264,true);
        Label(g,mode,"Consolas",15,Ink.Hex(0xc7ced2),29,548,265,false);
    }
}

sealed class SeatSection : Button
{
    readonly string icon;
    bool hover;
    public bool Chosen;
    public SeatSection(string title,string symbol)
    {
        Text=title; icon=symbol; Cursor=Cursors.Hand; Font=Ink.Strong;
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; DoubleBuffered=true;
        AccessibleRole=AccessibleRole.PageTab;
    }
    protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover=false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.Clear(Ink.Rail);
        var fg=Chosen ? Color.White : Ink.Hex(0xc4cbd0);
        float s=Width/278f; g.SmoothingMode=SmoothingMode.AntiAlias;
        if (Chosen || hover) Ink.Fill(g,Ink.Hex(Chosen ? 0x363e45 : 0x282e34),0,0,Width,Height,8*s);
        if (Chosen) Ink.Fill(g,Ink.Orange,0,11*s,3*s,24*s,1.4f*s);
        Ink.Symbol(g,icon,Chosen ? Ink.Orange : fg,15*s,12*s,22*s);
        TextRenderer.DrawText(g,Text,Font,new Rectangle((int)(49*s),0,Width-(int)(64*s),Height),
            fg,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(4,3,Width-8,Height-6),fg,Ink.Rail);
    }
}


sealed class SeatHeading : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent.BackColor);
        e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
        using (var b = new SolidBrush(ForeColor))
            e.Graphics.DrawString(Text, Font, b, new RectangleF(-2, 0, Width + 2, Height), fmt);
    }
}

partial class SetupForm
{
    const int Rail = 318, LeftEdge = 356, FormWidth = 946, FormHeight = 684;
    readonly Panel table = new Panel {BackColor = Ink.Paper};
    readonly SeatPreview preview = new SeatPreview();
    readonly Button identify = new SeatButton("Identify monitor", "target", "rail");
    readonly Button cancel = new SeatButton("Cancel", null, "flat");
    readonly ToolTip tip = new ToolTip { InitialDelay = 350, AutoPopDelay = 10000 };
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
        if (page >= 0) pages[page].Add(c);
        return c;
    }
    Label Caption(string text, int x, int y, int width, int height, Font font, Color ink)
    {
        Label label = font == Ink.Title || font == Ink.Heading ? new SeatHeading() : new Label();
        label.Text = text; label.AutoEllipsis = true; label.UseMnemonic = false;
        label.TextAlign = ContentAlignment.MiddleLeft; label.Font = font; label.ForeColor = ink;
        return Put(label, x,y,width,height);
    }
    void IconAt(string name, int x, int y, int size)
    {
        var pic = Put(new Panel(), x, y, size, size);
        pic.Paint += (s,e) => Ink.Symbol(e.Graphics, name, Ink.Sub, 0, 0, pic.Width);
    }
    void Field(string name, Control input, string icon, int x, int y, int width)
    {
        if (icon != null) IconAt(icon, x, y+2, 18);
        int indent = icon == null ? 0 : 25;
        Caption(name, x+indent, y, width-indent, 22, Ink.Strong, Ink.Text);
        Put(new SeatField(input, name), x, y+28, width, 40);
    }
    void InputRow(int y, string icon, string name, Label device, Button find, CheckBox pause)
    {
        IconAt(icon, LeftEdge, y+8, 21);
        Caption(name, LeftEdge+32, y, 103, 37, Ink.Strong, Ink.Text);
        device.Font = Ink.Mono; device.ForeColor = Ink.Sub; device.AutoEllipsis = true;
        device.TextAlign = ContentAlignment.MiddleLeft; device.UseMnemonic = false;
        Put(device, 496,y,196,37);
        find.AccessibleName = "Find " + name.ToLowerInvariant();
        Put(find, 703,y+1,86,35); Put(pause, 846,y+3,52,32);
        tip.SetToolTip(pause, "Keep this device inactive after closing the seat.");
    }
    void Line(int y) { Put(new Panel {BackColor = Ink.Rule}, LeftEdge,y,552,1); }

    readonly CheckBox takeover = new SeatSwitch("takeover");
    readonly CheckBox sharedInput = new SeatSwitch("shared"), onlyApps = new SeatSwitch("apps"), lowCpu = new SeatSwitch("CPU"), autoService = new SeatSwitch("service");
    readonly CheckBox[] optional = SeatApps.Optional.Select(name => (CheckBox)new SeatSwitch(name)).ToArray();
    readonly SeatSection[] sections = {new SeatSection("Display & input","monitor"), new SeatSection("Session & apps","apps"), new SeatSection("User services","sliders"), new SeatSection("System","speed")};
    readonly System.Collections.Generic.List<Control>[] pages = Enumerable.Range(0,4).Select(i=>new System.Collections.Generic.List<Control>()).ToArray();
    readonly ListBox apps = new ListBox { BorderStyle=BorderStyle.None, IntegralHeight=false, DrawMode=DrawMode.OwnerDrawFixed, BackColor=Color.White, AccessibleName="Startup apps" };
    readonly Button addApp = new SeatButton("Add app","plus","light"), removeApp = new SeatButton("Remove",null,"flat");
    Label pageTitle, appHint, shareHint, takeoverHint;
    int page=-1;
    void ShowPage(int index)
    {
        if (wanted != null) { wanted.Text="Select Find"; wanted=null; }
        table.SuspendLayout();
        for (int i=0;i<sections.Length;i++) {
            bool current=i==index;
            sections[i].Chosen=current;
            sections[i].AccessibleDescription=current ? "Selected" : null;
            sections[i].Invalidate();
            foreach (var c in pages[i]) c.Visible=current;
        }
        pageTitle.Text=sections[index].Text;
        table.ResumeLayout(true);
        UpdateList();
    }

    void ToggleRow(CheckBox field,string title,string hint,int top)
    {
        Caption(title,LeftEdge,top,474,24,Ink.Strong,Ink.Text);
        Caption(hint,LeftEdge,top+27,486,38,Ink.Small,Ink.Sub);
        field.AccessibleName=title;
        Put(field,856,top+10,52,32);
    }

    void UpdateList()
    {
        appHint.Visible=sections[1].Chosen && apps.Items.Count==0;
        apps.Visible=sections[1].Chosen && apps.Items.Count>0;
        removeApp.Enabled=apps.SelectedIndex>=0 && !done;
        addApp.Enabled=apps.Items.Count<24 && !done;
    }
    void PickApps()
    {
        using (var file = new OpenFileDialog { Filter="Windows apps (*.exe)|*.exe", Multiselect=true, CheckFileExists=true, Title="Choose apps for the second seat", RestoreDirectory=true }) {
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
        int count=serviceOptions.Count(option=>option.Checked);
        foreach (var option in serviceOptions) option.Enabled=pauseUsers.Checked && !done;
        serviceCount.Text = !pauseUsers.Checked ? "OFF" : count == 0 ? "CHOOSE SERVICES" : count+" OF "+serviceOptions.Length+" SELECTED";
        serviceCount.ForeColor = pauseUsers.Checked ? Ink.Hex(0x99501c) : Ink.Sub;
    }

    void ServicesPage()
    {
        ToggleRow(pauseUsers,"Pause selected services","Check once, 10 seconds after the second seat opens. Only running services owned by that session are eligible.",82);
        Line(164);
        Caption("Second account",LeftEdge,182,302,32,Ink.Heading,Ink.Text);
        serviceCount=Caption("",663,182,245,32,Ink.Mono,Ink.Sub);
        serviceCount.TextAlign=ContentAlignment.MiddleRight;
        string[] labels={ "Screen capture", "Game DVR", "Connected devices", "Mail & calendar sync" };
        string[] details={
            "Apps that capture windows or screens may stop recording.",
            "Xbox Game Bar clips and background recording may stop.",
            "Phone Link and cross-device features may lose their connection.",
            "Messages, contacts and calendar updates may arrive later."
        };
        for(int i=0;i<serviceOptions.Length;i++) {
            var option=serviceOptions[i];
            ToggleRow(option,labels[i],details[i],239+i*74);
            option.Checked=(profile.userServices ?? new string[0]).Contains(UserServices.Names[i],StringComparer.OrdinalIgnoreCase);
            option.CheckedChanged+=(s,e)=>UpdateUserServices();
            tip.SetToolTip(option,UserServices.Names[i]+"  /  second account only");
        }
        Line(535);
        Caption("Windows can restart a service on demand. To undo a pause now, choose Resume user services in the Lab tray menu.",LeftEdge,550,550,45,Ink.Small,Ink.Sub);
        pauseUsers.Checked=profile.pauseUserServices;
        pauseUsers.CheckedChanged+=(s,e)=>UpdateUserServices();
        UpdateUserServices();
    }

    void SessionPage()
    {
        ToggleRow(onlyApps,"Apps only","Skip Explorer where supported, or request its exit at sign-in. Restore the desktop from the tray.",78);
        Line(159);
        Caption("Startup apps",LeftEdge,174,268,36,Ink.Heading,Ink.Text);
        Put(removeApp,689,173,92,37); Put(addApp,790,173,118,37);
        Caption("These apps open as the second user each time the seat starts.",LeftEdge,216,552,27,Ink.Small,Ink.Sub);
        appHint=Caption("No apps selected. Choose Add app to get started.",LeftEdge,254,552,112,Ink.Body,Ink.Sub);
        appHint.TextAlign=ContentAlignment.MiddleCenter; appHint.BackColor=Color.White;
        Put(apps,LeftEdge,254,552,112);
        apps.ItemHeight=Ink.Body.Height*3-3;
        apps.DrawItem+=(s,e)=>{
            if (e.Index<0 || e.Index>=apps.Items.Count) return;
            var path=(string)apps.Items[e.Index]; var rect=e.Bounds;
            bool selected=(e.State & DrawItemState.Selected)!=0;
            using (var b=new SolidBrush(selected ? Ink.Hex(0xffe6d9) : Color.White)) e.Graphics.FillRectangle(b,rect);
            Ink.Symbol(e.Graphics,"apps",Ink.Sub,rect.Height/4,rect.Top+rect.Height*.30f,rect.Height*.4f);
            int x=rect.Height;
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.PathEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics,Path.GetFileNameWithoutExtension(path),Ink.Strong,new Rectangle(x,rect.Top+3,rect.Width-x-8,rect.Height/2),Ink.Text,flags);
            TextRenderer.DrawText(e.Graphics,path,Ink.Small,new Rectangle(x,rect.Top+rect.Height/2-2,rect.Width-x-8,rect.Height/2),Ink.Sub,flags);
            if ((e.State & DrawItemState.Focus)!=0) e.DrawFocusRectangle();
        };
        apps.SelectedIndexChanged+=(s,e)=>UpdateList();
        addApp.Click+=(s,e)=>PickApps();
        removeApp.Click+=(s,e)=>{ if (apps.SelectedIndex>=0) apps.Items.RemoveAt(apps.SelectedIndex); UpdateList(); };
        foreach (var p in (profile.startApps ?? new string[0]).Where(SeatApps.ValidProgram)) apps.Items.Add(p);
        onlyApps.Checked=profile.appsOnly;
        Line(386);
        Caption("Close after sign-in",LeftEdge,400,523,32,Ink.Heading,Ink.Text);
        Caption("Only on the second seat. Windows may restart these components.",LeftEdge,435,552,24,Ink.Small,Ink.Sub);
        string[] labels={"Windows Widgets","Phone Link","Xbox Game Bar"};
        for (int i=0;i<optional.Length;i++){
            int top=467+i*43;
            Caption(labels[i],LeftEdge,top,444,33,Ink.Strong,Ink.Text);
            optional[i].AccessibleName="Close "+labels[i];
            Put(optional[i],856,top,52,32);
            optional[i].Checked=(profile.stopComponents ?? new string[0]).Contains(SeatApps.Optional[i]);
        }
    }
    void AdjustInput()
    {
        foreach (var c in new Control[]{mouse,keyboard,findMouse,findKeyboard,pauseKeyboard,pauseMouse}) c.Enabled=!sharedInput.Checked && !done && !Setup.Preview;
        shareHint.Text=sharedInput.Checked ? "Press " + SharedInput.Shortcut + " to control seat 2. Press again to return. Your devices stay connected to Windows." :
            "Pick a mouse and keyboard for seat 2. To undo Pause on close, choose Release devices in the tray.";
        takeover.Enabled=!sharedInput.Checked && !done;
        takeoverHint.Text=sharedInput.Checked ? "Already available with main controls. Turn off the option above to use a dedicated USB pair as well." :
            "Press " + SharedInput.Shortcut + " to take over from the dedicated devices. Press again to give control back.";
        if (sharedInput.Checked && wanted!=null) { wanted.Text="Select Find"; wanted=null; }
    }


    void Design()
    {
        SuspendLayout(); table.SuspendLayout();
        Text = "Second Seat Lab"; Font = Ink.Body; ForeColor = Ink.Text; BackColor = Ink.Paper;
        FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96,96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(FormWidth, FormHeight);
        Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        table.Size = ClientSize; Controls.Add(table); table.MouseDown += Drag;
        Put(preview, 0,0,Rail,FormHeight); preview.MouseDown += Drag;
        for(int i=0;i<sections.Length;i++) {
            int index=i;
            sections[i].SetBounds(20,77+i*51,278,45);
            sections[i].Click+=(s,e)=>ShowPage(index);
            preview.Controls.Add(sections[i]);
        }
        pageTitle = Caption("Display & input", LeftEdge,18,470,46,Ink.Title,Ink.Text);
        pageTitle.MouseDown += Drag;
        var min = Put(new SeatButton("", "min", "flat") { AccessibleName = "Minimize", TabStop = false },850,19,34,34);
        var close = Put(new SeatButton("", "close", "flat") { AccessibleName = "Close", TabStop = false },890,19,34,34);
        min.Click += (s,e) => WindowState = FormWindowState.Minimized;
        close.Click += (s,e) => Close();
        page=0;
        Field("Monitor", monitor, "monitor", LeftEdge,80,336);
        Field("Refresh rate", refresh, "speed", 710,80,198);
        Field("Audio output", sound, "sound", LeftEdge,161,552);
        identify.SetBounds(30,604,258,44); preview.Controls.Add(identify);
        identify.Click += (s,e) => Flash(monitor.SelectedItem as Choice);
        tip.SetToolTip(refresh, "Auto follows Windows. A separate refresh rate is saved for each display.");
        Line(252);
        Caption("Input devices",LeftEdge,268,300,32,Ink.Heading,Ink.Text);
        Caption("Use main mouse and keyboard only",LeftEdge,312,460,24,Ink.Strong,Ink.Text);
        shareHint=Caption("",LeftEdge,339,476,44,Ink.Small,Ink.Sub);
        sharedInput.AccessibleName="Use main mouse and keyboard only";
        Put(sharedInput,856,317,52,32);
        sharedInput.Checked=profile.shareInput;
        sharedInput.CheckedChanged+=(s,e)=>AdjustInput();
        Caption("Dedicated USB",LeftEdge,396,320,25,Ink.Small,Ink.Sub);
        Caption("Pause on close",778,396,130,25,Ink.Small,Ink.Sub).TextAlign = ContentAlignment.MiddleRight;
        InputRow(432,"mouse","Mouse",mouse,findMouse,pauseMouse);
        InputRow(480,"keys","Keyboard",keyboard,findKeyboard,pauseKeyboard);
        Line(527);
        Caption("Allow takeover from main controls",LeftEdge,536,480,24,Ink.Strong,Ink.Text);
        takeoverHint=Caption("",LeftEdge,561,486,44,Ink.Small,Ink.Sub);
        takeover.AccessibleName="Allow takeover from main controls";
        Put(takeover,856,550,52,32);
        takeover.Checked=profile.allowTakeover;
        AdjustInput();
        page=1;
        SessionPage();
        page=2;
        ServicesPage();
        page=3;
        ToggleRow(lowCpu,"Reduce RDP CPU usage","Slow down the extra RDP video stream. The local display keeps its selected refresh rate.",84);
        lowCpu.Checked=profile.reduceCpu;
        Line(160);
        ToggleRow(autoService,"Start service with Windows","Start the service at boot and show the tray icon when you sign in. The second seat stays closed until you open it.",183);
        autoService.Checked=!Setup.Preview && Setup.AutoStart;
        Caption("Choose Stop service in the tray to shut it down. Use the Start Second Seat Lab desktop shortcut to bring it back.",LeftEdge,270,542,54,Ink.Body,Ink.Sub);
        Line(343);
        Caption("Windows sign-in",LeftEdge,365,300,32,Ink.Heading,Ink.Text);
        Field("Local account",user,null,LeftEdge,415,267);
        Field("Password",password,null,641,415,267);
        about.ForeColor = Ink.Sub; about.Font = Ink.Small; about.UseMnemonic = false; about.AutoEllipsis = true;
        Put(about,LeftEdge,495,552,42);
        page=-1;
        ShowPage(0);
        Line(611);
        said.Font = Ink.Small; said.TextAlign = ContentAlignment.MiddleLeft;
        said.AutoEllipsis = true; said.UseMnemonic = false; Put(said,LeftEdge,614,300,64);
        Put(cancel,661,625,80,42); Put(go,752,625,156,42);
        cancel.Click += (s,e) => Close(); CancelButton = cancel; AcceptButton = go;
        tip.SetToolTip(close,"Close"); tip.SetToolTip(min,"Minimize");
        FormClosing += (s,e) => { if (saving && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        Disposed += (s,e) => tip.Dispose();
        table.ResumeLayout(); ResumeLayout(true);
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        int extra = table.Height > work.Height ? SystemInformation.VerticalScrollBarWidth : 0;
        AutoScroll = extra > 0 || table.Width > work.Width;
        ClientSize = new Size(Math.Min(work.Width, table.Width + extra), Math.Min(work.Height, table.Height));
        ActiveControl = go;
    }

    void UpdatePreview()
    {
        var screen = monitor.SelectedItem as Choice;
        preview.ShowMode(screen, refresh.SelectedItem as Choice);
        identify.Enabled = !Setup.Preview && screen != null && Hardware.ScreenOf(screen) != null;
        tip.SetToolTip(monitor, screen == null ? "Choose a display for the second seat." : screen.Name);
    }
}
