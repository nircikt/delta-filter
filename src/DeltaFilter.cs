// 三角洲滤镜 (DeltaFilter) — 轻量化 · 不注入游戏 · 中文
// 1) 全屏色彩矩阵：Windows 放大镜 API（MagSetFullscreenColorEffect），一次调用生效，零持续开销
// 2) 柔和叠加：在任意预设上再压对比 / 抬中间调（游戏加加「柔和」观感），可 0-100 调
// 3) 准星：单层 32bpp 分层窗口，UpdateLayeredWindow 只画一次，静止 0% CPU
// 4) 前台检测：300 ms 一次 GetForegroundWindow，无进程缓存（避免 PID 复用误判）
// 编译：csc /nologo /codepage:65001 /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

#region 原生
static class N
{
    [DllImport("magnification.dll", SetLastError = true)] public static extern bool MagInitialize();
    [DllImport("magnification.dll", SetLastError = true)] public static extern bool MagUninitialize();
    [DllImport("magnification.dll", SetLastError = true)] public static extern bool MagSetFullscreenColorEffect(ref float pEffect);

    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

    public const uint MOD_ALT = 1, MOD_CONTROL = 2;
    public const int WM_HOTKEY = 0x0312;

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
    public const byte AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;
    public const int ULW_ALPHA = 2;
}
#endregion

#region 配置
class CrossCfg
{
    public bool On = false;
    public int Style = 3;      // 0 十字 1 点 2 圆环 3 十字+点 4 T形
    public int Len = 10, Thick = 2, Gap = 5, Alpha = 235;
    public int R = 0, G = 255, B = 0;
    public bool Outline = true;
    public string Match = "delta";
}

class Cfg
{
    public bool FilterOn = false;
    public bool Auto = true;          // true: 滤镜只在匹配的游戏位于前台时生效，切到桌面/别的程序自动还原
    public int Sat = 100, Con = 100, Bri = 0, Hue = 0, Temp = 0, Tint = 0, Soft = 0;
    public string Preset = "原图";
    public CrossCfg Cross = new CrossCfg();

    public static string Dir
    {
        get
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeltaFilter");
            if (!Directory.Exists(d)) Directory.CreateDirectory(d);
            return d;
        }
    }
    static string F { get { return Path.Combine(Dir, "config.ini"); } }

    public static Cfg Load()
    {
        Cfg c = new Cfg();
        try
        {
            if (!File.Exists(F)) return c;
            string sec = "";
            foreach (string raw in File.ReadAllLines(F, Encoding.UTF8))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l.StartsWith(";") || l.StartsWith("#")) continue;
                if (l.StartsWith("[") && l.EndsWith("]")) { sec = l.Substring(1, l.Length - 2).ToLowerInvariant(); continue; }
                int e = l.IndexOf('='); if (e <= 0) continue;
                string k = l.Substring(0, e).Trim().ToLowerInvariant(), v = l.Substring(e + 1).Trim();
                if (sec == "filter")
                {
                    if (k == "on") c.FilterOn = v == "1";
                    else if (k == "auto") c.Auto = v == "1";
                    else if (k == "sat") c.Sat = I(v, c.Sat);
                    else if (k == "con") c.Con = I(v, c.Con);
                    else if (k == "bri") c.Bri = I(v, c.Bri);
                    else if (k == "hue") c.Hue = I(v, c.Hue);
                    else if (k == "temp") c.Temp = I(v, c.Temp);
                    else if (k == "tint") c.Tint = I(v, c.Tint);
                    else if (k == "soft") c.Soft = I(v, c.Soft);
                    else if (k == "preset") c.Preset = v;
                }
                else if (sec == "cross")
                {
                    if (k == "on") c.Cross.On = v == "1";
                    else if (k == "style") c.Cross.Style = I(v, c.Cross.Style);
                    else if (k == "len") c.Cross.Len = I(v, c.Cross.Len);
                    else if (k == "thick") c.Cross.Thick = I(v, c.Cross.Thick);
                    else if (k == "gap") c.Cross.Gap = I(v, c.Cross.Gap);
                    else if (k == "alpha") c.Cross.Alpha = I(v, c.Cross.Alpha);
                    else if (k == "r") c.Cross.R = I(v, c.Cross.R);
                    else if (k == "g") c.Cross.G = I(v, c.Cross.G);
                    else if (k == "b") c.Cross.B = I(v, c.Cross.B);
                    else if (k == "outline") c.Cross.Outline = v == "1";
                    else if (k == "match") c.Cross.Match = v;
                }
            }
        }
        catch { }
        return c;
    }
    static int I(string s, int d) { int r; return int.TryParse(s, out r) ? r : d; }

    public void Save()
    {
        try
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("[filter]");
            s.AppendLine("on=" + (FilterOn ? "1" : "0"));
            s.AppendLine("auto=" + (Auto ? "1" : "0"));
            s.AppendLine("sat=" + Sat); s.AppendLine("con=" + Con); s.AppendLine("bri=" + Bri);
            s.AppendLine("hue=" + Hue); s.AppendLine("temp=" + Temp); s.AppendLine("tint=" + Tint);
            s.AppendLine("soft=" + Soft);
            s.AppendLine("preset=" + Preset);
            s.AppendLine("[cross]");
            s.AppendLine("on=" + (Cross.On ? "1" : "0"));
            s.AppendLine("style=" + Cross.Style);
            s.AppendLine("len=" + Cross.Len); s.AppendLine("thick=" + Cross.Thick);
            s.AppendLine("gap=" + Cross.Gap); s.AppendLine("alpha=" + Cross.Alpha);
            s.AppendLine("r=" + Cross.R); s.AppendLine("g=" + Cross.G); s.AppendLine("b=" + Cross.B);
            s.AppendLine("outline=" + (Cross.Outline ? "1" : "0"));
            s.AppendLine("match=" + Cross.Match);
            string tmp = F + ".tmp";
            File.WriteAllText(tmp, s.ToString(), new UTF8Encoding(false));
            if (File.Exists(F)) File.Delete(F);
            File.Move(tmp, F);
        }
        catch { }
    }
}
#endregion

#region 矩阵
static class Mx
{
    public struct P { public int Sat, Con, Bri, Hue, Temp, Tint, Soft; }

    static float[,] Sat3(float s)
    {
        float lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
        float[,] m = new float[3, 3];
        m[0, 0] = lr * (1 - s) + s; m[0, 1] = lg * (1 - s); m[0, 2] = lb * (1 - s);
        m[1, 0] = lr * (1 - s); m[1, 1] = lg * (1 - s) + s; m[1, 2] = lb * (1 - s);
        m[2, 0] = lr * (1 - s); m[2, 1] = lg * (1 - s); m[2, 2] = lb * (1 - s) + s;
        return m;
    }

    static float[,] Hue3(float deg)
    {
        double h = deg * Math.PI / 180.0;
        float c = (float)Math.Cos(h), s = (float)Math.Sin(h);
        float[,] m = new float[3, 3];
        m[0, 0] = 0.213f + c * 0.787f - s * 0.213f; m[0, 1] = 0.715f - c * 0.715f - s * 0.715f; m[0, 2] = 0.072f - c * 0.072f + s * 0.928f;
        m[1, 0] = 0.213f - c * 0.213f + s * 0.143f; m[1, 1] = 0.715f + c * 0.285f + s * 0.140f; m[1, 2] = 0.072f - c * 0.072f - s * 0.283f;
        m[2, 0] = 0.213f - c * 0.213f - s * 0.787f; m[2, 1] = 0.715f - c * 0.715f + s * 0.715f; m[2, 2] = 0.072f + c * 0.928f + s * 0.072f;
        return m;
    }

    static float[,] Gain3(float gr, float gg, float gb)
    {
        float[,] m = new float[3, 3];
        m[0, 0] = gr; m[1, 1] = gg; m[2, 2] = gb;
        return m;
    }

    static float[,] Mul(float[,] a, float[,] b)
    {
        float[,] r = new float[3, 3];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                float t = 0;
                for (int k = 0; k < 3; k++) t += a[i, k] * b[k, j];
                r[i, j] = t;
            }
        return r;
    }

    public static float[] Build(P p)
    {
        float[,] m = Sat3(p.Sat / 100f);
        m = Mul(Hue3(p.Hue * 0.6f), m);                                                  // 色相
        m = Mul(Gain3(1f + p.Temp / 250f, 1f - p.Tint / 250f, 1f - p.Temp / 250f), m);    // 色温 / 绿-品红

        // 柔和叠加：压对比 + 抬中间调，观感变软但不糊（0-100）
        float soft = p.Soft / 100f;
        float c = p.Con / 100f * (1f - 0.20f * soft);
        float off = 0.5f - 0.5f * c + (p.Bri + 6f * soft) / 100f;

        float[] o = new float[25];
        // MagSetFullscreenColorEffect 的矩阵是「行向量」语义：out = [R,G,B,A,1] × M
        // 所以把 3x3 的 m 转置写入，offset 放第 5 行（索引 20..22），不是第 5 列。
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++) o[j * 5 + i] = c * m[i, j];
            o[20 + i] = off;
        }
        o[18] = 1f; o[24] = 1f;
        return o;
    }

    public static float[] Identity { get { return Build(new P { Sat = 100, Con = 100, Soft = 0 }); } }

    public static string Dump(float[] m)
    {
        StringBuilder s = new StringBuilder();
        for (int r = 0; r < 5; r++)
        {
            s.Append("  [");
            for (int c = 0; c < 5; c++) s.AppendFormat("{0,8:F4}", m[r * 5 + c]);
            s.AppendLine(" ]");
        }
        return s.ToString();
    }
}
#endregion

class Preset
{
    public string Name; public int Sat, Con, Bri, Hue, Temp, Tint;
    public Preset(string n, int s, int c, int b, int h, int t, int ti)
    { Name = n; Sat = s; Con = c; Bri = b; Hue = h; Temp = t; Tint = ti; }
}

#region 准星窗口
class CrossForm : Form
{
    public CrossCfg C = new CrossCfg();
    int lastX = int.MinValue, lastY = int.MinValue;

    public CrossForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.Black;
        Size = new Size(64, 64);
        Location = new Point(-4000, -4000);
        SetStyle(ControlStyles.Opaque, true);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000020 | 0x00080000 | 0x08000000 | 0x00000080 | 0x00000008;
            return cp;
        }
    }

    public void Redraw()
    {
        int pad = C.Thick + 3;
        int half = C.Gap + C.Len + pad;
        int size = Math.Max(24, half * 2);
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Draw(g, size / 2f, size / 2f, C, 255);
            }
            Push(bmp);
        }
    }

    public static void Draw(Graphics g, float cx, float cy, CrossCfg c, int alphaScale)
    {
        int a = c.Alpha * alphaScale / 255;
        Color col = Color.FromArgb(a, c.R, c.G, c.B);
        Color edge = Color.FromArgb(Math.Min(255, a), 0, 0, 0);
        float t = c.Thick;
        int len = c.Len, gap = c.Gap;

        Pen[] pens;
        if (c.Outline) pens = new Pen[] { new Pen(edge, t + 2f), new Pen(col, t) };
        else pens = new Pen[] { new Pen(col, t) };
        foreach (Pen p in pens) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; }

        foreach (Pen p in pens)
        {
            switch (c.Style)
            {
                case 0:
                    g.DrawLine(p, cx, cy - gap, cx, cy - gap - len);
                    g.DrawLine(p, cx, cy + gap, cx, cy + gap + len);
                    g.DrawLine(p, cx - gap, cy, cx - gap - len, cy);
                    g.DrawLine(p, cx + gap, cy, cx + gap + len, cy);
                    break;
                case 1:
                    {
                        float r = Math.Max(1.2f, t * 0.9f);
                        using (SolidBrush b = new SolidBrush(p.Color)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                    }
                    break;
                case 2:
                    g.DrawEllipse(p, cx - len, cy - len, len * 2f, len * 2f);
                    break;
                case 3:
                    g.DrawLine(p, cx, cy - gap, cx, cy - gap - len);
                    g.DrawLine(p, cx, cy + gap, cx, cy + gap + len);
                    g.DrawLine(p, cx - gap, cy, cx - gap - len, cy);
                    g.DrawLine(p, cx + gap, cy, cx + gap + len, cy);
                    {
                        float r = Math.Max(1.2f, t * 0.8f);
                        using (SolidBrush b = new SolidBrush(p.Color)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                    }
                    break;
                case 4:
                    g.DrawLine(p, cx, cy + gap, cx, cy + gap + len);
                    g.DrawLine(p, cx - gap, cy, cx - gap - len, cy);
                    g.DrawLine(p, cx + gap, cy, cx + gap + len, cy);
                    break;
            }
        }
        foreach (Pen p in pens) p.Dispose();
    }

    void Push(Bitmap bmp)
    {
        IntPtr screen = N.GetDC(IntPtr.Zero);
        IntPtr memDc = N.CreateCompatibleDC(screen);
        IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldObj = N.SelectObject(memDc, hBmp);

        N.POINT src = new N.POINT(0, 0);
        N.SIZE sz = new N.SIZE(bmp.Width, bmp.Height);
        N.POINT dst = new N.POINT(Location.X, Location.Y);
        N.BLENDFUNCTION bf = new N.BLENDFUNCTION();
        bf.BlendOp = N.AC_SRC_OVER; bf.SourceConstantAlpha = 255; bf.AlphaFormat = N.AC_SRC_ALPHA;

        N.UpdateLayeredWindow(Handle, screen, ref dst, ref sz, memDc, ref src, 0, ref bf, N.ULW_ALPHA);

        N.SelectObject(memDc, oldObj);
        N.DeleteObject(hBmp);
        N.DeleteDC(memDc);
        N.ReleaseDC(IntPtr.Zero, screen);
        if (Width != bmp.Width || Height != bmp.Height) Size = new Size(bmp.Width, bmp.Height);
    }

    public void PlaceAt(int screenCx, int screenCy)
    {
        int x = screenCx - Width / 2, y = screenCy - Height / 2;
        if (x == lastX && y == lastY) return;
        lastX = x; lastY = y;
        Location = new Point(x, y);
        if (IsHandleCreated) N.SetWindowPos(Handle, new IntPtr(-1), x, y, Width, Height, 0x0010 | 0x0040);
    }
}
#endregion

class MainForm : Form
{
    static readonly Preset[] P = new Preset[] {
        new Preset("原图",            100, 100,  0,  0,   0,   0),
        // 柔和族：游戏加加「柔和」的观感（降对比 / 略提亮 / 微暖），并把「动态 + 远距目标辨识」
        // 一起做进去 —— 柔和不等于糊：抬中间调把远处暗处的人浮出来，抬饱和 + 冷色去雾
        // 拉大与灰绿场景的色差，对比度压在 100 以下不刺眼。
        new Preset("柔和",             94,  92,  4,  0,   3,   0),
        new Preset("柔和·清晰",        118,  97,  5, -3,  -4,   0),
        new Preset("柔和·远距",        130, 104,  6, -5,  -5,   0),
        new Preset("游戏加加·鲜艳",    142, 105,  0,  0,   4,   0),
        new Preset("游戏加加·清晰",    116, 113,  2,  0,   0,   0),
        new Preset("游戏加加·电影",    108, 110, -3,  6,   8,   0),
        new Preset("鹰眼·动态",        150, 118,  2, -4,  -6,   0),
        new Preset("鹰眼·远距",        162, 126,  4,  0,  -4,   0),
        new Preset("竞技·高对比",      108, 121,  3,  0,  -3,   0),
        new Preset("游戏加加·冷调",    112, 105,  0,  0, -10,   0),
        new Preset("游戏加加·暖调",    116, 104,  0,  0,  12,   0),
        new Preset("夜间·低蓝光",       95,  98, -2,  0,   9,   0),
    };

    Cfg cfg;
    bool magOk, closing;
    bool filterApplied;               // 上一次实际下发给放大镜的状态（只在变化时调用 API）
    int supDepth;
    string hotkeyWarn;
    CrossForm cross;

    CheckBox chkFilter, chkCross, chkAuto;
    ComboBox cbPreset, cbStyle;
    TrackBar tbSat, tbCon, tbBri, tbHue, tbTmp, tbTin, tbSoft;
    Label vSat, vCon, vBri, vHue, vTmp, vTin, vSoft;
    TrackBar tbLen, tbThick, tbGap, tbAlpha;
    Label vLen, vThick, vGap, vAlpha;
    Panel preview;
    TextBox txtMatch;
    NotifyIcon tray;
    System.Windows.Forms.Timer tmr, saveTimer;

    public MainForm(int startTab)
    {
        cfg = Cfg.Load();
        magOk = N.MagInitialize();
        cross = new CrossForm();
        cross.C = cfg.Cross;

        Text = "三角洲滤镜 — 轻量调色 + 柔和 + 准星（不注入游戏）";
        ClientSize = new Size(500, 620);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9f);
        BackColor = Color.FromArgb(247, 248, 250);

        TabControl tabs = new TabControl();
        tabs.SetBounds(10, 8, 480, 572);
        Controls.Add(tabs);

        TabPage t1 = new TabPage("滤镜（色彩矩阵）");
        t1.BackColor = Color.FromArgb(250, 251, 253);
        tabs.TabPages.Add(t1);
        TabPage t2 = new TabPage("准星");
        t2.BackColor = Color.FromArgb(250, 251, 253);
        tabs.TabPages.Add(t2);

        // ---------- 滤镜页 ----------
        Label lp = new Label(); lp.Text = "预设"; lp.SetBounds(14, 18, 40, 22); t1.Controls.Add(lp);
        cbPreset = new ComboBox();
        cbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (Preset x in P) cbPreset.Items.Add(x.Name);
        cbPreset.SetBounds(56, 14, 230, 24);
        cbPreset.SelectedIndexChanged += delegate { OnPreset(); };
        t1.Controls.Add(cbPreset);

        chkFilter = new CheckBox();
        chkFilter.Text = "启用（Ctrl+Alt+0 开/关）";
        chkFilter.SetBounds(14, 46, 250, 24);
        chkFilter.CheckedChanged += delegate { if (supDepth == 0) { ApplyFilter(); Save(); } };
        t1.Controls.Add(chkFilter);

        chkAuto = new CheckBox();
        chkAuto.Text = "仅游戏前台时生效";
        chkAuto.SetBounds(270, 46, 200, 24);
        chkAuto.CheckedChanged += delegate { if (supDepth == 0) { ApplyFilter(); Save(); } };
        t1.Controls.Add(chkAuto);

        tbSat = Slider(t1, "饱和度", 76, 40, 220, out vSat);
        tbCon = Slider(t1, "对比度", 124, 70, 150, out vCon);
        tbBri = Slider(t1, "亮度", 172, -25, 25, out vBri);
        tbHue = Slider(t1, "色相", 220, -30, 30, out vHue);
        tbTmp = Slider(t1, "色温 暖/冷", 268, -20, 20, out vTmp);
        tbTin = Slider(t1, "色调 绿/品红", 316, -20, 20, out vTin);
        tbSoft = Slider(t1, "柔和强度", 364, 0, 100, out vSoft);

        Button bReset = new Button();
        bReset.Text = "复位为原图"; bReset.SetBounds(14, 414, 110, 28);
        bReset.Click += delegate { cbPreset.SelectedIndex = 0; tbSoft.Value = 0; };
        t1.Controls.Add(bReset);

        Button bHide = new Button();
        bHide.Text = "隐藏到托盘"; bHide.SetBounds(132, 414, 106, 28);
        bHide.Click += delegate { Hide(); };
        t1.Controls.Add(bHide);

        Button bQuit = new Button();
        bQuit.Text = "退出"; bQuit.SetBounds(246, 414, 70, 28);
        bQuit.Click += delegate { Quit(); };
        t1.Controls.Add(bQuit);

        Label info = new Label();
        info.ForeColor = Color.FromArgb(110, 116, 124);
        info.Text = "原理：Windows 放大镜全屏色彩矩阵（MagSetFullscreenColorEffect）。\r\n"
                  + "不注入、不读内存、不调驱动 —— 一次 API 调用生效，静止零开销。\r\n"
                  + "「柔和强度」在任何预设上再压一档对比、抬一档中间调；柔和族预设已把\r\n"
                  + "远端/动态目标辨识一起调好（抬中间调 + 抬饱和 + 冷色去雾）。\r\n"
                  + "热键：Ctrl+Alt+0 开关；1~9 切预设；X 开关准星。建议无边框/全屏窗口化。";
        info.SetBounds(14, 450, 440, 108);
        t1.Controls.Add(info);

        // ---------- 准星页 ----------
        chkCross = new CheckBox();
        chkCross.Text = "启用准星（Ctrl+Alt+X 开关，仅目标程序前台时显示）";
        chkCross.SetBounds(14, 14, 400, 24);
        chkCross.CheckedChanged += delegate { if (supDepth == 0) { ApplyCross(); Save(); } };
        t2.Controls.Add(chkCross);

        Label ls = new Label(); ls.Text = "形状"; ls.SetBounds(14, 48, 40, 22); t2.Controls.Add(ls);
        cbStyle = new ComboBox();
        cbStyle.DropDownStyle = ComboBoxStyle.DropDownList;
        cbStyle.Items.AddRange(new object[] { "十字", "点", "圆环", "十字+点", "T 形" });
        cbStyle.SetBounds(56, 44, 120, 24);
        cbStyle.SelectedIndexChanged += delegate { if (supDepth == 0) { ReadCrossUI(); ApplyCross(); Save(); } };
        t2.Controls.Add(cbStyle);

        Label lc = new Label(); lc.Text = "颜色"; lc.SetBounds(196, 48, 40, 22); t2.Controls.Add(lc);
        Color[] swatch = new Color[] { Color.FromArgb(0,255,0), Color.FromArgb(0,255,255), Color.FromArgb(255,0,255),
                                       Color.FromArgb(255,255,0), Color.FromArgb(255,64,64), Color.FromArgb(255,255,255) };
        for (int i = 0; i < swatch.Length; i++)
        {
            Button b = new Button();
            b.SetBounds(238 + i * 32, 42, 26, 26);
            b.BackColor = swatch[i];
            b.FlatStyle = FlatStyle.Flat;
            Color c = swatch[i];
            b.Click += delegate
            {
                cfg.Cross.R = c.R; cfg.Cross.G = c.G; cfg.Cross.B = c.B;
                ReadCrossUI(); ApplyCross(); Save();
            };
            t2.Controls.Add(b);
        }

        tbLen = Slider(t2, "大小", 80, 2, 40, out vLen);
        tbThick = Slider(t2, "粗细", 132, 1, 8, out vThick);
        tbGap = Slider(t2, "间隙", 184, 0, 24, out vGap);
        tbAlpha = Slider(t2, "不透明度", 236, 60, 255, out vAlpha);

        Label lm = new Label(); lm.Text = "目标程序（进程名包含）"; lm.SetBounds(14, 288, 170, 22); t2.Controls.Add(lm);
        txtMatch = new TextBox();
        txtMatch.SetBounds(14, 312, 200, 24);
        txtMatch.TextChanged += delegate { if (supDepth == 0) { ReadCrossUI(); Save(); } };
        t2.Controls.Add(txtMatch);

        Button bUseFg = new Button();
        bUseFg.Text = "取当前前台程序";
        bUseFg.SetBounds(222, 311, 126, 26);
        bUseFg.Click += delegate { string e = FgExe(); if (e != null) txtMatch.Text = e; };
        t2.Controls.Add(bUseFg);

        preview = new Panel();
        preview.SetBounds(360, 286, 96, 96);
        preview.BackColor = Color.FromArgb(30, 34, 40);
        preview.Paint += delegate(object s, PaintEventArgs e) { PaintPreview(e.Graphics); };
        t2.Controls.Add(preview);

        Label li = new Label();
        li.ForeColor = Color.FromArgb(110, 116, 124);
        li.Text = "实现：单层 32bpp 分层窗口 + UpdateLayeredWindow，只绘制一次；\r\n"
                + "静止时不刷新，CPU 占用 0（对比 Game Bar 载体的准星，那个天然要每帧回调）。\r\n"
                + "位置跟随前台游戏窗口中心；点击穿透，不影响操作。";
        li.SetBounds(14, 396, 440, 90);
        t2.Controls.Add(li);

        ReadCfgUI();
        ApplyFilter();
        MakeTray();
        RegisterHotkeys();
        ApplyDpiScale();
        if (startTab == 1) tabs.SelectedIndex = 1;

        tmr = new System.Windows.Forms.Timer(); tmr.Interval = 300; tmr.Tick += delegate { OnTick(); }; tmr.Start();
        saveTimer = new System.Windows.Forms.Timer(); saveTimer.Interval = 600;
        saveTimer.Tick += delegate { saveTimer.Stop(); cfg.Save(); };

        FormClosing += OnClosing;
        Shown += delegate
        {
            if (hotkeyWarn != null) MessageBox.Show(this, hotkeyWarn, "热键注册失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
    }

    // 手写坐标的窗体在 DPI-aware 进程里不会自动放大，这里按当前 DPI 手动缩放一次
    void ApplyDpiScale()
    {
        float s;
        using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;
        if (s <= 1.05f) return;
        SuspendLayout();
        Scale(new SizeF(s, s));
        ClientSize = new Size((int)Math.Round(500 * s), (int)Math.Round(620 * s));
        ResumeLayout(true);
    }

    TrackBar Slider(Control parent, string name, int y, int min, int max, out Label val)
    {
        Label l = new Label(); l.Text = name; l.SetBounds(14, y + 3, 88, 22); parent.Controls.Add(l);
        TrackBar t = new TrackBar();
        t.Minimum = min; t.Maximum = max; t.TickStyle = TickStyle.None;
        t.SetBounds(104, y, 250, 26);
        parent.Controls.Add(t);
        Label v = new Label(); v.SetBounds(360, y + 3, 90, 22); parent.Controls.Add(v);
        val = v;
        t.ValueChanged += delegate
        {
            UpdateVals();
            if (supDepth == 0) { ApplyFilter(); ApplyCross(); Save(); }
        };
        return t;
    }

    void Sup() { supDepth++; }
    void Unsup() { if (supDepth > 0) supDepth--; }

    void UpdateVals()
    {
        if (vSat != null) vSat.Text = tbSat.Value + " %";
        if (vCon != null) vCon.Text = tbCon.Value + " %";
        if (vBri != null) vBri.Text = Sg(tbBri.Value);
        if (vHue != null) vHue.Text = Sg(tbHue.Value);
        if (vTmp != null) vTmp.Text = Sg(tbTmp.Value);
        if (vTin != null) vTin.Text = Sg(tbTin.Value);
        if (vSoft != null) vSoft.Text = tbSoft.Value + " / 100";
        if (vLen != null) vLen.Text = tbLen.Value.ToString();
        if (vThick != null) vThick.Text = tbThick.Value.ToString();
        if (vGap != null) vGap.Text = tbGap.Value.ToString();
        if (vAlpha != null) vAlpha.Text = (tbAlpha.Value * 100 / 255) + " %";
    }
    static string Sg(int v) { return (v > 0 ? "+" : "") + v; }

    void ReadCfgUI()
    {
        Sup();
        try
        {
            tbSat.Value = Cl(cfg.Sat, 40, 220);
            tbCon.Value = Cl(cfg.Con, 70, 150);
            tbBri.Value = Cl(cfg.Bri, -25, 25);
            tbHue.Value = Cl(cfg.Hue, -30, 30);
            tbTmp.Value = Cl(cfg.Temp, -20, 20);
            tbTin.Value = Cl(cfg.Tint, -20, 20);
            tbSoft.Value = Cl(cfg.Soft, 0, 100);
            int idx = 0;
            for (int i = 0; i < P.Length; i++) if (P[i].Name == cfg.Preset) idx = i;
            cbPreset.SelectedIndex = idx;
            chkFilter.Checked = cfg.FilterOn;
            chkAuto.Checked = cfg.Auto;

            CrossCfg c = cfg.Cross;
            cbStyle.SelectedIndex = Cl(c.Style, 0, 4);
            tbLen.Value = Cl(c.Len, 2, 40);
            tbThick.Value = Cl(c.Thick, 1, 8);
            tbGap.Value = Cl(c.Gap, 0, 24);
            tbAlpha.Value = Cl(c.Alpha, 60, 255);
            chkCross.Checked = c.On;
            txtMatch.Text = c.Match;
        }
        finally { Unsup(); }
        UpdateVals();
        cross.C = cfg.Cross;
        cross.Redraw();
    }

    static int Cl(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

    void OnPreset()
    {
        if (supDepth > 0) return;                    // 初始化期间不响应，避免用中间值覆盖配置
        int i = cbPreset.SelectedIndex;
        if (i < 0 || i >= P.Length) return;
        Preset p = P[i];
        Sup();
        try
        {
            tbSat.Value = Cl(p.Sat, 40, 220);
            tbCon.Value = Cl(p.Con, 70, 150);
            tbBri.Value = Cl(p.Bri, -25, 25);
            tbHue.Value = Cl(p.Hue, -30, 30);
            tbTmp.Value = Cl(p.Temp, -20, 20);
            tbTin.Value = Cl(p.Tint, -20, 20);
            if (i > 0) chkFilter.Checked = true;
        }
        finally { Unsup(); }
        UpdateVals();
        ApplyFilter(); Save();
    }

    void ApplyFilter()
    {
        if (!magOk) return;
        float[] m;
        bool active = chkFilter.Checked && (!chkAuto.Checked || Match(FgExe()));
        if (active)
            m = Mx.Build(new Mx.P
            {
                Sat = tbSat.Value, Con = tbCon.Value, Bri = tbBri.Value,
                Hue = tbHue.Value, Temp = tbTmp.Value, Tint = tbTin.Value, Soft = tbSoft.Value
            });
        else m = Mx.Identity;
        N.MagSetFullscreenColorEffect(ref m[0]);
        filterApplied = active;
        Sync();
    }

    void ReadCrossUI()
    {
        CrossCfg c = cfg.Cross;
        c.Style = cbStyle.SelectedIndex < 0 ? 3 : cbStyle.SelectedIndex;
        c.Len = tbLen.Value; c.Thick = tbThick.Value; c.Gap = tbGap.Value; c.Alpha = tbAlpha.Value;
        c.Match = txtMatch.Text.Trim();
        if (c.Match.Length == 0) c.Match = "delta";
        cross.C = c;
        if (preview != null) preview.Invalidate();
    }

    void ApplyCross()
    {
        cfg.Cross.On = chkCross.Checked;
        cross.Redraw();
        if (preview != null) preview.Invalidate();
        if (!chkCross.Checked) { if (cross.Visible) cross.Hide(); return; }
        string exe = FgExe();
        if (Match(exe)) ShowCross();
    }

    bool Match(string exe)
    {
        if (exe == null) return false;
        string m = cfg.Cross.Match;
        if (string.IsNullOrEmpty(m)) m = "delta";
        return exe.ToLowerInvariant().Contains(m.ToLowerInvariant());
    }

    void PaintPreview(Graphics g)
    {
        g.Clear(Color.FromArgb(30, 34, 40));
        CrossForm.Draw(g, preview.Width / 2f, preview.Height / 2f, cfg.Cross, 255);
    }

    void ShowCross()
    {
        if (!chkCross.Checked) return;
        cross.Redraw();
        if (!cross.Visible) cross.Show();
        cross.TopMost = true;
        PlaceCross();
    }

    void PlaceCross()
    {
        IntPtr h = N.GetForegroundWindow();
        N.RECT r;
        if (h == IntPtr.Zero || !N.GetWindowRect(h, out r)) return;
        cross.PlaceAt((r.L + r.R) / 2, (r.T + r.B) / 2);
    }

    string FgExe()
    {
        uint pid; string exe;
        return FgInfo(out pid, out exe) ? exe : null;
    }

    bool FgInfo(out uint pid, out string exe)
    {
        pid = 0; exe = null;
        IntPtr h = N.GetForegroundWindow();
        if (h == IntPtr.Zero) return false;
        uint p; N.GetWindowThreadProcessId(h, out p);
        if (p == 0) return false;
        pid = p;
        try { exe = Process.GetProcessById((int)p).ProcessName + ".exe"; return true; }
        catch { return false; }
    }

    void OnTick()
    {
        // 自动模式：游戏前台 → 套用已保存的滤镜；切出去 → 立刻还原桌面原色
        bool want = chkFilter.Checked && (!chkAuto.Checked || Match(FgExe()));
        if (want != filterApplied) ApplyFilter();
        if (!chkCross.Checked) { if (cross.Visible) cross.Hide(); return; }
        string exe = FgExe();
        if (Match(exe))
        {
            if (!cross.Visible) ShowCross();
            else PlaceCross();
        }
        else if (cross.Visible) cross.Hide();
    }

    void MakeTray()
    {
        tray = new NotifyIcon();
        tray.Icon = SystemIcons.Application;
        tray.Visible = true;
        tray.Text = "三角洲滤镜";
        ContextMenuStrip m = new ContextMenuStrip();
        m.Items.Add("显示窗口", null, delegate { Show(); WindowState = FormWindowState.Normal; Activate(); });
        m.Items.Add("开 / 关滤镜", null, delegate { chkFilter.Checked = !chkFilter.Checked; });
        m.Items.Add("开 / 关准星", null, delegate { chkCross.Checked = !chkCross.Checked; });
        ToolStripMenuItem sub = new ToolStripMenuItem("预设");
        for (int i = 0; i < P.Length; i++)
        {
            int k = i;
            sub.DropDownItems.Add(P[i].Name, null, delegate { cbPreset.SelectedIndex = k; });
        }
        m.Items.Add(sub);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("退出", null, delegate { Quit(); });
        tray.ContextMenuStrip = m;
        tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
        Sync();
    }

    void Sync()
    {
        if (tray == null) return;
        string t = "三角洲滤镜 — " + (chkFilter.Checked ? cbPreset.Text : "滤镜关")
                 + " / 准星" + (chkCross.Checked ? "开" : "关");
        if (t.Length > 62) t = t.Substring(0, 62);
        tray.Text = t;
    }

    void RegisterHotkeys()
    {
        List<string> fail = new List<string>();
        if (!N.RegisterHotKey(Handle, 100, N.MOD_CONTROL | N.MOD_ALT, 0x30)) fail.Add("Ctrl+Alt+0（滤镜开关）");
        int n = Math.Min(P.Length, 9);
        for (int i = 0; i < n; i++)
        {
            uint vk = (uint)(0x31 + i);
            if (!N.RegisterHotKey(Handle, i + 1, N.MOD_CONTROL | N.MOD_ALT, vk))
                fail.Add("Ctrl+Alt+" + (i + 1) + "（" + P[i].Name + "）");
        }
        if (!N.RegisterHotKey(Handle, 200, N.MOD_CONTROL | N.MOD_ALT, 0x58)) fail.Add("Ctrl+Alt+X（准星开关）");
        if (fail.Count > 0)
        {
            StringBuilder s = new StringBuilder("以下热键被其他程序占用，未能注册（可改用托盘菜单操作）：\r\n\r\n");
            foreach (string f in fail) s.AppendLine("  " + f);
            hotkeyWarn = s.ToString();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == N.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == 100) chkFilter.Checked = !chkFilter.Checked;
            else if (id == 200) chkCross.Checked = !chkCross.Checked;
            else if (id >= 1 && id <= P.Length) cbPreset.SelectedIndex = id - 1;
        }
        base.WndProc(ref m);
    }

    void Save()
    {
        cfg.FilterOn = chkFilter.Checked;
        cfg.Auto = chkAuto.Checked;
        cfg.Sat = tbSat.Value; cfg.Con = tbCon.Value; cfg.Bri = tbBri.Value;
        cfg.Hue = tbHue.Value; cfg.Temp = tbTmp.Value; cfg.Tint = tbTin.Value;
        cfg.Soft = tbSoft.Value;
        cfg.Preset = (cbPreset.SelectedIndex >= 0 && cbPreset.SelectedIndex < P.Length) ? P[cbPreset.SelectedIndex].Name : "原图";
        cfg.Cross.On = chkCross.Checked;
        cfg.Cross.Style = cbStyle.SelectedIndex < 0 ? 3 : cbStyle.SelectedIndex;
        cfg.Cross.Len = tbLen.Value; cfg.Cross.Thick = tbThick.Value;
        cfg.Cross.Gap = tbGap.Value; cfg.Cross.Alpha = tbAlpha.Value;
        string mm = txtMatch.Text.Trim();
        cfg.Cross.Match = mm.Length == 0 ? "delta" : mm;
        Sync();
        if (saveTimer != null) { saveTimer.Stop(); saveTimer.Start(); }
        else cfg.Save();
    }

    void FlushSave()
    {
        if (saveTimer != null) saveTimer.Stop();
        cfg.Save();
    }

    void OnClosing(object s, FormClosingEventArgs e)
    {
        if (!closing)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            // 关机 / 注销 / 任务管理器结束：直接走清理，别拦
        }
        for (int i = 1; i <= Math.Min(P.Length, 9); i++) N.UnregisterHotKey(Handle, i);
        N.UnregisterHotKey(Handle, 100);
        N.UnregisterHotKey(Handle, 200);
        FlushSave();
        float[] id = Mx.Identity;
        if (magOk) { N.MagSetFullscreenColorEffect(ref id[0]); N.MagUninitialize(); }
        if (cross != null) { cross.Hide(); cross.Dispose(); }
        if (tray != null) { tray.Visible = false; tray.Dispose(); }
    }

    void Quit() { closing = true; Close(); }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool selftest = false, dump = false;
        int startTab = 0;
        foreach (string a in args)
        {
            if (a == "--selftest") selftest = true;
            if (a == "--dumpmatrix") dump = true;
            if (a == "--tab2") startTab = 1;
        }

        if (dump)
        {
            StringBuilder r = new StringBuilder();
            r.AppendLine("=== Identity ===");
            r.Append(Mx.Dump(Mx.Identity));
            Preset[] ps = new Preset[] {
                new Preset("柔和", 94, 92, 4, 0, 3, 0),
                new Preset("柔和·清晰", 118, 97, 5, -3, -4, 0),
                new Preset("柔和·远距", 130, 104, 6, -5, -5, 0),
                new Preset("鹰眼·动态", 150, 118, 2, -4, -6, 0),
            };
            foreach (Preset p in ps)
            {
                r.AppendLine("=== " + p.Name + " ===");
                r.Append(Mx.Dump(Mx.Build(new Mx.P
                {
                    Sat = p.Sat, Con = p.Con, Bri = p.Bri, Hue = p.Hue, Temp = p.Temp, Tint = p.Tint, Soft = 0
                })));
            }
            r.AppendLine("=== 柔和 preset + Soft=60 ===");
            r.Append(Mx.Dump(Mx.Build(new Mx.P { Sat = 94, Con = 92, Bri = 4, Soft = 60 })));
            r.AppendLine("=== Soft=100 on 原图（对比应降 20%，offset 应升 0.06）===");
            r.Append(Mx.Dump(Mx.Build(new Mx.P { Sat = 100, Con = 100, Bri = 0, Soft = 100 })));
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "deltafilter_matrix.txt"), r.ToString(), Encoding.UTF8);
            return 0;
        }

        if (selftest)
        {
            StringBuilder r = new StringBuilder(); int code = 0;
            try
            {
                bool init = N.MagInitialize();
                r.AppendLine("MagInitialize=" + init);
                float[] m = Mx.Build(new Mx.P { Sat = 118, Con = 97, Bri = 5, Hue = -3, Temp = -4, Soft = 40 });
                bool set = N.MagSetFullscreenColorEffect(ref m[0]);
                r.AppendLine("SetEffect(柔和·清晰+soft40)=" + set);
                Thread.Sleep(250);
                float[] id = Mx.Identity;
                bool back = N.MagSetFullscreenColorEffect(ref id[0]);
                r.AppendLine("Restore=" + back);
                N.MagUninitialize();
                code = (init && set && back) ? 0 : 2;
                r.AppendLine("ExitCode=" + code);
            }
            catch (Exception ex) { r.AppendLine("EX: " + ex); code = 3; }

            try
            {
                CrossCfg c = new CrossCfg();
                using (Bitmap b = new Bitmap(72, 72, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(b))
                {
                    CrossForm.Draw(g, 36, 36, c, 255);
                    int n = 0;
                    for (int y = 0; y < b.Height; y += 2) for (int x = 0; x < b.Width; x += 2) if (b.GetPixel(x, y).A > 0) n++;
                    r.AppendLine("CrosshairPixels=" + n);
                }
            }
            catch (Exception ex) { r.AppendLine("CROSS_EX: " + ex); code = 4; }

            File.WriteAllText(Path.Combine(Path.GetTempPath(), "deltafilter_selftest.txt"), r.ToString(), Encoding.UTF8);
            return code;
        }

        bool created;
        using (Mutex mu = new Mutex(true, "DeltaFilter_SingleInstance", out created))
        {
            if (!created) return 0;
            N.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(startTab));
        }
        return 0;
    }
}
