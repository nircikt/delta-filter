using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SharpenEngine
{
    public class Program
    {
        private static NativeMethods.WndProcDelegate wndProc = WndProc;

        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == 0x0084) return new IntPtr(-1);   // WM_NCHITTEST -> HTTRANSPARENT：鼠标点击穿透
            if (msg == 0x0021) return new IntPtr(3);    // WM_MOUSEACTIVATE -> MA_NOACTIVATE：永不抢激活
            return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
        }

        public static void Main(string[] args)
        {
            bool isSelfTest = false;
            bool isDcomp = false;
            bool isWgc = false;
            string wgcTitle = null;
            int wgcSecs = 20;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--selftest") isSelfTest = true;
                if (args[i] == "--dcomp") isDcomp = true;
                if (args[i] == "--wgc") { isWgc = true; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) { wgcTitle = args[i + 1]; i++; } }
                if (args[i] == "--secs" && i + 1 < args.Length) { int.TryParse(args[i + 1], out wgcSecs); i++; }
            }

            if (isSelfTest)
            {
                RunSelfTest();
            }
            else if (isDcomp)
            {
                DCompOverlay.Run(10);
            }
            else if (isWgc)
            {
                RunWgc(wgcSecs, wgcTitle);
            }
            else
            {
                RunOverlay();
            }
        }

        private static void RunSelfTest()
        {
            var engine = new SharpenEngine();
            var sw = Stopwatch.StartNew();

            if (!engine.Init())
            {
                WriteResult("FAIL: D3D11/DXGI init failed.\n" + engine.LastError);
                return;
            }
            long initMs = sw.ElapsedMilliseconds;

            int width = GetSystemMetrics(0);
            int height = GetSystemMetrics(1);

            if (!engine.InitGraphicResources(Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM, width, height))
            {
                WriteResult("FAIL: Graphic resources init failed.\n" + engine.LastError);
                engine.Cleanup();
                return;
            }

            // Capture the first available frame.
            sw.Restart();
            bool captured = false;
            for (int i = 0; i < 10; i++)
            {
                if (engine.CaptureAndCopy()) { captured = true; break; }
                Thread.Sleep(100);
            }
            long captureMs = sw.ElapsedMilliseconds;

            if (!captured)
            {
                WriteResult("FAIL: Could not capture frame (exclusive fullscreen or protected content).\n" + engine.LastError);
                engine.Cleanup();
                return;
            }

            sw.Restart();
            engine.Render();
            long renderMs = sw.ElapsedMilliseconds;

            byte[] data;
            bool readOk = engine.ReadBack(out data);
            if (!readOk)
            {
                WriteResult("FAIL: Readback failed.");
                engine.Cleanup();
                return;
            }

            // Measure steady-state loop.
            sw.Restart();
            int frames = 10;
            for (int i = 0; i < frames; i++)
            {
                engine.CaptureAndCopy();
                engine.Render();
                engine.ReadBack(out data);
            }
            long totalLoopMs = sw.ElapsedMilliseconds;

            long nonBlackPixels = 0;
            for (int i = 0; i < data.Length; i += 4)
            {
                if (data[i] > 10 || data[i + 1] > 10 || data[i + 2] > 10) nonBlackPixels++;
            }

            string result = "PASS\n";
            result += "Screen: " + width + "x" + height + "\n";
            result += "Init (incl. shader compile): " + initMs + " ms\n";
            result += "1 Frame Capture: " + captureMs + " ms\n";
            result += "1 Frame Render: " + renderMs + " ms\n";
            result += "Loop (" + frames + " frames): " + totalLoopMs + " ms (" + (totalLoopMs / (double)frames) + " ms/frame)\n";
            result += "Non-black pixels: " + nonBlackPixels + " / " + (width * height) + "\n";
            result += "Readback bytes: " + data.Length + "\n";

            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "sharpen_selftest_raw.bin"), data);
            WriteResult(result);
            engine.Cleanup();
        }

        private static void RunOverlay()
        {
            string logPath = Path.Combine(Path.GetTempPath(), "sharpen_overlay.log");
            File.WriteAllText(logPath, "overlay start\n");
            var engine = new SharpenEngine();

            if (!engine.Init())
            {
                File.AppendAllText(logPath, "Engine init failed: " + engine.LastError + "\n");
                Console.WriteLine("Engine init failed: " + engine.LastError);
                return;
            }
            int width = GetSystemMetrics(0);
            int height = GetSystemMetrics(1);
            File.AppendAllText(logPath, "init ok " + width + "x" + height + "\n");

            File.AppendAllText(logPath, "before register class\n");
            NativeMethods.WNDCLASSEX wc = new NativeMethods.WNDCLASSEX();
            File.AppendAllText(logPath, "wc created\n");
            wc.cbSize = (uint)Marshal.SizeOf(wc);
            File.AppendAllText(logPath, "size=" + wc.cbSize + "\n");
            wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc);
            File.AppendAllText(logPath, "wndproc ptr ok\n");
            wc.hInstance = NativeMethods.GetModuleHandle(null);
            File.AppendAllText(logPath, "hinstance=" + wc.hInstance.ToInt64() + "\n");
            wc.lpszClassName = "SharpenOverlayClass";
            File.AppendAllText(logPath, "before RegisterClassEx\n");
            NativeMethods.RegisterClassEx(ref wc);
            File.AppendAllText(logPath, "after register class\n");

            IntPtr hWnd = NativeMethods.CreateWindowEx(
                NativeMethods.WS_EX_TOPMOST,
                "SharpenOverlayClass", "SharpenOverlay", 0x80000000 | 0x10000000,
                0, 0, width, height, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            File.AppendAllText(logPath, "after create window hwnd=" + hWnd.ToInt64() + " isWindow=" + NativeMethods.IsWindow(hWnd) + "\n");
            NativeMethods.RECT cr;
            if (NativeMethods.GetClientRect(hWnd, out cr))
            {
                File.AppendAllText(logPath, "client=" + cr.Left + "," + cr.Top + "," + cr.Right + "," + cr.Bottom + "\n");
            }

            if (hWnd == IntPtr.Zero)
            {
                File.AppendAllText(logPath, "CreateWindowEx failed\n");
                Console.WriteLine("CreateWindowEx failed.");
                engine.Cleanup();
                return;
            }
            File.AppendAllText(logPath, "window ok\n");

            // 可选：把自己排除在抓屏之外（SHARPEN_EXCLUDE=1）。注意排除后 Desktop Duplication 抓到的这块会变黑，
            // 画面就没了，所以默认关闭；自捕获反馈问题见 README。
            if (Environment.GetEnvironmentVariable("SHARPEN_EXCLUDE") == "1")
            {
                bool excluded = NativeMethods.SetWindowDisplayAffinity(hWnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
                File.AppendAllText(logPath, "SetWindowDisplayAffinity(EXCLUDEFROMCAPTURE)=" + excluded + "\r\n");
            }

            NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);

            if (!engine.InitGraphicResources(Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM, width, height))
            {
                File.AppendAllText(logPath, "Graphic resources init failed: " + engine.LastError + "\n");
                Console.WriteLine("Graphic resources init failed: " + engine.LastError);
                engine.Cleanup();
                return;
            }
            File.AppendAllText(logPath, "graphics ok\n");

            if (!engine.CreateSwapChainLegacy(hWnd))
            {
                File.AppendAllText(logPath, "Swapchain creation failed: " + engine.LastError + "\n");
                Console.WriteLine("Swapchain creation failed: " + engine.LastError);
                engine.Cleanup();
                return;
            }
            File.AppendAllText(logPath, "swapchain ok\n");

            var present = VTableHelper.GetDelegate<ComDelegates.Present>(engine.pSwapChain, 8);
            var getBuffer = VTableHelper.GetDelegate<ComDelegates.GetBuffer>(engine.pSwapChain, 9);
            long qpcFreq = 0;
            QueryPerformanceFrequency(out qpcFreq);
            double qpcToMs = 1000.0 / (double)qpcFreq;
            long overlayStart; QueryPerformanceCounter(out overlayStart);
            List<double> ages = new List<double>();
            double ageBias = double.NaN;
            List<double> pipes = new List<double>();
            int frames = 0, skipped = 0, presentErrors = 0;

            IntPtr pBackBuffer = IntPtr.Zero;
            Guid guidTexture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            getBuffer(engine.pSwapChain, 0, ref guidTexture2D, out pBackBuffer);

            var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(engine.pContext, 47);

            // 红屏探针（SHARPEN_REDPROBE=1）：证明叠加层真的显示在屏幕上。
            // 注意：红屏会被自己抓回去 → 之后一直红（正是自捕获反馈的证据），所以默认关闭。
            if (Environment.GetEnvironmentVariable("SHARPEN_REDPROBE") == "1")
            {
                var createRtv = VTableHelper.GetDelegate<ComDelegates.CreateRenderTargetView>(engine.pDevice, 9);
                var clearRtv = VTableHelper.GetDelegate<ComDelegates.ClearRenderTargetView>(engine.pContext, 50);
                IntPtr pBackRtv = IntPtr.Zero;
                createRtv(engine.pDevice, pBackBuffer, IntPtr.Zero, out pBackRtv);
                if (pBackRtv != IntPtr.Zero)
                {
                    float[] red = new float[] { 1f, 0f, 0f, 1f };
                    long redStart; QueryPerformanceCounter(out redStart);
                    int redPresents = 0;
                    while (true)
                    {
                        long n; QueryPerformanceCounter(out n);
                        if ((n - redStart) * qpcToMs >= 2000.0) break;
                        clearRtv(engine.pContext, pBackRtv, ref red[0]);
                        present(engine.pSwapChain, 0, (uint)(engine.Tearing ? 2 : 0));
                        redPresents++;
                        Thread.Sleep(16);
                    }
                    File.AppendAllText(logPath, "red probe presents=" + redPresents + "\r\n");
                }
            }

            File.AppendAllText(logPath, "loop start\n");
            Console.WriteLine("Overlay running on " + width + "x" + height + ". Press Ctrl+C to exit.");

            while (true)
            {
                if (engine.CaptureAndCopy())
                {
                    long t1; QueryPerformanceCounter(out t1);
                    long lp = engine.LastPresentTime;
                    double ageMs = (lp > 0) ? (t1 - lp) * qpcToMs : -1;
                    engine.Render();
                    copyRes(engine.pContext, pBackBuffer, engine.pTex);
                    int pr = present(engine.pSwapChain, 0, (uint)(engine.Tearing ? 2 : 0));
                    long t2; QueryPerformanceCounter(out t2);
                    if (pr < 0) presentErrors++;
                    frames++;
                    if (ageMs >= 0) ages.Add(ageMs);
                    pipes.Add((t2 - t1) * qpcToMs);
                    if ((frames % 120) == 0)
                    {
                        long now; QueryPerformanceCounter(out now);
                        double secs = (now - overlayStart) * qpcToMs / 1000.0;
                        File.WriteAllText(logPath, "loop frames=" + frames
                            + " fps=" + Math.Round(frames / secs, 1)
                            + " skipped=" + skipped
                            + " presentErrors=" + presentErrors + "\r\n"
                            + "ageMs(n Capture->now) " + Stats(ages) + "\r\n"
                            + "pipeMs(capture->present) " + Stats(pipes) + "\r\n");
                    }
                    {
                        long now2; QueryPerformanceCounter(out now2);
                        if ((now2 - overlayStart) * qpcToMs >= 90000.0)
                        {
                            File.AppendAllText(logPath, "auto-exit after 90s\r\n");
                            break;
                        }
                    }
                    Thread.Sleep(1);
                }
                else
                {
                    skipped++;
                    Thread.Sleep(1);
                }
            }
        }

        /// <summary>
        /// WGC 模式：抓「指定窗口」而不是整屏 —— 抓的是该窗口自己的内容，
        /// 不含我们贴在屏幕上的叠加层，所以没有自我闭环，也不受独占全屏限制。
        /// </summary>
        private static void RunWgc(int seconds, string titleFilter)
        {
            string logPath = Path.Combine(Path.GetTempPath(), "sharpen_wgc.log");
            File.WriteAllText(logPath, "wgc start\r\n");
            Action<string> Lg = delegate(string s) { try { File.AppendAllText(logPath, s + "\r\n"); } catch { } };

            IntPtr target = (titleFilter != null && titleFilter.Length > 0) ? FindWindowByTitle(titleFilter) : GetForegroundWindow();
            StringBuilder title = new StringBuilder(512);
            if (target != IntPtr.Zero) GetWindowText(target, title, 512);
            Lg("target=0x" + target.ToInt64().ToString("X") + " title=\"" + title.ToString() + "\"");
            if (target == IntPtr.Zero) { Lg("no foreground window"); return; }

            var engine = new SharpenEngine();
            if (!engine.Init()) { Lg("engine init failed: " + engine.LastError); return; }
            int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);

            NativeMethods.WNDCLASSEX wc = new NativeMethods.WNDCLASSEX();
            wc.cbSize = (uint)Marshal.SizeOf(wc);
            wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc);
            wc.hInstance = NativeMethods.GetModuleHandle(null);
            wc.lpszClassName = "SharpenWgcClass";
            NativeMethods.RegisterClassEx(ref wc);
            // 关键：TOPMOST + TRANSPARENT（鼠标穿透）+ NOACTIVATE（不抢焦点）+ TOOLWINDOW（不进 Alt-Tab）
            uint exStyle = NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
            IntPtr hWnd = NativeMethods.CreateWindowEx(exStyle, "SharpenWgcClass", "SharpenWGC",
                0x80000000, 0, 0, sw, sh, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (hWnd == IntPtr.Zero) { Lg("CreateWindowEx failed"); return; }
            NativeMethods.ShowWindow(hWnd, 4); // SW_SHOWNOACTIVATE，不抢焦点

            if (!engine.InitGraphicResources(Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM, sw, sh)) { Lg("graphics failed: " + engine.LastError); return; }
            if (!engine.CreateSwapChainLegacy(hWnd)) { Lg("swapchain failed: " + engine.LastError); return; }

            string amtEnv = Environment.GetEnvironmentVariable("SHARPEN_AMOUNT");
            float amt;
            if (amtEnv != null && float.TryParse(amtEnv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out amt)) engine.Sharpness = amt;
            Lg("sharpness=" + engine.Sharpness);
            if (Environment.GetEnvironmentVariable("SHARPEN_TRACE") == "1") engine.Trace = delegate(string s) { Lg("  [render] " + s); };
            WgcCapture wgc = new WgcCapture();
            if (Environment.GetEnvironmentVariable("SHARPEN_TRACE") == "1") wgc.Trace = delegate(string s) { Lg("  " + s); };
            string wlog;
            if (!wgc.Init(engine.pDevice, target, out wlog)) { Lg(wlog); Lg("WGC init failed: " + wgc.LastError); return; }
            Lg(wlog);
            Lg("capture size=" + wgc.Width + "x" + wgc.Height + " borderDisabled=" + wgc.BorderDisabled + " screen=" + sw + "x" + sh);

            var present = VTableHelper.GetDelegate<ComDelegates.Present>(engine.pSwapChain, 8);
            var getBuffer = VTableHelper.GetDelegate<ComDelegates.GetBuffer>(engine.pSwapChain, 9);
            IntPtr pBackBuffer = IntPtr.Zero;
            Guid iidTex = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            int hrBuf = getBuffer(engine.pSwapChain, 0, ref iidTex, out pBackBuffer);
            Lg("GetBuffer hr=0x" + hrBuf.ToString("X8") + " back=0x" + pBackBuffer.ToInt64().ToString("X"));
            var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(engine.pContext, 47);

            long freq; QueryPerformanceFrequency(out freq);
            double t2ms = 1000.0 / (double)freq;
            List<double> ages = new List<double>();
            double ageBias = double.NaN;
            int calibN = 0;
            int frames = 0, presents = 0, errs = 0;
            double sumProc = 0;
            bool dumpedRaw = false, dumpedOut = false;
            long start; QueryPerformanceCounter(out start);
            double limitMs = seconds * 1000.0;
            // 默认 Present(1) 跟显示器刷新节流，不再无限速空转刷屏；SHARPEN_SYNC=0 可关掉对比
            uint syncInterval = 1;
            if (Environment.GetEnvironmentVariable("SHARPEN_SYNC") == "0") syncInterval = 0;
            // 游戏不在前台就不抓不画（省 GPU，也避免盖住别的窗口）；SHARPEN_FGGATE=0 关闭
            bool fgGate = Environment.GetEnvironmentVariable("SHARPEN_FGGATE") != "0";
            long pausedMs = 0, pauseStart = 0;
            while (true)
            {
                long now; QueryPerformanceCounter(out now);
                if (limitMs > 0 && (now - start) * t2ms >= limitMs) break;   // --secs 0 = 一直跑到被结束

                if (fgGate)
                {
                    IntPtr fg = GetForegroundWindow();
                    IntPtr fgRoot = fg != IntPtr.Zero ? NativeMethods.GetAncestor(fg, 2) : IntPtr.Zero;
                    if (fg != target && fgRoot != target)
                    {
                        if (pauseStart == 0) { pauseStart = now; NativeMethods.ShowWindow(hWnd, 0); }   // SW_HIDE：别把空的叠加窗留在别人窗口上
                        Thread.Sleep(40);
                        continue;
                    }
                    if (pauseStart != 0) { pausedMs += (long)((now - pauseStart) * t2ms); pauseStart = 0; NativeMethods.ShowWindow(hWnd, 4); }   // SW_SHOWNOACTIVATE
                }

                bool closed;
                long frameTicks;
                IntPtr tex = wgc.TryGetFrameTexture(out closed, out frameTicks);
                if (tex == IntPtr.Zero) { Thread.Sleep(1); continue; }

                long tA; QueryPerformanceCounter(out tA);
                if (frameTicks > 0)
                {
                    double d = (tA - frameTicks) * t2ms;
                    // SystemRelativeTime 与 QPC 同源但起点有固定偏移，用首帧校准掉
                    // 用前 200 帧的最小 d 当基准：单帧做基准会被排队延迟干扰，导致后续出现负延迟
                    if (calibN < 200) { calibN++; if (double.IsNaN(ageBias) || d < ageBias) ageBias = d; }
                    else ages.Add(d - ageBias);
                }
                if (frames < 3) Lg("loop: before bind");
                if (!engine.BindFrameTexture(tex, wgc.Width, wgc.Height))
                {
                    Lg("  帧纹理建 SRV 失败（" + engine.LastError + "），回退整帧拷贝");
                    engine.CopyFromTexture(tex, wgc.Width, wgc.Height);
                }
                else if (frames == 0)
                {
                    Lg("  零拷贝路径: " + engine.FrameFormat);
                }
                if (frames < 3) Lg("loop: after bind");
                VTableHelper.Release(tex);
                frames++;

                if (!dumpedRaw)
                {
                    byte[] raw;
                IntPtr rawSrc = engine.pWgcTex != IntPtr.Zero ? engine.pWgcTex : (engine.pSrcFrameTex != IntPtr.Zero ? engine.pSrcFrameTex : engine.pTex);
                if (engine.ReadBackTexture(rawSrc, engine.SourceWidth > 0 ? engine.SourceWidth : engine.Width, engine.SourceHeight > 0 ? engine.SourceHeight : engine.Height, out raw))
                    {
                        dumpedRaw = true;
                        Lg("raw capture gradient=" + Gradient(raw, engine.SourceWidth, engine.SourceHeight) + " (窗口原始帧)");
                        string dumpDir = Environment.GetEnvironmentVariable("SHARPEN_DUMPDIR");
                        if (!string.IsNullOrEmpty(dumpDir)) { try { SavePng(raw, engine.SourceWidth, engine.SourceHeight, Path.Combine(dumpDir, "raw.png")); } catch (Exception ex) { Lg("dump raw failed: " + ex.Message); } }
                    }
                }

                bool useOut = engine.pRTVOut != IntPtr.Zero && Environment.GetEnvironmentVariable("SHARPEN_OUTTEX") != "0";
                if (useOut) engine.RenderTargetOverride = engine.pRTVOut;
                engine.Render();
                engine.RenderTargetOverride = IntPtr.Zero;
                if (frames < 3) Lg("loop: after Render");

                if (!dumpedOut)
                {
                    byte[] outp;
                    if (engine.ReadBackTexture(useOut ? engine.pTexOut : engine.pTex, out outp))
                    {
                        dumpedOut = true;
                        Lg("sharpened gradient=" + Gradient(outp, engine.Width, engine.Height) + " (锐化输出)");
                        string dumpDir2 = Environment.GetEnvironmentVariable("SHARPEN_DUMPDIR");
                        if (!string.IsNullOrEmpty(dumpDir2)) { try { SavePng(outp, engine.Width, engine.Height, Path.Combine(dumpDir2, "out.png")); } catch (Exception ex) { Lg("dump out failed: " + ex.Message); } }
                    }
                }

                copyRes(engine.pContext, pBackBuffer, useOut ? engine.pTexOut : engine.pTex);
                int pr = present(engine.pSwapChain, syncInterval, 0);
                if (frames < 3) Lg("loop: present hr=0x" + pr.ToString("X8"));
                if (pr < 0) errs++; else presents++;

                long tB; QueryPerformanceCounter(out tB);
                sumProc += (tB - tA) * t2ms;
            }
            double el = 0; { long e; QueryPerformanceCounter(out e); el = (e - start) * t2ms; }
            if (pauseStart != 0) { long eQ; QueryPerformanceCounter(out eQ); pausedMs += (long)((eQ - pauseStart) * t2ms); pauseStart = 0; }
            double activeMs = Math.Max(1.0, el - pausedMs);
            Lg("wgc frames=" + frames + " presents=" + presents + " presentErrors=" + errs
                + " elapsedMs=" + Math.Round(el, 1)
                + " pausedMs=" + Math.Round((double)pausedMs, 0)
                + " syncInterval=" + syncInterval
                + " captureFps=" + Math.Round(frames / (activeMs / 1000.0), 1)
                + " avgProcMs=" + Math.Round(frames > 0 ? sumProc / frames : 0, 2));
            Lg("captureAgeMs(校准后: 帧产生 -> 我们拿到) " + Stats(ages));

            wgc.Dispose();
            engine.Cleanup();
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeMethods.RECT lpRect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        /// <summary>按标题子串找窗口（不区分大小写），找不到返回 Zero。</summary>
        private static IntPtr FindWindowByTitle(string filter)
        {
            IntPtr found = IntPtr.Zero;
            string needle = filter.ToLowerInvariant();
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!IsWindowVisible(h)) return true;
                int len = GetWindowTextLength(h);
                if (len <= 0) return true;
                StringBuilder sb = new StringBuilder(len + 2);
                GetWindowText(h, sb, sb.Capacity);
                string title = sb.ToString();
                if (title.ToLowerInvariant().Contains(needle))
                {
                    // 跳过我们自己的叠加窗
                    StringBuilder cls = new StringBuilder(256);
                    GetClassName(h, cls, cls.Capacity);
                    if (cls.ToString().StartsWith("Sharpen")) return true;
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
        /// <summary>粗粒度边缘能量：中心区域的水平/垂直一阶差分均值，用于比较「原始帧」和「锐化帧」。</summary>
        /// <summary>BGRA 字节 → PNG（调试用，行间距按 data.Length/h 反推）。</summary>
        private static void SavePng(byte[] bgra, int w, int h, string path)
        {
            int stride = bgra.Length / h;
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                var rect = new System.Drawing.Rectangle(0, 0, w, h);
                var bd = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                for (int y = 0; y < h; y++) Marshal.Copy(bgra, y * stride, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                bmp.UnlockBits(bd);
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        private static double Gradient(byte[] bgra, int w, int h)
        {
            if (bgra == null || w == 0 || h == 0) return -1;
            int stride = w * 4;
            int x0 = w / 4, x1 = w - w / 4, y0 = h / 4, y1 = h - h / 4;
            double sum = 0; int n = 0;
            for (int y = y0; y < y1; y++)
            {
                int row = y * stride;
                for (int x = x0; x < x1; x++)
                {
                    int i = row + x * 4;
                    int c = bgra[i];
                    int r = bgra[i + 4];
                    int d = bgra[i + stride];
                    sum += Math.Abs(c - r) + Math.Abs(c - d);
                    n++;
                }
            }
            return n == 0 ? -1 : Math.Round(sum / n, 3);
        }

        private static string Stats(List<double> v)
        {
            if (v.Count == 0) return "n=0";
            List<double> s = new List<double>(v);
            s.Sort();
            double sum = 0; for (int i = 0; i < s.Count; i++) sum += s[i];
            double p50 = s[(int)((s.Count - 1) * 0.50)];
            double p95 = s[(int)((s.Count - 1) * 0.95)];
            return "n=" + s.Count + " avg=" + Math.Round(sum / s.Count, 2) + " p50=" + Math.Round(p50, 2)
                + " p95=" + Math.Round(p95, 2) + " max=" + Math.Round(s[s.Count - 1], 2);
        }

        private static void WriteResult(string text)
        {
            string path = Path.Combine(Path.GetTempPath(), "sharpen_selftest.txt");
            File.WriteAllText(path, text);
            Console.WriteLine(text);
            Console.WriteLine("Wrote to: " + path);
        }

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("kernel32.dll")]
        public static extern bool QueryPerformanceCounter(out long lpPerformanceCount);

        [DllImport("kernel32.dll")]
        public static extern bool QueryPerformanceFrequency(out long lpFrequency);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    }
}
