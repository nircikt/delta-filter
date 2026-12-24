// MainForm.cs — DeltaFilter 主界面（xiaohei-ui 风格：左侧栏 + 白色内容区 + 细描边卡片 + 黑色主按钮）
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

class MainForm : Form
{
    const int W = 820, H = 690, SIDE = 188;
    const int PADX = 216, RIGHT = 792, CW = 576;

    static readonly Preset[] P = new Preset[] {
        new Preset("原图",            100, 100,  0,  0,   0,   0),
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
    static readonly string[] DESC = new string[] {
        "恒等矩阵，不做任何色彩改动",
        "低对比、微暖、略提亮：不刺眼的柔和观感",
        "柔和的底子 + 抬饱和 + 冷色去雾，让远处目标从灰绿场景里跳出来",
        "中间调 +6 · 饱和度 130% · 冷色去雾，远距辨识更强",
        "高饱和、微暖，适合画面偏灰时提鲜",
        "对比 113% · 饱和 116%，轮廓更分明",
        "暖调、略降亮度、色相偏青，电影感",
        "高饱和 + 高对比 + 偏冷，让移动目标更醒目（不修运动模糊）",
        "最激进的一档：亮度和色差拉满，容易过曝偏色，建议训练场试",
        "对比 121% · 略降色温，偏竞技的清晰感",
        "冷色观感，适合暖色偏重的画面",
        "暖色观感，适合冷色偏重的画面",
        "轻微降蓝光，夜间使用更舒服",
    };

    Cfg cfg;
    bool magOk, closing;
    bool filterApplied, filterFailed;
    int supDepth;
    string hotkeyWarn;
    CrossForm cross;
    int tab;
    int myPid;
    Icon iconLarge, trayIcon;
    Bitmap iconBitmap;
    Control[] page0, page1;

    UiButton btnFilter, btnReset, btnHide, btnQuit, btnCross, btnUseFg;
    UiToggle chkFilter, chkAuto, chkCross;
    UiSelect cbPreset, cbStyle;
    UiSlider tbSat, tbCon, tbBri, tbHue, tbTmp, tbTin, tbSoft;
    UiSlider tbLen, tbThick, tbGap, tbAlpha;
    Label vSat, vCon, vBri, vHue, vTmp, vTin, vSoft;
    Label vLen, vThick, vGap, vAlpha;
    Label lblPresetDesc, lblAuto, lblAutoSub, lblPresetCap, lblStyleCap, lblColorCap;
    Label lblMatchCap, lblMatchHint, lblCrossCaption;
    UiPreview preview;
    UiInput txtMatch;
    UiSwatch[] swatches;
    UiNav navFilter, navCross;
    UiWinButton btnMin, btnClose;
    UiBadge badge;
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    System.Windows.Forms.Timer tmr, saveTimer;
    string lastForeignExe;

    public MainForm(int startTab)
    {
        cfg = Cfg.Load();
        magOk = N.MagInitialize();
        myPid = Process.GetCurrentProcess().Id;
        cross = new CrossForm();
        cross.C = cfg.Cross;

        Text = "三角洲滤镜";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.White;
        Font = Ui.F(13f);
        ClientSize = new Size(Ui.P(W), Ui.P(H));
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        iconLarge = Ui.LoadIcon(32, false);
        trayIcon = Ui.LoadIcon(16, true);
        Icon = iconLarge;
        try { iconBitmap = iconLarge.ToBitmap(); } catch { iconBitmap = null; }

        List<Control> p0 = new List<Control>();
        List<Control> p1 = new List<Control>();

        // ---------- 侧栏导航 ----------
        navFilter = new UiNav(0);
        Place(navFilter, 16, 128, 156, 42);
        navFilter.Click += delegate { SwitchTab(0); };
        Controls.Add(navFilter);
        navCross = new UiNav(1);
        Place(navCross, 16, 178, 156, 42);
        navCross.Click += delegate { SwitchTab(1); };
        Controls.Add(navCross);

        // ---------- 窗口按钮 / 状态徽章 ----------
        btnMin = new UiWinButton(0);
        Place(btnMin, 738, 10, 32, 32);
        btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
        Controls.Add(btnMin);
        btnClose = new UiWinButton(1);
        Place(btnClose, 774, 10, 32, 32);
        btnClose.Click += delegate { Close(); };
        Controls.Add(btnClose);
        badge = new UiBadge();
        Place(badge, 688, 44, 104, 28);
        Controls.Add(badge);

        // ============================================================
        //  调色页
        // ============================================================
        // chkFilter / chkCross 只作为状态位，可见开关是页头的黑色主按钮；二者不加入控件树。
        chkFilter = new UiToggle();
        chkFilter.CheckedChanged += delegate { if (supDepth == 0) { ApplyFilter(); Save(); } };
        chkAuto = new UiToggle();
        chkAuto.CheckedChanged += delegate { if (supDepth == 0) { ApplyFilter(); Save(); } };

        btnFilter = new UiButton();
        btnFilter.Kind = UiButton.Primary;
        btnFilter.Text = "启用滤镜";
        btnFilter.Click += delegate { chkFilter.Checked = !chkFilter.Checked; };
        Place(btnFilter, PADX, 104, 156, 40);
        AddTo(p0, btnFilter);

        btnReset = new UiButton();
        btnReset.Kind = UiButton.Outline;
        btnReset.Text = "复位为原图";
        btnReset.Click += delegate { ApplyPreset(0, true); };
        Place(btnReset, 384, 104, 116, 40);
        AddTo(p0, btnReset);

        btnHide = new UiButton();
        btnHide.Kind = UiButton.Subtle;
        btnHide.Text = "隐藏到托盘";
        btnHide.Click += delegate { Hide(); };
        Place(btnHide, 606, 104, 112, 40);
        AddTo(p0, btnHide);

        btnQuit = new UiButton();
        btnQuit.Kind = UiButton.Ghost;
        btnQuit.Text = "退出";
        btnQuit.Click += delegate { Quit(); };
        Place(btnQuit, 728, 104, 64, 40);
        AddTo(p0, btnQuit);

        lblPresetCap = MakeLabel("预设", 236, 170, 200, 18, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p0, lblPresetCap);

        cbPreset = new UiSelect();
        foreach (Preset x in P) cbPreset.Items.Add(x.Name);
        cbPreset.SelectedIndexChanged += delegate { OnPreset(); };
        Place(cbPreset, 236, 194, 276, 40);
        AddTo(p0, cbPreset);

        lblAuto = MakeLabel("仅游戏前台时生效", 520, 201, 200, 24, 13f, Ui.Ink, FontStyle.Regular, ContentAlignment.MiddleRight);
        AddTo(p0, lblAuto);
        lblAutoSub = MakeLabel("切出游戏自动还原桌面原色", 490, 225, 230, 18, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleRight);
        AddTo(p0, lblAutoSub);
        Place(chkAuto, 730, 202, 42, 24);
        AddTo(p0, chkAuto);

        lblPresetDesc = MakeLabel("", 236, 260, 548, 20, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p0, lblPresetDesc);

        tbSat = Slider(p0, 0, "饱和度", 336, 40, 220, out vSat);
        tbCon = Slider(p0, 0, "对比度", 376, 70, 150, out vCon);
        tbBri = Slider(p0, 0, "亮度", 416, -25, 25, out vBri);
        tbHue = Slider(p0, 0, "色相", 456, -30, 30, out vHue);
        tbTmp = Slider(p0, 0, "色温 暖/冷", 496, -20, 20, out vTmp);
        tbTin = Slider(p0, 0, "色调 绿/品红", 536, -20, 20, out vTin);
        tbSoft = Slider(p0, 0, "柔和强度", 576, 0, 100, out vSoft);

        // ============================================================
        //  准星页
        // ============================================================
        chkCross = new UiToggle();
        chkCross.CheckedChanged += delegate { if (supDepth == 0) { ApplyCross(); Save(); } };

        btnCross = new UiButton();
        btnCross.Kind = UiButton.Primary;
        btnCross.Text = "启用准星";
        btnCross.Click += delegate { chkCross.Checked = !chkCross.Checked; };
        Place(btnCross, PADX, 104, 156, 40);
        AddTo(p1, btnCross);

        btnUseFg = new UiButton();
        btnUseFg.Kind = UiButton.Outline;
        btnUseFg.Text = "取当前前台程序";
        btnUseFg.Click += delegate
        {
            // 点击时本窗口已是前台，只能取此前轮询缓存的外来进程；Value 的 TextChanged 会自动保存。
            if (lastForeignExe != null) txtMatch.Value = lastForeignExe;
        };
        Place(btnUseFg, 384, 104, 150, 40);
        AddTo(p1, btnUseFg);

        UiButton hide2 = new UiButton();
        hide2.Kind = UiButton.Subtle; hide2.Text = "隐藏到托盘";
        hide2.Click += delegate { Hide(); };
        Place(hide2, 606, 104, 112, 40);
        AddTo(p1, hide2);
        UiButton quit2 = new UiButton();
        quit2.Kind = UiButton.Ghost; quit2.Text = "退出";
        quit2.Click += delegate { Quit(); };
        Place(quit2, 728, 104, 64, 40);
        AddTo(p1, quit2);

        lblStyleCap = MakeLabel("准星形状", 236, 170, 200, 18, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p1, lblStyleCap);
        cbStyle = new UiSelect();
        cbStyle.Items.AddRange(new string[] { "十字", "点", "圆环", "十字+点", "T 形" });
        cbStyle.SelectedIndexChanged += delegate { if (supDepth == 0) { ReadCrossUI(); ApplyCross(); Save(); } };
        Place(cbStyle, 236, 194, 300, 40);
        AddTo(p1, cbStyle);

        lblColorCap = MakeLabel("准星颜色", 574, 170, 140, 18, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p1, lblColorCap);
        Color[] palette = new Color[] { Color.FromArgb(0,255,0), Color.FromArgb(0,255,255), Color.FromArgb(255,0,255),
                                        Color.FromArgb(255,255,0), Color.FromArgb(255,64,64), Color.FromArgb(255,255,255) };
        swatches = new UiSwatch[palette.Length];
        for (int i = 0; i < palette.Length; i++)
        {
            UiSwatch sw = new UiSwatch();
            sw.Color = palette[i];
            Place(sw, 574 + i * 34, 200, 28, 28);
            Color c = palette[i];
            sw.Click += delegate
            {
                cfg.Cross.R = c.R; cfg.Cross.G = c.G; cfg.Cross.B = c.B;
                ReadCrossUI(); ApplyCross(); Save(); UpdateSwatches();
            };
            swatches[i] = sw;
            AddTo(p1, sw);
        }

        lblMatchCap = MakeLabel("目标程序（进程名包含）", 236, 282, 320, 18, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p1, lblMatchCap);
        txtMatch = new UiInput();
        txtMatch.ValueChanged += delegate { if (supDepth == 0) { ReadCrossUI(); Save(); } };
        Place(txtMatch, 236, 304, 250, 40);
        AddTo(p1, txtMatch);
        lblMatchHint = MakeLabel("仅当该进程位于前台时显示准星", 236, 352, 300, 18, 11f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p1, lblMatchHint);
        preview = new UiPreview();
        Place(preview, 668, 298, 104, 104);
        AddTo(p1, preview);

        tbLen = Slider(p1, 1, "大小", 412, 2, 40, out vLen);
        tbThick = Slider(p1, 1, "粗细", 452, 1, 8, out vThick);
        tbGap = Slider(p1, 1, "间隙", 492, 0, 24, out vGap);
        tbAlpha = Slider(p1, 1, "不透明度", 532, 60, 255, out vAlpha);

        lblCrossCaption = MakeLabel("位置跟随前台游戏窗口中心  ·  点击穿透  ·  静止时不重绘", 236, 584, 536, 20, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p1, lblCrossCaption);

        page0 = p0.ToArray();
        page1 = p1.ToArray();

        ReadCfgUI();
        tab = (startTab == 1 ? 1 : 0);
        ApplyFilter();
        ApplyCross();
        SwitchTab(tab);
        MakeTray();
        RegisterHotkeys();

        tmr = new System.Windows.Forms.Timer(); tmr.Interval = 300; tmr.Tick += delegate { OnTick(); }; tmr.Start();
        saveTimer = new System.Windows.Forms.Timer(); saveTimer.Interval = 600;
        saveTimer.Tick += delegate { saveTimer.Stop(); cfg.Save(); };

        FormClosing += OnClosing;
        Shown += delegate
        {
            if (hotkeyWarn != null) MessageBox.Show(this, hotkeyWarn, "热键注册失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
    }

    void Place(Control c, float x, float y, float w, float h)
    {
        c.Bounds = new Rectangle(Ui.P(x), Ui.P(y), Ui.P(w), Ui.P(h));
    }
    void AddTo(List<Control> page, Control c) { Controls.Add(c); page.Add(c); }
    Label MakeLabel(string text, float x, float y, float w, float h, float px, Color color, FontStyle style, ContentAlignment align)
    {
        Label l = new Label();
        l.Text = text; l.AutoSize = false; l.UseMnemonic = false;
        l.BackColor = Ui.White; l.ForeColor = color; l.Font = Ui.F(px, style);
        l.TextAlign = align; l.TabStop = false;
        l.Bounds = new Rectangle(Ui.P(x), Ui.P(y), Ui.P(w), Ui.P(h));
        return l;
    }

    UiSlider Slider(List<Control> pg, int page, string name, float y, int min, int max, out Label val)
    {
        Label l = MakeLabel(name, 236, y + 5, 100, 22, 13f, Ui.InkSoft, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(pg, l);
        UiSlider t = new UiSlider();
        t.Minimum = min; t.Maximum = max;
        Place(t, 346, y, 354, 32);
        AddTo(pg, t);
        Label v = MakeLabel("", 706, y + 5, 66, 22, 13f, Ui.Ink, FontStyle.Bold, ContentAlignment.MiddleRight);
        AddTo(pg, v);
        val = v;
        t.ValueChanged += delegate
        {
            UpdateVals();
            if (supDepth == 0)
            {
                if (page == 0) { ApplyFilter(); Save(); }
                else { ReadCrossUI(); ApplyCross(); Save(); }
            }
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

    void UpdatePresetDesc()
    {
        int i = cbPreset.SelectedIndex;
        if (lblPresetDesc != null) lblPresetDesc.Text = (i >= 0 && i < DESC.Length) ? DESC[i] : "";
    }

    void UpdateSwatches()
    {
        if (swatches == null) return;
        for (int i = 0; i < swatches.Length; i++)
        {
            Color c = swatches[i].Color;
            swatches[i].Selected = (c.R == cfg.Cross.R && c.G == cfg.Cross.G && c.B == cfg.Cross.B);
        }
    }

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
            txtMatch.Value = c.Match;
        }
        finally { Unsup(); }
        UpdateVals();
        UpdatePresetDesc();
        UpdateSwatches();
        cross.C = cfg.Cross;
        preview.Cfg = cfg.Cross;
        preview.Invalidate();
        cross.Redraw();
    }

    static int Cl(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

    void OnPreset()
    {
        if (supDepth > 0) return;
        ApplyPreset(cbPreset.SelectedIndex, false);
    }

    void ApplyPreset(int i, bool resetSoft)
    {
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
            if (resetSoft) tbSoft.Value = 0;
            if (i > 0) chkFilter.Checked = true;
        }
        finally { Unsup(); }
        UpdateVals();
        UpdatePresetDesc();
        ApplyFilter(); Save();
    }

    void ApplyFilter()
    {
        if (!magOk || chkFilter == null || chkAuto == null || tbSat == null) return;
        float[] m;
        bool active = chkFilter.Checked && (!chkAuto.Checked || Match(FgExe()));
        if (active)
            m = Mx.Build(new Mx.P
            {
                Sat = tbSat.Value, Con = tbCon.Value, Bri = tbBri.Value,
                Hue = tbHue.Value, Temp = tbTmp.Value, Tint = tbTin.Value, Soft = tbSoft.Value
            });
        else m = Mx.Identity;
        bool ok = N.MagSetFullscreenColorEffect(ref m[0]);
        filterApplied = active && ok;
        filterFailed = active && !ok;
        Sync();
    }

    void ReadCrossUI()
    {
        CrossCfg c = cfg.Cross;
        c.Style = cbStyle.SelectedIndex < 0 ? 3 : cbStyle.SelectedIndex;
        c.Len = tbLen.Value; c.Thick = tbThick.Value; c.Gap = tbGap.Value; c.Alpha = tbAlpha.Value;
        c.Match = txtMatch.Value.Trim();
        if (c.Match.Length == 0) c.Match = "delta";
        cross.C = c;
        preview.Cfg = c;
        preview.Invalidate();
    }

    void ApplyCross()
    {
        if (chkCross == null || cfg == null) return;
        cfg.Cross.On = chkCross.Checked;
        cross.C = cfg.Cross;
        cross.Redraw();
        preview.Cfg = cfg.Cross;
        preview.Invalidate();
        if (!chkCross.Checked)
        {
            if (cross.Visible) cross.Hide();
            Sync();
            return;
        }
        string exe = FgExe();
        if (Match(exe)) ShowCross();
        else if (cross.Visible) cross.Hide();
        Sync();
    }

    bool Match(string exe)
    {
        if (exe == null) return false;
        string m = cfg.Cross.Match;
        if (string.IsNullOrEmpty(m)) m = "delta";
        return exe.ToLowerInvariant().Contains(m.ToLowerInvariant());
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
        if (!FgInfo(out pid, out exe)) return null;
        if ((int)pid == myPid) return null;   // 自己的配置窗口/下拉框不算游戏，避免把滤镜套到自己身上
        lastForeignExe = exe;
        return exe;
    }

    bool FgInfo(out uint pid, out string exe)
    {
        pid = 0; exe = null;
        IntPtr h = N.GetForegroundWindow();
        if (h == IntPtr.Zero) return false;
        uint p; N.GetWindowThreadProcessId(h, out p);
        if (p == 0) return false;
        pid = p;
        try { using (Process pr = Process.GetProcessById((int)p)) { exe = pr.ProcessName + ".exe"; return true; } }
        catch { return false; }
    }

    void OnTick()
    {
        bool want = chkFilter.Checked && (!chkAuto.Checked || Match(FgExe()));
        if (want != filterApplied) ApplyFilter();
        if (!chkCross.Checked) { if (cross.Visible) { cross.Hide(); RefreshStatus(); } return; }
        string exe = FgExe();
        if (Match(exe))
        {
            bool was = cross.Visible;
            if (!was) ShowCross(); else PlaceCross();
            if (!was) RefreshStatus();
        }
        else if (cross.Visible) { cross.Hide(); RefreshStatus(); }
    }

    void MakeTray()
    {
        tray = new NotifyIcon();
        tray.Icon = trayIcon;
        tray.Visible = true;
        tray.Text = "三角洲滤镜";
        ContextMenuStrip m = new ContextMenuStrip();
        trayMenu = m;
        m.Items.Add("显示窗口", null, delegate { RestoreFromTray(); });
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
        tray.DoubleClick += delegate { RestoreFromTray(); };
        Sync();
    }

    void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void RefreshStatus()
    {
        if (chkFilter == null || btnFilter == null || badge == null) return;
        btnFilter.Text = chkFilter.Checked ? "● 滤镜已启用" : "启用滤镜";
        if (btnCross != null) btnCross.Text = chkCross.Checked ? "● 准星已启用" : "启用准星";
        if (tab == 0)
        {
            if (!chkFilter.Checked) badge.SetState("未启用", 0);
            else if (!magOk || filterFailed) badge.SetState("不可用", 0);
            else if (filterApplied) badge.SetState("已启用", 2);
            else badge.SetState("待机中", 1);
        }
        else badge.SetState(chkCross.Checked ? "已启用" : "未启用", chkCross.Checked ? 2 : 0);
        Invalidate();
    }

    void Sync()
    {
        RefreshStatus();
        if (tray == null) return;
        string t = "三角洲滤镜 — " + (chkFilter.Checked ? cbPreset.Items[Math.Max(0, cbPreset.SelectedIndex)] : "滤镜关")
                 + " / 准星" + (chkCross.Checked ? "开" : "关");
        if (t.Length > 62) t = t.Substring(0, 62);
        tray.Text = t;
    }

    void SwitchTab(int t)
    {
        tab = t == 1 ? 1 : 0;
        if (page0 != null) foreach (Control c in page0) c.Visible = tab == 0;
        if (page1 != null) foreach (Control c in page1) c.Visible = tab == 1;
        if (navFilter != null) { navFilter.Selected = tab == 0; navCross.Selected = tab == 1; }
        RefreshStatus();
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
        if (chkFilter == null || chkAuto == null || cbPreset == null || tbSat == null || tbSoft == null
            || chkCross == null || cbStyle == null || txtMatch == null) return;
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
        string mm = txtMatch.Value.Trim();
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
        }
        for (int i = 1; i <= Math.Min(P.Length, 9); i++) N.UnregisterHotKey(Handle, i);
        N.UnregisterHotKey(Handle, 100);
        N.UnregisterHotKey(Handle, 200);
        FlushSave();
        if (tmr != null) { tmr.Stop(); tmr.Dispose(); tmr = null; }
        if (saveTimer != null) { saveTimer.Dispose(); saveTimer = null; }
        float[] id = Mx.Identity;
        if (magOk) { N.MagSetFullscreenColorEffect(ref id[0]); N.MagUninitialize(); }
        if (cross != null) { cross.Hide(); cross.Dispose(); }
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        if (trayMenu != null) { trayMenu.Dispose(); trayMenu = null; }
        if (iconBitmap != null) { iconBitmap.Dispose(); iconBitmap = null; }
        if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; }
        if (iconLarge != null) { iconLarge.Dispose(); iconLarge = null; }
    }

    void Quit() { closing = true; Close(); }

    // ============================================================
    //  自绘主画布
    // ============================================================
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override CreateParams CreateParams
    {
        get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRoundedRegion();
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated) ApplyRoundedRegion();
    }
    void ApplyRoundedRegion()
    {
        try
        {
            using (GraphicsPath p = Ui.Round(0, 0, Width, Height, 16f * Ui.S))
            {
                Region old = Region;
                Region = new Region(p);
                if (old != null) old.Dispose();
            }
        }
        catch { }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y < Ui.P(96))
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
        base.OnMouseDown(e);
    }

    static void Dot(Graphics g, float cx, float cy, float r, Color c)
    {
        using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, Ui.RF(cx - r, cy - r, r * 2, r * 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float lw = Width / Ui.S, lh = Height / Ui.S;
        g.Clear(Ui.White);

        // ---- 侧栏底色（左侧圆角，右侧垂直切齐） ----
        using (GraphicsPath sp = Ui.Round(0, 0, (SIDE + 24) * Ui.S, Height, 16f * Ui.S))
        using (SolidBrush sb = new SolidBrush(Ui.Side)) g.FillPath(sb, sp);
        using (SolidBrush wb = new SolidBrush(Ui.White)) g.FillRectangle(wb, SIDE * Ui.S, 0, 25 * Ui.S, Height);
        using (Pen line = new Pen(Ui.BorderSoft, Math.Max(1f, Ui.S))) g.DrawLine(line, SIDE * Ui.S, 16f * Ui.S, SIDE * Ui.S, Height - 16f * Ui.S);

        // ---- 品牌区 ----
        if (iconBitmap != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(iconBitmap, Ui.Rf(16, 24, 32, 32));
        }
        Ui.Text(g, "三角洲滤镜", Ui.F(14.5f, FontStyle.Bold), Ui.Ink, 57, 23, 125, 22);
        Ui.Text(g, "DeltaFilter", Ui.F(10.5f), Ui.Faint, 57, 44, 120, 15);
        Ui.Text(g, "显示辅助", Ui.F(11f), Ui.Muted, 26, 100, 120, 16);

        // ---- 底部运行状态卡 ----
        float sy = lh - 146f;
        Ui.Card(g, 16, sy, 156, 88, 12, Ui.White, Ui.Border);
        Ui.Text(g, "运行状态", Ui.F(11f), Ui.Muted, 30, sy + 11, 110, 16);
        Color green = Color.FromArgb(34, 197, 94), amber = Color.FromArgb(245, 158, 11);
        string ft; Color fd = Ui.Faint, fc = Ui.Muted;
        if (!chkFilter.Checked) { ft = "滤镜 · 未启用"; }
        else if (!magOk) { ft = "滤镜 · 不可用"; }
        else if (filterApplied) { ft = "滤镜 · 运行中"; fd = green; fc = Ui.InkSoft; }
        else { ft = "滤镜 · 待机中"; fd = amber; fc = Ui.InkSoft; }
        Dot(g, 35, sy + 44, 3f, fd);
        Ui.Text(g, ft, Ui.F(12f), fc, 46, sy + 34, 118, 20);
        string ct; Color cd;
        if (chkCross.Checked) { ct = cross.Visible ? "准星 · 显示中" : "准星 · 已开启"; cd = green; }
        else { ct = "准星 · 已关闭"; cd = Ui.Faint; }
        Dot(g, 35, sy + 68, 3f, cd);
        Ui.Text(g, ct, Ui.F(12f), chkCross.Checked ? Ui.InkSoft : Ui.Muted, 46, sy + 58, 118, 20);
        Ui.Text(g, "DeltaFilter  v1.1", Ui.F(10.5f), Ui.Faint, 24, lh - 32, 150, 16);

        // ---- 页头 ----
        if (tab == 0)
        {
            Ui.Text(g, "画面调色", Ui.F(24f, FontStyle.Bold), Ui.Ink, PADX, 36, 360, 34);
            Ui.Text(g, "全屏色彩矩阵 · 实时生效 · 不注入游戏", Ui.F(12f), Ui.Muted, PADX, 72, 440, 18);
        }
        else
        {
            Ui.Text(g, "准星", Ui.F(24f, FontStyle.Bold), Ui.Ink, PADX, 36, 360, 34);
            Ui.Text(g, "分层窗口绘制 · 点击穿透 · 静止零重绘", Ui.F(12f), Ui.Muted, PADX, 72, 440, 18);
        }

        // ---- 卡片 ----
        Ui.Card(g, PADX, 158, CW, 94, 14f, Ui.White, Ui.Border);
        if (tab == 0)
        {
            Ui.Card(g, PADX, 288, CW, 340, 14f, Ui.White, Ui.Border);
            Ui.Text(g, "画面参数", Ui.F(14f, FontStyle.Bold), Ui.Ink, 236, 302, 200, 22);
            Ui.Text(g, "拖动即时生效", Ui.F(11.5f), Ui.Muted, 572, 302, 200, 22, TextFormatFlags.Right);
            Ui.Text(g, "Ctrl+Alt+0 开关滤镜  ·  Ctrl+Alt+1–9 切换预设  ·  改动自动保存", Ui.F(11.5f), Ui.Muted, PADX, 645, 560, 20);
        }
        else
        {
            Ui.Card(g, PADX, 266, CW, 362, 14f, Ui.White, Ui.Border);
            Ui.Text(g, "Ctrl+Alt+X 开关准星  ·  仅目标程序前台时显示  ·  改动自动保存", Ui.F(11.5f), Ui.Muted, PADX, 645, 570, 20);
        }

        // ---- 外描边 ----
        using (GraphicsPath p = Ui.Round(0.5f * Ui.S, 0.5f * Ui.S, Width - Ui.S, Height - Ui.S, 16f * Ui.S))
        using (Pen pen = new Pen(Color.FromArgb(218, 218, 223), Math.Max(1f, Ui.S))) g.DrawPath(pen, p);
    }
}
