using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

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
                new Preset("柔和", 94, 92, 4, 0, 3, 0, 0, true, ""),
                new Preset("柔和·清晰", 118, 97, 5, -3, -4, 0, 0, true, ""),
                new Preset("柔和平衡", 125, 102, 6, -4, -5, 0, 0, true, ""),
                new Preset("柔和·远距", 130, 104, 6, -5, -5, 0, 0, true, ""),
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
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                Ui.S = g.DpiX / 96f;
                if (Ui.S < 1f) Ui.S = 1f;
                if (Ui.S > 3f) Ui.S = 3f;
            }
            // 小屏 / 高缩放时按工作区收敛，保证 820×690 的窗口和预设下拉完整落在屏幕内。
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            float fit = Math.Min((wa.Width - 32f) / 820f, (wa.Height - 32f) / 690f);
            if (fit > 0f && Ui.S > fit) Ui.S = Math.Max(0.75f, fit);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(startTab));
        }
        return 0;
    }
}
