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

    readonly List<Preset> presets = new List<Preset>();
    Cfg cfg;
    bool magOk, closing;
    bool filterApplied, filterFailed;
    int supDepth;
    string hotkeyNote;
    CrossForm cross;
    int tab;
    int myPid;
    Icon iconLarge, trayIcon;
    Bitmap iconBitmap;
    Control[] page0, page1, page2;

    UiButton btnFilter, btnReset, btnHide, btnQuit, btnCross, btnUseFg, btnSavePreset, btnRestorePreset, btnDeletePreset;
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
    ToolStripMenuItem trayPresets;
    System.Windows.Forms.Timer tmr, saveTimer;
    string lastForeignExe;

    // 工具页：显卡型号伪装 / ACE 限制
    UiNav navTools;
    UiSelect cbGpu;
    UiInput txtGpuName;
    UiSelect cbGpuPreset;
    UiButton btnGpuApply, btnGpuRestore, btnGpuRefresh, btnAceLimit, btnAceRestore, btnAceRefresh;
    Label lblGpuNow, lblGpuMsg, lblAceNow, lblAceDetail, lblAceMsg, lblGpuCap, lblGpuNameCap, lblGpuPresetHint;
    List<GpuAdapter> gpus = new List<GpuAdapter>();
    bool gpuLoading, aceLimited;

    // 推荐型号：按档位给出「驱动里真实存在的显示名」，选中即填入名称框。
    // 越往下档位越低，游戏引擎按型号给的默认画质档也越低（三角洲按显卡型号设默认画质）。
    static readonly string[] GpuPresets = new string[] {
        "中端  ·  NVIDIA GeForce RTX 4060",
        "中端  ·  NVIDIA GeForce RTX 3060",
        "中端  ·  NVIDIA GeForce RTX 2060",
        "入门  ·  NVIDIA GeForce GTX 1660 SUPER",
        "入门  ·  NVIDIA GeForce GTX 1650",
        "入门  ·  NVIDIA GeForce GTX 1060 6GB",
        "入门  ·  NVIDIA GeForce GTX 1050 Ti",
        "入门  ·  NVIDIA GeForce GTX 750 Ti",
        "核显  ·  Intel(R) UHD Graphics 630",
        "核显  ·  Intel(R) Iris(R) Xe Graphics",
        "AMD  ·  AMD Radeon RX 6600",
        "AMD  ·  AMD Radeon RX 580 2048SP",
        "AMD  ·  AMD Radeon RX 560",
        "AMD  ·  AMD Radeon R9 270X",
    };

    public MainForm(int startTab)
    {
        cfg = Cfg.Load();
        presets.AddRange(PresetCatalog.BuiltIns);
        presets.AddRange(cfg.CustomPresets);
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
        navTools = new UiNav(2);
        Place(navTools, 16, 228, 156, 42);
        navTools.Click += delegate { SwitchTab(2); };
        Controls.Add(navTools);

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

        lblPresetCap = MakeLabel("预设", 236, 170, 56, 18, 11.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p0, lblPresetCap);

        cbPreset = new UiSelect();
        foreach (Preset x in presets) cbPreset.Items.Add(x.Name);
        cbPreset.SelectedIndexChanged += delegate { OnPreset(); };
        Place(cbPreset, 236, 194, 276, 40);
        AddTo(p0, cbPreset);

        btnSavePreset = new UiButton();
        btnSavePreset.Kind = UiButton.Outline;
        btnSavePreset.Text = "保存预设";
        btnSavePreset.Click += delegate { SaveAsNewPreset(); };
        Place(btnSavePreset, 524, 194, 82, 40);
        AddTo(p0, btnSavePreset);

        btnRestorePreset = new UiButton();
        btnRestorePreset.Kind = UiButton.Subtle;
        btnRestorePreset.Text = "恢复预设";
        btnRestorePreset.Click += delegate { RestoreCurrentPreset(); };
        Place(btnRestorePreset, 610, 194, 82, 40);
        AddTo(p0, btnRestorePreset);

        btnDeletePreset = new UiButton();
        btnDeletePreset.Kind = UiButton.Subtle;
        btnDeletePreset.Text = "删除预设";
        btnDeletePreset.Click += delegate { DeletePreset(); };
        Place(btnDeletePreset, 696, 194, 88, 40);
        AddTo(p0, btnDeletePreset);

        lblAuto = MakeLabel("仅游戏前台时生效", 306, 166, 160, 18, 11.5f, Ui.InkSoft, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p0, lblAuto);
        lblAutoSub = MakeLabel("切出游戏自动还原桌面原色", 528, 166, 248, 18, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleRight);
        AddTo(p0, lblAutoSub);
        Place(chkAuto, 470, 163, 42, 24);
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

        // ============================================================
        //  工具页（显卡型号 / ACE 限制）
        // ============================================================
        List<Control> p2 = new List<Control>();

        lblGpuNow = MakeLabel("正在检测显示适配器…", 236, 140, 536, 20, 11.5f, Ui.InkSoft, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p2, lblGpuNow);
        lblGpuCap = MakeLabel("显卡", 236, 162, 240, 16, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p2, lblGpuCap);
        lblGpuNameCap = MakeLabel("目标显示名称（改系统显示名，不动硬件）", 494, 162, 298, 16, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p2, lblGpuNameCap);

        cbGpu = new UiSelect();
        cbGpu.SelectedIndexChanged += delegate
        {
            if (gpuLoading) return;
            int i = cbGpu.SelectedIndex;
            if (i >= 0 && i < gpus.Count && txtGpuName != null) txtGpuName.Value = gpus[i].Name;
        };
        Place(cbGpu, 236, 182, 250, 40);
        AddTo(p2, cbGpu);

        txtGpuName = new UiInput();
        txtGpuName.MaxLength = 64;
        Place(txtGpuName, 494, 182, 298, 40);
        AddTo(p2, txtGpuName);

        cbGpuPreset = new UiSelect();
        cbGpuPreset.Items.Add("推荐型号（选一项即填入名称）");
        foreach (string s in GpuPresets) cbGpuPreset.Items.Add(s);
        cbGpuPreset.SelectedIndex = 0;
        cbGpuPreset.SelectedIndexChanged += delegate
        {
            if (gpuLoading) return;
            int i = cbGpuPreset.SelectedIndex;
            if (i <= 0 || i - 1 >= GpuPresets.Length || txtGpuName == null) return;
            string name = GpuPresets[i - 1];
            int cut = name.LastIndexOf("  ·  ");
            if (cut >= 0) name = name.Substring(cut + 5);
            txtGpuName.Value = name;
            SetMsg(lblGpuMsg, "已填入「" + name + "」，点「一键改型号」应用。", true);
        };
        Place(cbGpuPreset, 236, 232, 340, 40);
        AddTo(p2, cbGpuPreset);

        lblGpuPresetHint = MakeLabel("也可以直接在右上角输入任意型号", 584, 232, 208, 40, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleRight);
        AddTo(p2, lblGpuPresetHint);

        btnGpuApply = new UiButton();
        btnGpuApply.Kind = UiButton.Primary;
        btnGpuApply.Text = "一键改型号";
        btnGpuApply.Click += delegate { ApplyGpuName(); };
        Place(btnGpuApply, 236, 282, 140, 40);
        AddTo(p2, btnGpuApply);

        btnGpuRestore = new UiButton();
        btnGpuRestore.Kind = UiButton.Outline;
        btnGpuRestore.Text = "一键恢复";
        btnGpuRestore.Click += delegate { RestoreGpuName(); };
        Place(btnGpuRestore, 384, 282, 120, 40);
        AddTo(p2, btnGpuRestore);

        btnGpuRefresh = new UiButton();
        btnGpuRefresh.Kind = UiButton.Ghost;
        btnGpuRefresh.Text = "刷新";
        btnGpuRefresh.Click += delegate { RefreshGpuList(); SetMsg(lblGpuMsg, "已重新读取显卡信息。", true); };
        Place(btnGpuRefresh, 512, 282, 76, 40);
        AddTo(p2, btnGpuRefresh);

        lblGpuMsg = MakeLabel("首次修改前会自动备份原始值，随时可一键恢复。", 236, 330, 536, 20, 11f, Ui.Muted, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p2, lblGpuMsg);

        lblAceNow = MakeLabel("正在读取 ACE 组件…", 236, 404, 536, 20, 11.5f, Ui.InkSoft, FontStyle.Regular, ContentAlignment.MiddleLeft);
        AddTo(p2, lblAceNow);
        lblAceDetail = MakeLabel("", 236, 428, 536, 34, 10.5f, Ui.Muted, FontStyle.Regular, ContentAlignment.TopLeft);
        AddTo(p2, lblAceDetail);

        btnAceLimit = new UiButton();
        btnAceLimit.Kind = UiButton.Primary;
        btnAceLimit.Text = "限制 ACE";
        btnAceLimit.Click += delegate { LimitAce(); };
        Place(btnAceLimit, 236, 472, 140, 40);
        AddTo(p2, btnAceLimit);

        btnAceRestore = new UiButton();
        btnAceRestore.Kind = UiButton.Outline;
        btnAceRestore.Text = "恢复 ACE";
        btnAceRestore.Click += delegate { RestoreAce(); };
        Place(btnAceRestore, 384, 472, 120, 40);
        AddTo(p2, btnAceRestore);

        btnAceRefresh = new UiButton();
        btnAceRefresh.Kind = UiButton.Ghost;
        btnAceRefresh.Text = "刷新";
        btnAceRefresh.Click += delegate { RefreshAceStatus(); SetMsg(lblAceMsg, "已重新读取 ACE 组件状态。", true); };
        Place(btnAceRefresh, 512, 472, 76, 40);
        AddTo(p2, btnAceRefresh);

        lblAceMsg = MakeLabel("限制只停 ACE 的服务 / 按需驱动与常驻进程，不删文件、不卸载 ACE。", 236, 522, 536, 44, 11f, Ui.Muted, FontStyle.Regular, ContentAlignment.TopLeft);
        AddTo(p2, lblAceMsg);

        page0 = p0.ToArray();
        page1 = p1.ToArray();
        page2 = p2.ToArray();

        ReadCfgUI();
        tab = startTab == 1 ? 1 : (startTab == 2 ? 2 : 0);
        ApplyFilter();
        ApplyCross();
        SwitchTab(tab);
        MakeTray();
        RegisterHotkeys();
        RefreshGpuList();
        RefreshAceStatus();

        tmr = new System.Windows.Forms.Timer(); tmr.Interval = 300; tmr.Tick += delegate { OnTick(); }; tmr.Start();
        saveTimer = new System.Windows.Forms.Timer(); saveTimer.Interval = 600;
        saveTimer.Tick += delegate { saveTimer.Stop(); cfg.Save(); };

        FormClosing += OnClosing;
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
        UpdatePresetDesc();
    }
    static string Sg(int v) { return (v > 0 ? "+" : "") + v; }

    void UpdatePresetDesc()
    {
        int i = cbPreset.SelectedIndex;
        if (lblPresetDesc == null) return;
        if (i < 0 || i >= presets.Count || tbSat == null) { lblPresetDesc.Text = ""; return; }
        Preset p = presets[i];
        bool modified = tbSat.Value != p.Sat || tbCon.Value != p.Con || tbBri.Value != p.Bri
                     || tbHue.Value != p.Hue || tbTmp.Value != p.Temp || tbTin.Value != p.Tint || tbSoft.Value != p.Soft;
        lblPresetDesc.Text = p.Describe(modified);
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
            int idx = FindPresetIndex(cfg.Preset);
            if (idx < 0)
            {
                // 选中的预设已被删除（例如旧版里已移除的档位）：回到原图，不把旧参数冒充成原图。
                idx = 0;
                Preset d = presets[0];
                tbSat.Value = d.Sat; tbCon.Value = d.Con; tbBri.Value = d.Bri;
                tbHue.Value = d.Hue; tbTmp.Value = d.Temp; tbTin.Value = d.Tint; tbSoft.Value = d.Soft;
            }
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
        if (i < 0 || i >= presets.Count) return;
        Preset p = presets[i];
        Sup();
        try
        {
            tbSat.Value = Cl(p.Sat, 40, 220);
            tbCon.Value = Cl(p.Con, 70, 150);
            tbBri.Value = Cl(p.Bri, -25, 25);
            tbHue.Value = Cl(p.Hue, -30, 30);
            tbTmp.Value = Cl(p.Temp, -20, 20);
            tbTin.Value = Cl(p.Tint, -20, 20);
            if (resetSoft || !p.BuiltIn) tbSoft.Value = Cl(p.Soft, 0, 100);
            if (i > 0) chkFilter.Checked = true;
        }
        finally { Unsup(); }
        UpdateVals();
        UpdatePresetDesc();
        ApplyFilter(); Save();
    }

    int FindPresetIndex(string name)
    {
        if (name == null) return -1;
        for (int i = 0; i < presets.Count; i++)
            if (string.Equals(presets[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    string SuggestCustomName()
    {
        for (int n = 1; n < 1000; n++)
        {
            string name = "自定义预设 " + n;
            if (FindPresetIndex(name) < 0) return name;
        }
        return "自定义预设";
    }

    string ValidateNewPresetName(string raw, out string normalized)
    {
        normalized = (raw ?? "").Trim();
        if (normalized.Length == 0) return "请输入预设名称";
        if (normalized.Length > Preset.MaxNameLength) return "名称最多 " + Preset.MaxNameLength + " 个字符";
        if (!Preset.IsValidName(normalized)) return "名称不能包含控制字符，首尾不能有空格";
        if (FindPresetIndex(normalized) >= 0) return "已有同名预设，请换一个名称";
        return null;
    }

    void SaveAsNewPreset()
    {
        if (cfg.CustomPresets.Count >= Cfg.MaxCustomPresets)
        {
            MessageBox.Show(this, "最多保存 " + Cfg.MaxCustomPresets + " 个自定义预设。",
                "保存为新预设", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string chosen = null;
        using (PresetNameDialog dlg = new PresetNameDialog(SuggestCustomName(), delegate(string raw, out string normalized)
        {
            string error = ValidateNewPresetName(raw, out normalized);
            if (error == null) chosen = normalized;
            return error;
        }))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK || chosen == null) return;
        }
        CommitNewPreset(chosen);
    }

    void CommitNewPreset(string name)
    {
        string normalized;
        if (ValidateNewPresetName(name, out normalized) != null) return;
        name = normalized;
        Preset p = new Preset(name, tbSat.Value, tbCon.Value, tbBri.Value, tbHue.Value, tbTmp.Value, tbTin.Value, tbSoft.Value, false, "");
        p.Desc = p.Describe(false);
        cfg.CustomPresets.Add(p);
        presets.Add(p);
        ReloadPresetDropdown(p.Name);
        RefreshPresetHotkeys();
        ApplyPreset(presets.Count - 1, false);
    }

    void RestoreCurrentPreset()
    {
        int i = cbPreset.SelectedIndex;
        if (i < 0 || i >= presets.Count) return;
        Preset p = presets[i];
        Sup();
        try
        {
            tbSat.Value = Cl(p.Sat, 40, 220);
            tbCon.Value = Cl(p.Con, 70, 150);
            tbBri.Value = Cl(p.Bri, -25, 25);
            tbHue.Value = Cl(p.Hue, -30, 30);
            tbTmp.Value = Cl(p.Temp, -20, 20);
            tbTin.Value = Cl(p.Tint, -20, 20);
            tbSoft.Value = Cl(p.Soft, 0, 100);
        }
        finally { Unsup(); }
        UpdateVals();
        ApplyFilter(); Save();
    }

    // 删除自定义预设：内置预设不可删，删除后自动选中相邻项（不改当前画面参数）
    void DeletePreset()
    {
        int i = cbPreset.SelectedIndex;
        if (i < 0 || i >= presets.Count) return;
        Preset p = presets[i];
        if (p.BuiltIn)
        {
            MessageBox.Show(this, "「" + p.Name + "」是内置预设，不能删除。\n\n只能删除用「保存预设」自己创建的预设。",
                "删除预设", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this,
                "确定删除自定义预设「" + p.Name + "」吗？\n\n只删除这一个自定义预设，内置预设与其它自定义预设不受影响，当前画面参数也保持不变。",
                "删除预设", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        string reason = PresetOps.Delete(presets, cfg, p.Name);
        if (reason != null)
        {
            MessageBox.Show(this, reason, "删除预设", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        int next = Math.Min(i, presets.Count - 1);
        if (next < 0) next = 0;
        ReloadPresetDropdown(presets[next].Name);
        RefreshPresetHotkeys();
        Save();
    }

    // ---------------- 工具页：显卡型号 ----------------
    void RefreshGpuList()
    {
        if (cbGpu == null || txtGpuName == null) return;
        gpuLoading = true;
        try
        {
            string keep = null;
            int sel = cbGpu.SelectedIndex;
            if (sel >= 0 && sel < gpus.Count) keep = gpus[sel].Instance;

            gpus = GpuTool.Detect();
            cbGpu.SelectedIndex = -1;
            cbGpu.Items.Clear();
            foreach (GpuAdapter a in gpus) cbGpu.Items.Add(a.Label);

            int idx = 0;
            if (keep != null)
                for (int k = 0; k < gpus.Count; k++)
                    if (string.Equals(gpus[k].Instance, keep, StringComparison.OrdinalIgnoreCase)) { idx = k; break; }

            if (gpus.Count > 0)
            {
                cbGpu.SelectedIndex = idx;
                txtGpuName.Value = gpus[idx].Name;
                lblGpuNow.Text = "当前：" + gpus[idx].Name + (gpus[idx].Spoofed ? "  ·  已伪装（可一键恢复）" : "  ·  未修改");
            }
            else
            {
                lblGpuNow.Text = "没有检测到显示适配器";
                txtGpuName.Value = "";
            }
        }
        finally { gpuLoading = false; }
    }

    static void SetMsg(Label l, string text, bool ok)
    {
        if (l == null) return;
        l.ForeColor = ok ? Color.FromArgb(21, 128, 61) : Color.FromArgb(185, 28, 28);
        l.Text = text ?? "";
    }

    void ApplyGpuName()
    {
        int i = cbGpu.SelectedIndex;
        if (i < 0 || i >= gpus.Count) { SetMsg(lblGpuMsg, "没有选中显卡，请先点「刷新」。", false); return; }
        string name = (txtGpuName.Value ?? "").Trim();
        string err = GpuTool.ValidateName(name);
        if (err != null) { SetMsg(lblGpuMsg, err, false); return; }
        if (string.Equals(name, gpus[i].Name, StringComparison.Ordinal))
        {
            SetMsg(lblGpuMsg, "与当前型号相同，没有需要写入的改动。", false);
            return;
        }

        bool ok;
        string msg;
        if (Elev.IsAdmin()) ok = GpuTool.Apply(gpus[i].Instance, name, out msg);
        else
        {
            int code = Elev.RunSelf("--gpu-set \"" + gpus[i].Instance + "\" \"" + name + "\"");
            if (code == -2) { SetMsg(lblGpuMsg, "已取消管理员授权（UAC），未做任何改动。", false); return; }
            ok = code == 0;
            msg = ActionLog.Read().Trim();
            if (msg.Length == 0) msg = ok ? "已完成" : ("失败：退出码 " + code);
        }
        RefreshGpuList();
        if (ok) SetMsg(lblGpuMsg, "已改为 " + name + "  ·  WMI / 设备管理器立即生效，可点「一键恢复」还原", true);
        else
        {
            SetMsg(lblGpuMsg, "写入失败，请查看弹窗里的逐项结果", false);
            MessageBox.Show(this, msg, "改显卡型号失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void RestoreGpuName()
    {
        int i = cbGpu.SelectedIndex;
        if (i < 0 || i >= gpus.Count) { SetMsg(lblGpuMsg, "没有选中显卡，请先点「刷新」。", false); return; }
        bool ok;
        string msg;
        if (Elev.IsAdmin()) ok = GpuTool.Restore(gpus[i].Instance, out msg);
        else
        {
            int code = Elev.RunSelf("--gpu-restore \"" + gpus[i].Instance + "\"");
            if (code == -2) { SetMsg(lblGpuMsg, "已取消管理员授权（UAC）。", false); return; }
            ok = code == 0;
            msg = ActionLog.Read().Trim();
            if (msg.Length == 0) msg = ok ? "已恢复" : ("失败：退出码 " + code);
        }
        RefreshGpuList();
        SetMsg(lblGpuMsg, ok ? "已恢复为原始型号" : "恢复失败", ok);
        if (!ok) MessageBox.Show(this, msg, "恢复显卡型号失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // ---------------- 工具页：ACE ----------------
    void RefreshAceStatus()
    {
        if (lblAceNow == null) return;
        List<AceItem> items = AceTool.Detect();
        int svc = 0, drv = 0, disabled = 0;
        bool hasBoot = false;
        StringBuilder svcNames = new StringBuilder();
        foreach (AceItem it in items)
        {
            if (it.Driver)
            {
                drv++;
                if (it.Start <= 1) hasBoot = true;
            }
            else
            {
                svc++;
                if (svcNames.Length > 0) svcNames.Append(" · ");
                svcNames.Append(it.Name);
            }
            if (it.Start == 4) disabled++;
        }
        aceLimited = disabled > 0;
        lblAceNow.Text = "服务 " + svc + " · 驱动 " + drv + " · 已禁用 " + disabled + " · 运行中进程 " + AceTool.ProcessCount();
        lblAceDetail.Text = items.Count == 0
            ? "没有检测到 ACE 组件（未安装或已卸载）。"
            : "服务：" + svcNames.ToString() + "\r\n驱动 " + drv + " 个" + (hasBoot ? "（含 ACE-BOOT 启动型，限制时自动跳过）" : "");
        RefreshStatus();
    }

    void LimitAce()
    {
        if (MessageBox.Show(this,
                "将停止并禁用 ACE 的用户态服务与按需驱动，并结束其常驻进程。\n\n" +
                "· 改动前自动备份，可点「恢复 ACE」原样还原；\n" +
                "· 限制后进入游戏可能提示反作弊异常，ACE 下次随游戏启动会自检修复；\n" +
                "· 开机启动型驱动（ACE-BOOT）保持不动，避免影响系统启动。\n\n继续？",
                "限制 ACE", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        bool ok;
        string msg;
        if (Elev.IsAdmin()) ok = AceTool.Limit(out msg);
        else
        {
            int code = Elev.RunSelf("--ace-limit");
            if (code == -2) { SetMsg(lblAceMsg, "已取消管理员授权（UAC），未做任何改动。", false); return; }
            ok = code == 0;
            msg = ActionLog.Read().Trim();
            if (msg.Length == 0) msg = ok ? "已限制" : ("失败：退出码 " + code);
        }
        RefreshAceStatus();
        SetMsg(lblAceMsg, ok ? "ACE 已限制：服务与按需驱动已禁用、常驻进程已结束，可随时「恢复 ACE」。" : "未能完成限制，详见弹窗。", ok);
        if (!ok) MessageBox.Show(this, msg, "限制 ACE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void RestoreAce()
    {
        bool ok;
        string msg;
        if (Elev.IsAdmin()) ok = AceTool.Restore(out msg);
        else
        {
            int code = Elev.RunSelf("--ace-restore");
            if (code == -2) { SetMsg(lblAceMsg, "已取消管理员授权（UAC）。", false); return; }
            ok = code == 0;
            msg = ActionLog.Read().Trim();
            if (msg.Length == 0) msg = ok ? "已恢复" : ("失败：退出码 " + code);
        }
        RefreshAceStatus();
        SetMsg(lblAceMsg, ok ? "已恢复 ACE 组件原来的启动类型。" : "恢复未完成，详见弹窗。", ok);
        if (!ok) MessageBox.Show(this, msg, "恢复 ACE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void ReloadPresetDropdown(string selectName)
    {
        Sup();
        try
        {
            cbPreset.SelectedIndex = -1;
            cbPreset.Items.Clear();
            foreach (Preset p in presets) cbPreset.Items.Add(p.Name);
            int idx = FindPresetIndex(selectName);
            cbPreset.SelectedIndex = idx < 0 ? 0 : idx;
        }
        finally { Unsup(); }
        RebuildTrayPresets();
        UpdatePresetDesc();
    }

    void RebuildTrayPresets()
    {
        if (trayPresets == null) return;
        trayPresets.DropDownItems.Clear();
        for (int i = 0; i < presets.Count; i++)
        {
            int k = i;
            trayPresets.DropDownItems.Add(presets[i].Name, null, delegate { cbPreset.SelectedIndex = k; });
        }
    }

    void RefreshPresetHotkeys()
    {
        for (int i = 1; i <= 9; i++) N.UnregisterHotKey(Handle, i);
        int n = Math.Min(presets.Count, 9);
        for (int i = 0; i < n; i++)
            N.RegisterHotKey(Handle, i + 1, N.MOD_CONTROL | N.MOD_ALT, (uint)(0x31 + i));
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
        trayPresets = new ToolStripMenuItem("预设");
        RebuildTrayPresets();
        m.Items.Add(trayPresets);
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
        else if (tab == 1) badge.SetState(chkCross.Checked ? "已启用" : "未启用", chkCross.Checked ? 2 : 0);
        else badge.SetState(aceLimited ? "ACE 已限制" : "ACE 正常", aceLimited ? 1 : 2);
        Invalidate();
    }

    void Sync()
    {
        RefreshStatus();
        if (tray == null) return;
        string current = (cbPreset.SelectedIndex >= 0 && cbPreset.SelectedIndex < cbPreset.Items.Count)
            ? cbPreset.Items[cbPreset.SelectedIndex] : "原图";
        string t = "三角洲滤镜 — " + (chkFilter.Checked ? current : "滤镜关")
                 + " / 准星" + (chkCross.Checked ? "开" : "关");
        if (t.Length > 62) t = t.Substring(0, 62);
        tray.Text = t;
    }

    void SwitchTab(int t)
    {
        tab = (t == 1 || t == 2) ? t : 0;
        if (page0 != null) foreach (Control c in page0) c.Visible = tab == 0;
        if (page1 != null) foreach (Control c in page1) c.Visible = tab == 1;
        if (page2 != null) foreach (Control c in page2) c.Visible = tab == 2;
        if (navFilter != null) { navFilter.Selected = tab == 0; navCross.Selected = tab == 1; }
        if (navTools != null) navTools.Selected = tab == 2;
        if (tab == 2) { RefreshGpuList(); RefreshAceStatus(); }
        RefreshStatus();
    }

    void RegisterHotkeys()
    {
        List<string> fail = new List<string>();
        if (!N.RegisterHotKey(Handle, 100, N.MOD_CONTROL | N.MOD_ALT, 0x30)) fail.Add("Ctrl+Alt+0（滤镜开关）");
        int n = Math.Min(presets.Count, 9);
        for (int i = 0; i < n; i++)
        {
            uint vk = (uint)(0x31 + i);
            if (!N.RegisterHotKey(Handle, i + 1, N.MOD_CONTROL | N.MOD_ALT, vk))
                fail.Add("Ctrl+Alt+" + (i + 1) + "（" + presets[i].Name + "）");
        }
        if (!N.RegisterHotKey(Handle, 200, N.MOD_CONTROL | N.MOD_ALT, 0x58)) fail.Add("Ctrl+Alt+X（准星开关）");
        // 不再弹模态框：被占用的热键只在页脚用一行琥珀色文字提示，托盘菜单照常可用。
        hotkeyNote = fail.Count == 0 ? null : "热键被占用：" + string.Join(" · ", fail.ToArray()) + "（可用托盘菜单操作）";
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == N.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == 100) chkFilter.Checked = !chkFilter.Checked;
            else if (id == 200) chkCross.Checked = !chkCross.Checked;
            else if (id >= 1 && id <= Math.Min(presets.Count, 9)) cbPreset.SelectedIndex = id - 1;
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
        cfg.Preset = (cbPreset.SelectedIndex >= 0 && cbPreset.SelectedIndex < presets.Count) ? presets[cbPreset.SelectedIndex].Name : "原图";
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
        for (int i = 1; i <= 9; i++) N.UnregisterHotKey(Handle, i);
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
        Ui.Text(g, "DeltaFilter  v1.4", Ui.F(10.5f), Ui.Faint, 24, lh - 32, 150, 16);

        // ---- 页头 ----
        if (tab == 0)
        {
            Ui.Text(g, "画面调色", Ui.F(24f, FontStyle.Bold), Ui.Ink, PADX, 36, 360, 34);
            Ui.Text(g, "全屏色彩矩阵 · 实时生效 · 不注入游戏", Ui.F(12f), Ui.Muted, PADX, 72, 440, 18);
        }
        else if (tab == 1)
        {
            Ui.Text(g, "准星", Ui.F(24f, FontStyle.Bold), Ui.Ink, PADX, 36, 360, 34);
            Ui.Text(g, "分层窗口绘制 · 点击穿透 · 静止零重绘", Ui.F(12f), Ui.Muted, PADX, 72, 440, 18);
        }
        else
        {
            Ui.Text(g, "工具", Ui.F(24f, FontStyle.Bold), Ui.Ink, PADX, 36, 360, 34);
            Ui.Text(g, "显卡型号伪装 · ACE 限制 · 一键应用与恢复", Ui.F(12f), Ui.Muted, PADX, 72, 470, 18);
        }

        // ---- 卡片 ----
        string hint = tab == 0 ? "Ctrl+Alt+0 开关滤镜  ·  Ctrl+Alt+1–9 切换预设  ·  改动自动保存"
                    : (tab == 1 ? "Ctrl+Alt+X 开关准星  ·  仅目标程序前台时显示  ·  改动自动保存"
                              : "所有改动自动备份，可随时一键恢复  ·  需要管理员权限时程序会请求 UAC");
        if (hotkeyNote != null) hint = hotkeyNote;
        Color hintColor = hotkeyNote != null ? Color.FromArgb(180, 83, 9) : Ui.Muted;

        if (tab == 0)
        {
            Ui.Card(g, PADX, 158, CW, 94, 14f, Ui.White, Ui.Border);
            Ui.Card(g, PADX, 288, CW, 340, 14f, Ui.White, Ui.Border);
            Ui.Text(g, "画面参数", Ui.F(14f, FontStyle.Bold), Ui.Ink, 236, 302, 200, 22);
            Ui.Text(g, "拖动即时生效", Ui.F(11.5f), Ui.Muted, 572, 302, 200, 22, TextFormatFlags.Right);
            Ui.Text(g, hint, Ui.F(11.5f), hintColor, PADX, 645, 570, 20);
        }
        else if (tab == 1)
        {
            Ui.Card(g, PADX, 158, CW, 94, 14f, Ui.White, Ui.Border);
            Ui.Card(g, PADX, 266, CW, 362, 14f, Ui.White, Ui.Border);
            Ui.Text(g, hint, Ui.F(11.5f), hintColor, PADX, 645, 570, 20);
        }
        else
        {
            Ui.Card(g, PADX, 104, CW, 248, 14f, Ui.White, Ui.Border);
            Ui.Text(g, "显卡型号", Ui.F(14f, FontStyle.Bold), Ui.Ink, 236, 116, 200, 22);
            Ui.Text(g, "只改系统显示名 · 不动硬件 · 可一键恢复", Ui.F(11.5f), Ui.Muted, 420, 116, 372, 22, TextFormatFlags.Right);

            Ui.Card(g, PADX, 366, CW, 252, 14f, Ui.White, Ui.Border);
            Ui.Text(g, "三角洲 ACE 限制", Ui.F(14f, FontStyle.Bold), Ui.Ink, 236, 378, 220, 22);
            Ui.Text(g, "服务 / 按需驱动 / 常驻进程", Ui.F(11.5f), Ui.Muted, 552, 378, 240, 22, TextFormatFlags.Right);
            Ui.Text(g, "限制后进游戏可能提示反作弊异常，点「恢复 ACE」即可还原；ACE 下次启动游戏时会自检并修复。",
                Ui.F(10.5f), Ui.Faint, 236, 588, 536, 18);
            Ui.Text(g, hint, Ui.F(11.5f), hintColor, PADX, 645, 576, 20);
        }

        // ---- 外描边 ----
        using (GraphicsPath p = Ui.Round(0.5f * Ui.S, 0.5f * Ui.S, Width - Ui.S, Height - Ui.S, 16f * Ui.S))
        using (Pen pen = new Pen(Color.FromArgb(218, 218, 223), Math.Max(1f, Ui.S))) g.DrawPath(pen, p);
    }
}

// 轻量命名对话框：只使用 WinForms 与现有自绘控件，不引入任何第三方组件。
class PresetNameDialog : Form
{
    public delegate string NameValidator(string raw, out string normalized);
    UiInput input;
    Label error;
    NameValidator validator;

    static Label MakeLabel(string text, int x, int y, int w, int h, float px, Color color, FontStyle style)
    {
        Label l = new Label();
        l.Text = text; l.AutoSize = false; l.UseMnemonic = false;
        l.BackColor = Ui.White; l.ForeColor = color; l.Font = Ui.F(px, style);
        l.Bounds = new Rectangle(Ui.P(x), Ui.P(y), Ui.P(w), Ui.P(h));
        l.TextAlign = ContentAlignment.MiddleLeft;
        return l;
    }

    public PresetNameDialog(string initialName, NameValidator validate)
    {
        validator = validate;
        Text = "保存为新预设";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        ShowInTaskbar = false; ShowIcon = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Ui.White;
        Font = Ui.F(12f);
        ClientSize = new Size(Ui.P(430), Ui.P(208));

        Controls.Add(MakeLabel("保存为新预设", 24, 16, 382, 28, 15f, Ui.Ink, FontStyle.Bold));
        Controls.Add(MakeLabel("把当前 7 项画面参数保存为新预设，之后可从列表直接调用。", 24, 46, 382, 22, 11.5f, Ui.Muted, FontStyle.Regular));

        input = new UiInput();
        input.MaxLength = Preset.MaxNameLength;
        input.Value = initialName;
        input.Bounds = new Rectangle(Ui.P(24), Ui.P(80), Ui.P(382), Ui.P(40));
        Controls.Add(input);

        error = MakeLabel("", 24, 124, 382, 20, 11.5f, Color.FromArgb(185, 28, 28), FontStyle.Regular);
        Controls.Add(error);

        UiButton cancel = new UiButton();
        cancel.Kind = UiButton.Outline;
        cancel.Text = "取消";
        cancel.Bounds = new Rectangle(Ui.P(210), Ui.P(158), Ui.P(88), Ui.P(36));
        cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancel);

        UiButton save = new UiButton();
        save.Kind = UiButton.Primary;
        save.Text = "保存预设";
        save.Bounds = new Rectangle(Ui.P(306), Ui.P(158), Ui.P(100), Ui.P(36));
        save.Click += delegate { Accept(); };
        Controls.Add(save);

        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Accept(); }
        };
        Shown += delegate { input.FocusInput(); };
    }

    void Accept()
    {
        string normalized;
        string msg = validator(input.Value, out normalized);
        if (msg != null)
        {
            error.Text = msg;
            input.FocusInput();
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }
}
