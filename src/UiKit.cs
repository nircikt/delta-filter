// UiKit.cs — DeltaFilter 的轻量自绘控件库
// 设计语言参考 github.com/lihuithe/xiaohei-ui：暖白底、极细描边、大圆角、黑色主按钮、留白与层级。
// 全部用 GDI+ / GDI 绘制，不引入 WinForms 皮肤库或第三方依赖。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

static class Ui
{
    public static float S = 1f;

    public static readonly Color Ink = Color.FromArgb(24, 24, 27);
    public static readonly Color InkHover = Color.FromArgb(39, 39, 42);
    public static readonly Color InkSoft = Color.FromArgb(63, 63, 70);
    public static readonly Color Muted = Color.FromArgb(113, 113, 122);
    public static readonly Color Faint = Color.FromArgb(161, 161, 170);
    public static readonly Color Border = Color.FromArgb(228, 228, 231);
    public static readonly Color BorderHover = Color.FromArgb(212, 212, 216);
    public static readonly Color BorderSoft = Color.FromArgb(238, 238, 241);
    public static readonly Color Side = Color.FromArgb(245, 245, 246);
    public static readonly Color SideHover = Color.FromArgb(238, 238, 241);
    public static readonly Color SideSel = Color.FromArgb(232, 232, 236);
    public static readonly Color Subtle = Color.FromArgb(244, 244, 245);
    public static readonly Color SubtleHover = Color.FromArgb(234, 234, 237);
    public static readonly Color White = Color.White;
    public static readonly Color Track = Color.FromArgb(212, 212, 216);

    static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

    public static int P(float v) { return (int)Math.Round(v * S); }
    public static float PF(float v) { return v * S; }

    public static Rectangle Rf(int x, int y, int w, int h)
    {
        return new Rectangle(P(x), P(y), P(w), P(h));
    }
    public static RectangleF RF(float x, float y, float w, float h)
    {
        return new RectangleF(x * S, y * S, w * S, h * S);
    }

    public static Font F(float px, FontStyle st = FontStyle.Regular)
    {
        string key = px.ToString("0.##") + "|" + (int)st;
        Font f;
        if (fonts.TryGetValue(key, out f)) return f;
        try { f = new Font("Microsoft YaHei UI", px * S, st, GraphicsUnit.Pixel); }
        catch { f = new Font(SystemFonts.MessageBoxFont.FontFamily, px * S, st, GraphicsUnit.Pixel); }
        fonts[key] = f;
        return f;
    }

    public static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        GraphicsPath p = new GraphicsPath();
        if (w <= 0 || h <= 0) return p;
        float d = r * 2f;
        if (d > w) d = w;
        if (d > h) d = h;
        if (d <= 0.1f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
    {
        using (GraphicsPath p = Round(r.X, r.Y, r.Width, r.Height, radius * S))
        using (SolidBrush b = new SolidBrush(color)) g.FillPath(b, p);
    }

    public static void Card(Graphics g, float x, float y, float w, float h, float radius, Color fill, Color border)
    {
        RectangleF r = RF(x, y, w, h);
        using (GraphicsPath p = Round(r.X, r.Y, r.Width, r.Height, radius * S))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
            using (Pen pen = new Pen(border, Math.Max(1f, S))) g.DrawPath(pen, p);
        }
    }

    public static void Text(Graphics g, string text, Font font, Color color, float x, float y, float w, float h, TextFormatFlags more)
    {
        TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                          | TextFormatFlags.VerticalCenter | more;
        TextRenderer.DrawText(g, text, font, new Rectangle(P(x), P(y), P(w), P(h)), color, f);
    }
    public static void Text(Graphics g, string text, Font font, Color color, float x, float y, float w, float h)
    {
        Text(g, text, font, color, x, y, w, h, TextFormatFlags.Left);
    }

    public static Icon LoadIcon(int size, bool smallFallback)
    {
        try
        {
            Assembly asm = typeof(Ui).Assembly;
            using (Stream s = asm.GetManifestResourceStream("DeltaFilter.ico"))
            {
                if (s != null) return new Icon(s, new Size(size, size));
            }
        }
        catch { }
        try
        {
            if (smallFallback) return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch { }
        return SystemIcons.Application;
    }
}

class UiControl : Control
{
    public UiControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Ui.White;
        TabStop = false;
        DoubleBuffered = true;
    }
}

class UiButton : UiControl
{
    public const int Primary = 0, Outline = 1, Subtle = 2, Ghost = 3;
    public int Kind = Primary;
    bool hover, down, keyHeld;
    Color parentBg = Ui.White;

    public UiButton()
    {
        Cursor = Cursors.Hand;
        TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && !keyHeld)
        {
            keyHeld = true; OnClick(EventArgs.Empty); e.Handled = true;
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) keyHeld = false; base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { keyHeld = false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Width / Ui.S, h = Height / Ui.S;
        Color fill, border = Color.Empty, fore;
        if (Kind == Primary) { fill = down ? Color.FromArgb(9, 9, 11) : (hover ? Ui.InkHover : Ui.Ink); fore = Color.White; }
        else if (Kind == Outline) { fill = hover ? Color.FromArgb(250, 250, 251) : Ui.White; border = hover ? Ui.BorderHover : Ui.Border; fore = Ui.Ink; }
        else if (Kind == Subtle) { fill = down ? Color.FromArgb(228, 228, 231) : (hover ? Ui.SubtleHover : Ui.Subtle); fore = Ui.Ink; }
        else { fill = down ? Ui.Subtle : (hover ? Ui.Subtle : parentBg); fore = hover ? Ui.Ink : Ui.Muted; }
        g.Clear(parentBg);
        using (GraphicsPath p = Ui.Round(0.5f * Ui.S, 0.5f * Ui.S, w * Ui.S - Ui.S, h * Ui.S - Ui.S, 10f * Ui.S))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
            if (border != Color.Empty) using (Pen pen = new Pen(border, Math.Max(1f, Ui.S))) g.DrawPath(pen, p);
            if (Focused) using (Pen fp = new Pen(Color.FromArgb(90, Ui.Ink), Math.Max(1f, Ui.S))) g.DrawPath(fp, p);
        }
        Rectangle textRect = new Rectangle(Ui.P(6), 0, Width - Ui.P(12), Height);
        TextRenderer.DrawText(g, Text, Ui.F(13f, FontStyle.Bold), textRect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

class UiToggle : UiControl
{
    bool _checked, hover, keyHeld;
    public event EventHandler CheckedChanged;

    public UiToggle() { Cursor = Cursors.Hand; TabStop = true; SetStyle(ControlStyles.Selectable, true); }
    public bool Checked
    {
        get { return _checked; }
        set
        {
            if (_checked == value) return;
            _checked = value; Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !keyHeld)
        {
            keyHeld = true; Checked = !Checked; e.Handled = true;
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) keyHeld = false; base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { keyHeld = false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        Color track = _checked ? (hover ? Color.FromArgb(39, 39, 42) : Ui.Ink) : (hover ? Ui.Muted : Ui.Faint);
        Ui.FillRound(g, Ui.RF(0, (h - 24f) / 2f, w, 24f), 12f, track);
        float d = 18f, y = (h - d) / 2f, x = _checked ? w - 3f - d : 3f;
        using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, Ui.RF(x, y, d, d));
    }
}

class UiSlider : UiControl
{
    int min = 0, max = 100, val = 0, step = 1;
    bool dragging, hover;
    public event EventHandler ValueChanged;

    public UiSlider() { Cursor = Cursors.Hand; TabStop = true; SetStyle(ControlStyles.Selectable, true); }
    public int Minimum { get { return min; } set { min = value; if (val < min) val = min; Invalidate(); } }
    public int Maximum { get { return max; } set { max = value; if (val > max) val = max; Invalidate(); } }
    public int Step { get { return step; } set { step = Math.Max(1, value); } }
    public int Value
    {
        get { return val; }
        set
        {
            int nv = value; if (nv < min) nv = min; if (nv > max) nv = max;
            if (nv == val) return;
            val = nv; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }
    void FromX(int px)
    {
        float w = Width / Ui.S;
        float x = px / Ui.S;
        float a = 8f, b = w - 8f;
        float ratio = (x - a) / (b - a);
        if (ratio < 0f) ratio = 0f; if (ratio > 1f) ratio = 1f;
        int raw = min + (int)Math.Round(ratio * (max - min));
        if (step > 1) raw = min + (int)Math.Round((raw - min) / (double)step) * step;
        Value = raw;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            dragging = true; Capture = true; Focus(); FromX(e.X); Invalidate();
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging && (e.Button & MouseButtons.Left) != 0) FromX(e.X);
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && e.Button == MouseButtons.Left) { dragging = false; Capture = false; Invalidate(); }
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && dragging) { dragging = false; Invalidate(); }
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnLostFocus(EventArgs e) { dragging = false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Value = val + Math.Sign(e.Delta) * step;
        base.OnMouseWheel(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value = val - step; e.Handled = true; }
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value = val + step; e.Handled = true; }
        else if (e.KeyCode == Keys.Home) { Value = min; e.Handled = true; }
        else if (e.KeyCode == Keys.End) { Value = max; e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S, cy = h / 2f;
        float r = 8f, a = r, b = w - r;
        float ratio = max == min ? 0f : (val - min) / (float)(max - min);
        float x = a + (b - a) * ratio;
        Ui.FillRound(g, Ui.RF(a, cy - 2f, b - a, 4f), 2f, Ui.Track);
        if (x > a + 0.5f) Ui.FillRound(g, Ui.RF(a, cy - 2f, x - a, 4f), 2f, Ui.Ink);
        float halo = 10.2f;
        using (SolidBrush bwhite = new SolidBrush(Ui.White)) g.FillEllipse(bwhite, Ui.RF(x - halo, cy - halo, halo * 2, halo * 2));
        float tr = (hover || dragging) ? 8.2f : 7.4f;
        using (SolidBrush bink = new SolidBrush(Ui.Ink)) g.FillEllipse(bink, Ui.RF(x - tr, cy - tr, tr * 2, tr * 2));
    }
}

class UiSelectPopup : Form
{
    UiSelect owner;
    int hover = -1;
    float itemH = 34f, pad = 6f;
    public UiSelectPopup(UiSelect o)
    {
        owner = o;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Ui.White;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        int n = o.Items.Count;
        ClientSize = new Size(o.Width, Ui.P((int)(pad * 2 + n * itemH)));
        using (GraphicsPath p = Ui.Round(0, 0, Width, Height, 12f * Ui.S)) Region = new Region(p);
        Deactivate += delegate { Close(); };
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.KeyCode == Keys.Down) hover = Math.Min(n - 1, hover + 1);
            else if (e.KeyCode == Keys.Up) hover = Math.Max(0, hover - 1);
            else if (e.KeyCode == Keys.Enter && hover >= 0) { Choose(hover); return; }
            Invalidate();
        };
        MouseMove += delegate(object s, MouseEventArgs e) { int i = Hit(e.Y); if (i != hover) { hover = i; Invalidate(); } };
        MouseLeave += delegate { hover = -1; Invalidate(); };
        MouseClick += delegate(object s, MouseEventArgs e) { int i = Hit(e.Y); if (i >= 0) Choose(i); else Close(); };
    }
    protected override bool ShowWithoutActivation { get { return false; } }
    protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
    int Hit(int y)
    {
        float ly = y / Ui.S;
        int i = (int)Math.Floor((ly - pad) / itemH);
        if (i < 0 || i >= owner.Items.Count) return -1;
        return i;
    }
    void Choose(int i)
    {
        owner.SelectedIndex = i;
        Close();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        using (GraphicsPath p = Ui.Round(0.5f, 0.5f, w - 1f, h - 1f, 12f * Ui.S))
        using (Pen pen = new Pen(Ui.Border, Math.Max(1f, Ui.S))) g.DrawPath(pen, p);
        for (int i = 0; i < owner.Items.Count; i++)
        {
            bool sel = i == owner.SelectedIndex;
            float y = pad + i * itemH;
            if (i == hover || sel)
            {
                Ui.FillRound(g, Ui.RF(pad, y, w - pad * 2f, itemH - 2f), 8f, i == hover ? Ui.Subtle : Color.FromArgb(247, 247, 248));
            }
            Ui.Text(g, owner.Items[i], Ui.F(13f, sel ? FontStyle.Bold : FontStyle.Regular), sel ? Ui.Ink : Ui.InkSoft,
                pad + 10f, y, w - pad * 2f - 38f, itemH - 2f, TextFormatFlags.Left);
            if (sel)
            {
                float cx = w - 22f, cy = y + (itemH - 2f) / 2f;
                using (Pen cp = new Pen(Ui.Ink, 1.8f * Ui.S))
                {
                    cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                    g.DrawLines(cp, new PointF[] { Ui.RF(cx - 5f, cy, 0f, 0f).Location, Ui.RF(cx - 1.5f, cy + 3.5f, 0f, 0f).Location, Ui.RF(cx + 5.5f, cy - 4f, 0f, 0f).Location });
                }
            }
        }
    }
}

class UiSelect : UiControl
{
    List<string> items = new List<string>();
    int idx = -1;
    bool hover;
    UiSelectPopup popup;
    public event EventHandler SelectedIndexChanged;

    public UiSelect() { Cursor = Cursors.Hand; TabStop = true; SetStyle(ControlStyles.Selectable, true); }
    public List<string> Items { get { return items; } }
    public int SelectedIndex
    {
        get { return idx; }
        set
        {
            int nv = value; if (nv < -1 || nv >= items.Count) return;
            if (nv == idx) return;
            idx = nv; Invalidate();
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) OpenPopup();
        base.OnMouseDown(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { OpenPopup(); e.Handled = true; }
        base.OnKeyDown(e);
    }
    void OpenPopup()
    {
        if (popup != null && !popup.IsDisposed) { popup.Activate(); return; }
        Focus();
        popup = new UiSelectPopup(this);
        int n = items.Count;
        int h = Ui.P((int)(12 + n * 34));
        Point loc = PointToScreen(new Point(0, Height + Ui.P(5)));
        Rectangle wa = Screen.FromControl(this).WorkingArea;
        if (loc.Y + h > wa.Bottom) loc.Y = PointToScreen(new Point(0, 0)).Y - h - Ui.P(5);
        loc.Y = Math.Max(wa.Top + Ui.P(4), loc.Y);
        if (loc.X + Width > wa.Right) loc.X = wa.Right - Width - Ui.P(4);
        if (loc.X < wa.Left + Ui.P(4)) loc.X = wa.Left + Ui.P(4);
        popup.Location = loc;
        Form f = FindForm();
        if (f != null) popup.Show(f); else popup.Show();
        popup.Activate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        bool open = popup != null && !popup.IsDisposed;
        using (GraphicsPath p = Ui.Round(0.5f * Ui.S, 0.5f * Ui.S, w * Ui.S - Ui.S, h * Ui.S - Ui.S, 10f * Ui.S))
        {
            using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(250, 250, 251) : Ui.White)) g.FillPath(b, p);
            using (Pen pen = new Pen(open ? Ui.Faint : (hover ? Ui.BorderHover : Ui.Border), Math.Max(1f, Ui.S))) g.DrawPath(pen, p);
        }
        string t = (idx >= 0 && idx < items.Count) ? items[idx] : "";
        Ui.Text(g, t, Ui.F(13f), Ui.Ink, 14f, 0, w - 44f, h, TextFormatFlags.Left);
        float cx = w - 20f, cy = h / 2f;
        using (Pen pen = new Pen(Ui.Muted, 1.7f * Ui.S))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, new PointF[] { Ui.RF(cx - 4.5f, cy - 2.2f, 0f, 0f).Location, Ui.RF(cx, cy + 2.4f, 0f, 0f).Location, Ui.RF(cx + 4.5f, cy - 2.2f, 0f, 0f).Location });
        }
    }
}

class UiInput : UiControl
{
    TextBox box;
    bool hover, focused;
    public event EventHandler ValueChanged;

    public UiInput()
    {
        box = new TextBox();
        box.BorderStyle = BorderStyle.None;
        box.Font = Ui.F(13f);
        box.ForeColor = Ui.Ink;
        box.BackColor = Ui.White;
        box.MaxLength = 120;
        Controls.Add(box);
        box.TextChanged += delegate { if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); };
        box.Enter += delegate { focused = true; Invalidate(); };
        box.Leave += delegate { focused = false; Invalidate(); };
        box.MouseEnter += delegate { hover = true; Invalidate(); };
        box.MouseLeave += delegate { hover = false; Invalidate(); };
        Cursor = Cursors.IBeam;
        BackColor = Ui.White;
    }
    public string Value { get { return box.Text; } set { box.Text = value; } }
    public int MaxLength { get { return box.MaxLength; } set { box.MaxLength = value; } }
    public void SelectAllText() { box.SelectAll(); }
    public void FocusInput() { box.Focus(); box.SelectAll(); }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (box == null) return;
        int h = Ui.P(24);
        box.SetBounds(Ui.P(14), (Height - h) / 2 - Ui.P(0.5f), Math.Max(20, Width - Ui.P(28)), h);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { box.Focus(); base.OnMouseDown(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        using (GraphicsPath p = Ui.Round(0.5f * Ui.S, 0.5f * Ui.S, w * Ui.S - Ui.S, h * Ui.S - Ui.S, 10f * Ui.S))
        {
            using (SolidBrush b = new SolidBrush(Ui.White)) g.FillPath(b, p);
            Color bc = focused ? Ui.InkSoft : (hover ? Ui.BorderHover : Ui.Border);
            using (Pen pen = new Pen(bc, (focused ? 1.4f : 1f) * Ui.S)) g.DrawPath(pen, p);
        }
    }
}

class UiSwatch : UiControl
{
    public Color Color = Color.Lime;
    bool selected, hover;
    public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
    public UiSwatch() { Cursor = Cursors.Hand; }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float cx = Width / Ui.S / 2f, cy = Height / Ui.S / 2f;
        float r = 10.6f;
        using (SolidBrush b = new SolidBrush(Color)) g.FillEllipse(b, Ui.RF(cx - r, cy - r, r * 2, r * 2));
        using (Pen pen = new Pen(Color.FromArgb(70, 0, 0, 0), 1f * Ui.S)) g.DrawEllipse(pen, Ui.RF(cx - r, cy - r, r * 2, r * 2));
        if (selected || hover)
        {
            float rr = selected ? 13.2f : 13.0f;
            using (Pen pen = new Pen(selected ? Ui.Ink : Ui.BorderHover, (selected ? 1.8f : 1.2f) * Ui.S))
                g.DrawEllipse(pen, Ui.RF(cx - rr, cy - rr, rr * 2, rr * 2));
        }
        if (selected)
        {
            int lum = (Color.R * 299 + Color.G * 587 + Color.B * 114) / 1000;
            Color ck = lum > 150 ? Ui.Ink : Color.White;
            using (Pen cp = new Pen(ck, 1.9f * Ui.S))
            {
                cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                g.DrawLines(cp, new PointF[] { Ui.RF(cx - 4.2f, cy + 0.2f, 0f, 0f).Location, Ui.RF(cx - 1.1f, cy + 3.3f, 0f, 0f).Location, Ui.RF(cx + 4.5f, cy - 3.1f, 0f, 0f).Location });
            }
        }
    }
}

class UiBadge : UiControl
{
    string text = "";
    int tone = 0;
    public UiBadge() { }
    public void SetState(string t, int newTone)
    {
        if (text == t && tone == newTone) return;
        text = t; tone = newTone; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        Color bg, fg, dot;
        if (tone == 2) { bg = Color.FromArgb(236, 253, 245); fg = Color.FromArgb(21, 128, 61); dot = Color.FromArgb(34, 197, 94); }
        else if (tone == 1) { bg = Color.FromArgb(255, 251, 235); fg = Color.FromArgb(180, 83, 9); dot = Color.FromArgb(245, 158, 11); }
        else { bg = Ui.Subtle; fg = Ui.Muted; dot = Ui.Faint; }
        Ui.FillRound(g, Ui.RF(0, 0, w, h), h / 2f, bg);
        using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, Ui.RF(12.5f, h / 2f - 3f, 6f, 6f));
        Ui.Text(g, text, Ui.F(12f, FontStyle.Bold), fg, 24f, 0, w - 30f, h, TextFormatFlags.Left);
    }
}

class UiNav : UiControl
{
    bool hover, selected;
    int kind;
    public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
    public UiNav(int k) { kind = k; Cursor = Cursors.Hand; BackColor = Ui.Side; TabStop = true; SetStyle(ControlStyles.Selectable, true); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } base.OnKeyDown(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.Side);
        float w = Width / Ui.S, h = Height / Ui.S;
        if (selected) Ui.FillRound(g, Ui.RF(0, 0, w, h), 10f, Ui.SideSel);
        else if (hover) Ui.FillRound(g, Ui.RF(0, 0, w, h), 10f, Ui.SideHover);
        Color c = selected ? Ui.Ink : Color.FromArgb(82, 82, 91);
        float cx = 27f, cy = h / 2f;
        using (Pen pen = new Pen(c, 1.6f * Ui.S))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            if (kind == 0)
            {
                float[] ys = { cy - 5f, cy, cy + 5f };
                float[] ks = { cx + 2.5f, cx - 3.5f, cx + 3.5f };
                for (int i = 0; i < 3; i++)
                {
                    g.DrawLine(pen, Ui.RF(cx - 8f, ys[i], 16f, 0.01f).Location, Ui.RF(cx + 8f, ys[i], 16f, 0.01f).Location);
                    using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, Ui.RF(ks[i] - 2.2f, ys[i] - 2.2f, 4.4f, 4.4f));
                }
            }
            else if (kind == 1)
            {
                g.DrawEllipse(pen, Ui.RF(cx - 5.6f, cy - 5.6f, 11.2f, 11.2f));
                g.DrawLine(pen, Ui.RF(cx, cy - 8.8f, 0.01f, 0.01f).Location, Ui.RF(cx, cy - 5f, 0.01f, 0.01f).Location);
                g.DrawLine(pen, Ui.RF(cx, cy + 5f, 0.01f, 0.01f).Location, Ui.RF(cx, cy + 8.8f, 0.01f, 0.01f).Location);
                g.DrawLine(pen, Ui.RF(cx - 8.8f, cy, 0.01f, 0.01f).Location, Ui.RF(cx - 5f, cy, 0.01f, 0.01f).Location);
                g.DrawLine(pen, Ui.RF(cx + 5f, cy, 0.01f, 0.01f).Location, Ui.RF(cx + 8.8f, cy, 0.01f, 0.01f).Location);
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, Ui.RF(cx - 1.3f, cy - 1.3f, 2.6f, 2.6f));
            }
            else
            {
                // 齿轮：外圈 + 八个齿 + 内圈，表示「工具 / 系统设置」
                g.DrawEllipse(pen, Ui.RF(cx - 5.4f, cy - 5.4f, 10.8f, 10.8f));
                g.DrawEllipse(pen, Ui.RF(cx - 1.9f, cy - 1.9f, 3.8f, 3.8f));
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    float x1 = cx + (float)(Math.Cos(ang) * 5.9), y1 = cy + (float)(Math.Sin(ang) * 5.9);
                    float x2 = cx + (float)(Math.Cos(ang) * 8.6), y2 = cy + (float)(Math.Sin(ang) * 8.6);
                    g.DrawLine(pen, Ui.RF(x1, y1, 0.01f, 0.01f).Location, Ui.RF(x2, y2, 0.01f, 0.01f).Location);
                }
            }
        }
        string label = kind == 0 ? "调色" : (kind == 1 ? "准星" : "工具");
        Ui.Text(g, label, Ui.F(13f, selected ? FontStyle.Bold : FontStyle.Regular), selected ? Ui.Ink : Ui.InkSoft,
            47f, 0, w - 52f, h, TextFormatFlags.Left);
    }
}

class UiWinButton : UiControl
{
    bool hover;
    int kind;
    public UiWinButton(int k) { kind = k; Cursor = Cursors.Hand; }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S, cx = w / 2f, cy = h / 2f;
        if (hover)
        {
            Color bg = kind == 1 ? Color.FromArgb(254, 226, 226) : Ui.Subtle;
            Ui.FillRound(g, Ui.RF(0, 0, w, h), 8f, bg);
        }
        Color c = (kind == 1 && hover) ? Color.FromArgb(185, 28, 28) : Color.FromArgb(82, 82, 91);
        using (Pen pen = new Pen(c, 1.45f * Ui.S))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            if (kind == 0)
            {
                g.DrawLine(pen, Ui.RF(cx - 5f, cy, 0.01f, 0.01f).Location, Ui.RF(cx + 5f, cy, 0.01f, 0.01f).Location);
            }
            else
            {
                g.DrawLine(pen, Ui.RF(cx - 4.3f, cy - 4.3f, 0.01f, 0.01f).Location, Ui.RF(cx + 4.3f, cy + 4.3f, 0.01f, 0.01f).Location);
                g.DrawLine(pen, Ui.RF(cx + 4.3f, cy - 4.3f, 0.01f, 0.01f).Location, Ui.RF(cx - 4.3f, cy + 4.3f, 0.01f, 0.01f).Location);
            }
        }
    }
}

class UiPreview : UiControl
{
    public CrossCfg Cfg;
    public UiPreview() { }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.White);
        float w = Width / Ui.S, h = Height / Ui.S;
        using (GraphicsPath p = Ui.Round(0, 0, Width, Height, 16f * Ui.S))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 24, 27))) g.FillPath(b, p);
            // 极淡的取景框角标，让纯黑预览在小参数时也有参照物
            float m = 15f, arm = 7f;
            using (Pen cp = new Pen(Color.FromArgb(64, 63, 70), Math.Max(1f, 1.2f * Ui.S)))
            {
                cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round;
                float l = Ui.S * m, r = Width - Ui.S * m, t = Ui.S * m, bt = Height - Ui.S * m, a = Ui.S * arm;
                g.DrawLines(cp, new PointF[] { new PointF(l, t + a), new PointF(l, t), new PointF(l + a, t) });
                g.DrawLines(cp, new PointF[] { new PointF(r - a, t), new PointF(r, t), new PointF(r, t + a) });
                g.DrawLines(cp, new PointF[] { new PointF(r, bt - a), new PointF(r, bt), new PointF(r - a, bt) });
                g.DrawLines(cp, new PointF[] { new PointF(l + a, bt), new PointF(l, bt), new PointF(l, bt - a) });
            }
            if (Cfg != null)
            {
                GraphicsState st = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                g.TranslateTransform(Width / 2f, Height / 2f);
                float ext;
                if (Cfg.Style == 1) ext = Math.Max(1.2f, Cfg.Thick * 0.9f) + Cfg.Thick / 2f + 1f;
                else if (Cfg.Style == 2) ext = Cfg.Len + Cfg.Thick / 2f + 1f;
                else ext = Cfg.Gap + Cfg.Len + Cfg.Thick / 2f + 1f;
                float scale = Math.Min(3.2f, Math.Min(Width, Height) * 0.41f / Math.Max(1f, ext));
                g.ScaleTransform(scale, scale);
                CrossForm.Draw(g, 0, 0, Cfg, 255);
                g.Restore(st);
            }
        }
    }
}
