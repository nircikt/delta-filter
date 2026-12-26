// 三角洲滤镜 (DeltaFilter) — 轻量化 · 不注入游戏 · 中文
// 1) 全屏色彩矩阵：Windows 放大镜 API（MagSetFullscreenColorEffect），一次调用生效，零持续开销
// 2) 柔和叠加：在任意预设上再压对比 / 抬中间调，形成更柔和的观感，可 0-100 调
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
    public const int MaxCustomPresets = 12;
    public bool FilterOn = false;
    public bool Auto = true;          // true: 滤镜只在匹配的游戏位于前台时生效，切到桌面/别的程序自动还原
    public int Sat = 100, Con = 100, Bri = 0, Hue = 0, Temp = 0, Tint = 0, Soft = 0;
    public string Preset = "原图";
    public CrossCfg Cross = new CrossCfg();
    public List<Preset> CustomPresets = new List<Preset>();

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
        SortedDictionary<int, Preset> custom = new SortedDictionary<int, Preset>();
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
                else if (sec == "presets" && k.Length > 1 && k[0] == 'p')
                {
                    int idx;
                    if (!int.TryParse(k.Substring(1), out idx) || idx < 0) continue;
                    Preset p = global::Preset.FromStorage(v);
                    if (p != null) custom[idx] = p;
                }
            }
        }
        catch { }
        foreach (KeyValuePair<int, Preset> kv in custom)
        {
            if (c.CustomPresets.Count >= MaxCustomPresets) break;
            bool duplicate = false;
            foreach (Preset old in c.CustomPresets)
                if (string.Equals(old.Name, kv.Value.Name, StringComparison.OrdinalIgnoreCase)) { duplicate = true; break; }
            if (!duplicate) c.CustomPresets.Add(kv.Value);
        }
        c.Sanitize();
        return c;
    }
    static int I(string s, int d) { int r; return int.TryParse(s, out r) ? r : d; }

    // 手改或损坏的 config.ini 不能把越界值带进 Color.FromArgb / Bitmap 尺寸。
    public void Sanitize()
    {
        Sat = Clamp(Sat, 40, 220); Con = Clamp(Con, 70, 150); Bri = Clamp(Bri, -25, 25);
        Hue = Clamp(Hue, -30, 30); Temp = Clamp(Temp, -20, 20); Tint = Clamp(Tint, -20, 20);
        Soft = Clamp(Soft, 0, 100);
        if (string.IsNullOrEmpty(Preset)) Preset = "原图";
        Cross.Style = Clamp(Cross.Style, 0, 4);
        Cross.Len = Clamp(Cross.Len, 2, 40);
        Cross.Thick = Clamp(Cross.Thick, 1, 8);
        Cross.Gap = Clamp(Cross.Gap, 0, 24);
        Cross.Alpha = Clamp(Cross.Alpha, 60, 255);
        Cross.R = Clamp(Cross.R, 0, 255);
        Cross.G = Clamp(Cross.G, 0, 255);
        Cross.B = Clamp(Cross.B, 0, 255);
        if (string.IsNullOrWhiteSpace(Cross.Match)) Cross.Match = "delta";
        for (int i = CustomPresets.Count - 1; i >= 0; i--)
        {
            Preset p = CustomPresets[i];
            if (p == null || !global::Preset.IsValidName(p.Name) || PresetCatalog.IsBuiltInName(p.Name))
                CustomPresets.RemoveAt(i);
            else p.Sanitize();
        }
        while (CustomPresets.Count > MaxCustomPresets) CustomPresets.RemoveAt(CustomPresets.Count - 1);
    }
    static int Clamp(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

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
            s.AppendLine("[presets]");
            for (int i = 0; i < CustomPresets.Count && i < MaxCustomPresets; i++)
                s.AppendLine("p" + i + "=" + CustomPresets[i].ToStorage());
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
    public const int MaxNameLength = 16;
    public string Name, Desc;
    public int Sat, Con, Bri, Hue, Temp, Tint, Soft;
    public bool BuiltIn;

    public Preset(string n, int s, int c, int b, int h, int t, int ti, int soft, bool builtIn, string desc)
    {
        Name = n; Sat = s; Con = c; Bri = b; Hue = h; Temp = t; Tint = ti; Soft = soft;
        BuiltIn = builtIn; Desc = desc ?? "";
    }

    public void Sanitize()
    {
        Sat = Math.Max(40, Math.Min(220, Sat));
        Con = Math.Max(70, Math.Min(150, Con));
        Bri = Math.Max(-25, Math.Min(25, Bri));
        Hue = Math.Max(-30, Math.Min(30, Hue));
        Temp = Math.Max(-20, Math.Min(20, Temp));
        Tint = Math.Max(-20, Math.Min(20, Tint));
        Soft = Math.Max(0, Math.Min(100, Soft));
    }

    public static bool IsValidName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength || name.Trim() != name) return false;
        foreach (char ch in name) if (char.IsControl(ch)) return false;
        return true;
    }

    // 自定义预设只保存名称与七项参数；名称用 Base64(UTF-8) 存储，允许中文和常见符号，
    // 不会破坏 config.ini 的节名/键值格式。
    public string ToStorage()
    {
        string n = Convert.ToBase64String(Encoding.UTF8.GetBytes(Name));
        return n + "\t" + Sat + "\t" + Con + "\t" + Bri + "\t" + Hue + "\t" + Temp + "\t" + Tint + "\t" + Soft;
    }

    public static Preset FromStorage(string raw)
    {
        try
        {
            string[] a = raw.Split('\t');
            if (a.Length != 8) return null;
            string n = Encoding.UTF8.GetString(Convert.FromBase64String(a[0])).Trim();
            if (!IsValidName(n)) return null;
            int[] v = new int[7];
            for (int i = 0; i < 7; i++) if (!int.TryParse(a[i + 1], out v[i])) return null;
            Preset p = new Preset(n, v[0], v[1], v[2], v[3], v[4], v[5], v[6], false, "");
            p.Sanitize();
            p.Desc = p.Describe(false);
            return p;
        }
        catch { return null; }
    }

    public string Describe(bool modified)
    {
        if (BuiltIn) return Desc + (modified ? "  ·  已修改" : "");
        string s = "自定义预设  ·  饱和 " + Sat + "%  ·  对比 " + Con + "%  ·  亮度 " + (Bri > 0 ? "+" : "") + Bri
                 + "  ·  柔和 " + Soft;
        return s + (modified ? "  ·  已修改" : "");
    }
}

// 内置预设目录：界面、配置校验与命令行（--preset-del）共用同一份名单，
// 保证「内置预设不能删除」这条规则在任何入口都一致。
static class PresetCatalog
{
    public static readonly Preset[] BuiltIns = new Preset[] {
        new Preset("原图",       100, 100, 0,  0,  0, 0, 0, true, "恒等矩阵，不做任何色彩改动"),
        new Preset("柔和",        94,  92, 4,  0,  3, 0, 0, true, "低对比、微暖、略提亮：不刺眼的柔和观感"),
        new Preset("柔和·清晰",   118,  97, 5, -3, -4, 0, 0, true, "柔和的底子 + 抬饱和 + 冷色去雾，让远处目标从灰绿场景里跳出来"),
        new Preset("柔和平衡",     125, 102, 6, -4, -5, 0, 0, true, "柔和·清晰与柔和·远距的中间档：色彩更均衡，远距目标保留一定辨识度"),
        new Preset("柔和·远距",   130, 104, 6, -5, -5, 0, 0, true, "中间调 +6 · 饱和度 130% · 冷色去雾，远距辨识更强"),
    };

    public static bool IsBuiltInName(string name)
    {
        foreach (Preset p in BuiltIns)
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static List<Preset> All(Cfg cfg)
    {
        List<Preset> list = new List<Preset>();
        list.AddRange(BuiltIns);
        if (cfg != null) list.AddRange(cfg.CustomPresets);
        return list;
    }
}

// 预设删除策略集中在这里：界面按钮与 --preset-del 走同一段逻辑。
static class PresetOps
{
    // 删除成功返回 null；否则返回给用户看的原因。
    public static string Delete(List<Preset> all, Cfg cfg, string name)
    {
        if (all == null || cfg == null) return "内部状态未就绪";
        if (string.IsNullOrEmpty(name)) return "没有指定要删除的预设";

        Preset target = null;
        for (int i = 0; i < all.Count; i++)
            if (string.Equals(all[i].Name, name, StringComparison.OrdinalIgnoreCase)) { target = all[i]; break; }
        if (target == null) return "没有找到名为「" + name + "」的预设";
        if (target.BuiltIn) return "「" + name + "」是内置预设，不能删除。";

        cfg.CustomPresets.RemoveAll(delegate(Preset x) { return string.Equals(x.Name, target.Name, StringComparison.OrdinalIgnoreCase); });
        all.Remove(target);
        return null;
    }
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
