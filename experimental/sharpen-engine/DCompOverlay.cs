using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SharpenEngine
{
    /// <summary>
    /// 实验：DirectComposition 视觉层叠加（不注入 / 不 hook / 不读游戏进程）。
    /// 链路：DCompositionCreateDevice → CreateTargetForHwnd → CreateVisual →
    ///       IDXGIFactory2::CreateSwapChainForComposition → visual.SetContent(swapchain) → Commit → Present
    /// 窗口必须带 WS_EX_NOREDIRECTIONBITMAP（合成 swapchain 的要求），否则什么都不显示。
    /// </summary>
    public static class DCompOverlay
    {
        [DllImport("dcomp.dll", SetLastError = true)]
        private static extern int DCompositionCreateDevice(IntPtr dxgiDevice, ref Guid iid, out IntPtr dcompositionDevice);

        [DllImport("kernel32.dll")]
        private static extern bool QueryPerformanceCounter(out long lpPerformanceCount);

        [DllImport("kernel32.dll")]
        private static extern bool QueryPerformanceFrequency(out long lpFrequency);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("ole32.dll")]
        private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        private static NativeMethods.WndProcDelegate wndProc = WndProc;

        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == 0x0084) return new IntPtr(-1); // WM_NCHITTEST → HTTRANSPARENT 点击穿透
            return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
        }

        private delegate int CreateTargetForHwndDelegate(IntPtr pThis, IntPtr hwnd, int topmost, out IntPtr ppTarget);
        private delegate int CreateVisualDelegate(IntPtr pThis, out IntPtr ppVisual);
        private delegate int SetRootDelegate(IntPtr pThis, IntPtr pRoot);
        private delegate int SetContentDelegate(IntPtr pThis, IntPtr pContent);
        private delegate int CommitDelegate(IntPtr pThis);
        private delegate int CreateRenderTargetViewDelegate(IntPtr pThis, IntPtr pResource, IntPtr pDesc, out IntPtr ppRTView);
        private delegate void ClearRenderTargetViewDelegate(IntPtr pThis, IntPtr pRenderTargetView, ref float colorRGBA);
        private delegate int CreateSurfaceDelegate(IntPtr pThis, int width, int height, uint pixelFormat, uint alphaMode, out IntPtr ppSurface);
        private delegate int BeginDrawDelegate(IntPtr pThis, IntPtr pUpdateRect, ref Guid iid, out IntPtr ppUpdateObject);
        private delegate int EndDrawDelegate(IntPtr pThis);

        [StructLayout(LayoutKind.Sequential)]
        private struct RectF { public float left; public float top; public float right; public float bottom; }

        private static void L(StringBuilder log, string s)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + s;
            log.AppendLine(line);
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "sharpen_dcomp.log"), line + "\r\n", Encoding.UTF8); } catch { }
        }

        public static void Run(int seconds)
        {
            string logPath = Path.Combine(Path.GetTempPath(), "sharpen_dcomp.log");
            try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }
            StringBuilder log = new StringBuilder();
            IntPtr hWnd = IntPtr.Zero, pDxgiDevice = IntPtr.Zero, pDComp = IntPtr.Zero, pTarget = IntPtr.Zero, pVisual = IntPtr.Zero;
            IntPtr pSwapChain = IntPtr.Zero, pBack = IntPtr.Zero, pBackRtv = IntPtr.Zero;
            SharpenEngine engine = new SharpenEngine();
            try
            {
                L(log, "dcomp test start, seconds=" + seconds);
                int hrCo = CoInitializeEx(IntPtr.Zero, 0); // COINIT_MULTITHREADED
                L(log, "CoInitializeEx(MTA) hr=0x" + hrCo.ToString("X8"));
                if (!engine.Init()) { L(log, "Init failed: " + engine.LastError); return; }
                int W = GetSystemMetrics(0), H = GetSystemMetrics(1);
                L(log, "engine init ok " + W + "x" + H);

                NativeMethods.WNDCLASSEX wc = new NativeMethods.WNDCLASSEX();
                wc.cbSize = (uint)Marshal.SizeOf(wc);
                wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc);
                wc.hInstance = NativeMethods.GetModuleHandle(null);
                wc.lpszClassName = "SharpenDCompClass";
                ushort atom = NativeMethods.RegisterClassEx(ref wc);
                L(log, "RegisterClassEx atom=" + atom);

                uint exStyle = 0x00000008u | 0x00200000u; // WS_EX_TOPMOST | WS_EX_NOREDIRECTIONBITMAP
                hWnd = NativeMethods.CreateWindowEx(exStyle, "SharpenDCompClass", "SharpenDComp", 0x80000000u,
                    0, 0, W, H, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                L(log, "CreateWindowEx hwnd=0x" + hWnd.ToInt64().ToString("X") + " isWindow=" + NativeMethods.IsWindow(hWnd));
                if (hWnd == IntPtr.Zero) return;

                if (!engine.InitGraphicResources(Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM, W, H))
                {
                    L(log, "InitGraphicResources failed: " + engine.LastError);
                    return;
                }

                Guid iidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                int hr = VTableHelper.QueryInterface(engine.pDevice, ref iidDxgiDevice, out pDxgiDevice);
                L(log, "QI IDXGIDevice hr=0x" + hr.ToString("X8"));

                Guid iidDComp = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3");
                hr = DCompositionCreateDevice(pDxgiDevice, ref iidDComp, out pDComp);
                L(log, "DCompositionCreateDevice hr=0x" + hr.ToString("X8") + " pDComp=0x" + pDComp.ToInt64().ToString("X"));
                if (hr < 0 || pDComp == IntPtr.Zero) return;

                var createTarget = VTableHelper.GetDelegate<CreateTargetForHwndDelegate>(pDComp, 6);
                hr = createTarget(pDComp, hWnd, 1, out pTarget);
                L(log, "CreateTargetForHwnd hr=0x" + hr.ToString("X8") + " pTarget=0x" + pTarget.ToInt64().ToString("X"));
                if (hr < 0) return;

                var createVisual = VTableHelper.GetDelegate<CreateVisualDelegate>(pDComp, 7);
                hr = createVisual(pDComp, out pVisual);
                L(log, "CreateVisual hr=0x" + hr.ToString("X8") + " pVisual=0x" + pVisual.ToInt64().ToString("X"));
                if (hr < 0) return;

                Guid iidFactory2 = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
                IntPtr pFactory2 = IntPtr.Zero;
                hr = VTableHelper.QueryInterface(engine.pFactory, ref iidFactory2, out pFactory2);
                L(log, "QI IDXGIFactory2 hr=0x" + hr.ToString("X8"));
                if (hr < 0) return;
                IDXGIFactory2 f2 = (IDXGIFactory2)Marshal.GetObjectForIUnknown(pFactory2);
                IntPtr pDesc = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(DXGI_SWAP_CHAIN_DESC1)));
                uint[] alphas = new uint[] { 1, 0 }; // PREMULTIPLIED, UNSPECIFIED
                int[] counts = new int[] { 2, 3 };
                bool made = false;
                for (int ai = 0; ai < alphas.Length && !made; ai++)
                for (int bi = 0; bi < counts.Length && !made; bi++)
                {
                    DXGI_SWAP_CHAIN_DESC1 d = new DXGI_SWAP_CHAIN_DESC1();
                    d.Width = (uint)W; d.Height = (uint)H;
                    d.Format = Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM;
                    d.Stereo = 0;
                    d.SampleDesc.Count = 1; d.SampleDesc.Quality = 0;
                    d.BufferUsage = Dxgi.DXGI_USAGE_RENDER_TARGET_OUTPUT;
                    d.BufferCount = (uint)counts[bi];
                    d.Scaling = 0;
                    d.SwapEffect = 3; // DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL
                    d.AlphaMode = alphas[ai];
                    d.Flags = 0;
                    Marshal.StructureToPtr(d, pDesc, false);
                    hr = f2.CreateSwapChainForComposition(engine.pDevice, pDesc, IntPtr.Zero, out pSwapChain);
                    L(log, "CreateSwapChainForComposition alpha=" + alphas[ai] + " count=" + counts[bi] + " -> 0x" + hr.ToString("X8") + " sc=0x" + pSwapChain.ToInt64().ToString("X"));
                    if (hr >= 0) made = true;
                }
                Marshal.FreeHGlobal(pDesc);
                Marshal.ReleaseComObject(f2);
                VTableHelper.Release(pFactory2);
                if (!made)
                {
                    // 合成 swapchain 走不通（同样是 0x887A0001）→ 换成 IDCompositionSurface（DComp 自带的表面）
                    RunSurfacePath(engine, W, H, hWnd, pDComp, pTarget, pVisual, log);
                    return;
                }

                var setContent = VTableHelper.GetDelegate<SetContentDelegate>(pVisual, 15);
                hr = setContent(pVisual, pSwapChain);
                L(log, "visual.SetContent hr=0x" + hr.ToString("X8"));
                var setRoot = VTableHelper.GetDelegate<SetRootDelegate>(pTarget, 3);
                hr = setRoot(pTarget, pVisual);
                L(log, "target.SetRoot hr=0x" + hr.ToString("X8"));
                var commit = VTableHelper.GetDelegate<CommitDelegate>(pDComp, 3);
                hr = commit(pDComp);
                L(log, "Commit hr=0x" + hr.ToString("X8"));

                var getBuffer = VTableHelper.GetDelegate<ComDelegates.GetBuffer>(pSwapChain, 9);
                Guid iidTex = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                hr = getBuffer(pSwapChain, 0, ref iidTex, out pBack);
                L(log, "GetBuffer hr=0x" + hr.ToString("X8") + " back=0x" + pBack.ToInt64().ToString("X"));
                if (hr < 0) return;
                var createRtv = VTableHelper.GetDelegate<CreateRenderTargetViewDelegate>(engine.pDevice, 9);
                hr = createRtv(engine.pDevice, pBack, IntPtr.Zero, out pBackRtv);
                L(log, "CreateRenderTargetView(back) hr=0x" + hr.ToString("X8"));
                var present = VTableHelper.GetDelegate<ComDelegates.Present>(pSwapChain, 8);
                var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(engine.pContext, 47);

                // 显示窗口（带 NOREDIRECTIONBITMAP，内容只能来自 DComp 视觉）
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);

                // 阶段 1：先粘纯红几帧 —— 从外部截图看到红色就证明 DirectComposition 层真的显示到了屏幕上
                if (pBackRtv != IntPtr.Zero)
                {
                    var clearRtv = VTableHelper.GetDelegate<ClearRenderTargetViewDelegate>(engine.pContext, 50);
                    float[] red = new float[] { 1f, 0f, 0f, 1f };
                    long qpf; QueryPerformanceFrequency(out qpf);
                    long startQ; QueryPerformanceCounter(out startQ);
                    int redPresents = 0;
                    while (true)
                    {
                        long n; QueryPerformanceCounter(out n);
                        if ((n - startQ) * 1000.0 / qpf >= 2500.0) break;
                        clearRtv(engine.pContext, pBackRtv, ref red[0]);
                        int pr = present(pSwapChain, 1, 0);
                        redPresents++;
                        if (pr < 0) { L(log, "red present hr=0x" + pr.ToString("X8")); break; }
                        Thread.Sleep(16);
                    }
                    L(log, "phase1 red presents=" + redPresents);
                }

                // 阶段 2：真实管线 —— 抓桌面 → 锐化 → 拷到合成交换链 → Present(0,0) 交给 DWM
                long freq; QueryPerformanceFrequency(out freq);
                double qpcToMs = 1000.0 / (double)freq;
                engine.Sharpness = 0.5f;
                List<double> ages = new List<double>();
                List<double> pipes = new List<double>();
                int frames = 0, skipped = 0, presentErrors = 0;
                long swStart; QueryPerformanceCounter(out swStart);
                double endMs = seconds * 1000.0;
                while (true)
                {
                    long now; QueryPerformanceCounter(out now);
                    if ((now - swStart) * qpcToMs >= endMs) break;

                    bool ok = engine.CaptureAndCopy();
                    if (!ok) { skipped++; Thread.Sleep(1); continue; }
                    long t1; QueryPerformanceCounter(out t1);
                    long lp = engine.LastPresentTime;
                    double ageMs = (lp > 0) ? (t1 - lp) * qpcToMs : -1;

                    engine.Render();
                    copyRes(engine.pContext, pBack, engine.pTex);
                    int pr = present(pSwapChain, 0, 0);
                    long t2; QueryPerformanceCounter(out t2);
                    double pipeMs = (t2 - t1) * qpcToMs;

                    if (pr < 0) { presentErrors++; if (presentErrors <= 3) L(log, "present hr=0x" + pr.ToString("X8")); }
                    frames++;
                    if (ageMs >= 0) ages.Add(ageMs);
                    pipes.Add(pipeMs);
                    Thread.Sleep(1);
                }
                double elapsedMs = 0; { long e; QueryPerformanceCounter(out e); elapsedMs = (e - swStart) * qpcToMs; }
                L(log, "phase2 frames=" + frames + " skipped=" + skipped + " presentErrors=" + presentErrors + " elapsedMs=" + Math.Round(elapsedMs, 1) + " fps=" + Math.Round(frames / (elapsedMs / 1000.0), 1));
                L(log, "ageMs(capture时帧已经多旧) " + Stats(ages));
                L(log, "pipeMs(捕获完成→Present返回，含渲染+拷贝) " + Stats(pipes));
            }
            catch (Exception ex)
            {
                L(log, "exception: " + ex);
            }
            finally
            {
                try
                {
                    if (pBackRtv != IntPtr.Zero) VTableHelper.Release(pBackRtv);
                    if (pBack != IntPtr.Zero) VTableHelper.Release(pBack);
                    if (pSwapChain != IntPtr.Zero) VTableHelper.Release(pSwapChain);
                    if (pVisual != IntPtr.Zero) VTableHelper.Release(pVisual);
                    if (pTarget != IntPtr.Zero) VTableHelper.Release(pTarget);
                    if (pDComp != IntPtr.Zero) VTableHelper.Release(pDComp);
                    if (pDxgiDevice != IntPtr.Zero) VTableHelper.Release(pDxgiDevice);
                    engine.Cleanup();
                    if (hWnd != IntPtr.Zero) DestroyWindow(hWnd);
                }
                catch (Exception ex2) { L(log, "cleanup exception: " + ex2.Message); }
                File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            }
        }

        /// <summary>换 IDCompositionSurface：不走 DXGI swapchain，用 DComp 自带表面当渲染目标。</summary>
        private static void RunSurfacePath(SharpenEngine engine, int W, int H, IntPtr hWnd, IntPtr pDComp, IntPtr pTarget, IntPtr pVisual, StringBuilder log)
        {
            IntPtr pSurface = IntPtr.Zero;
            try
            {
                var createSurface = VTableHelper.GetDelegate<CreateSurfaceDelegate>(pDComp, 8);
                int hr = createSurface(pDComp, W, H, Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM, 1u /*PREMULTIPLIED*/, out pSurface);
                L(log, "CreateSurface hr=0x" + hr.ToString("X8") + " surf=0x" + pSurface.ToInt64().ToString("X"));
                if (hr < 0 || pSurface == IntPtr.Zero) return;

                // 校验 pSurface 真的是 IDCompositionSurface（防止 vtable 槽位猜错）
                Guid iidSurf = new Guid("bb8a4953-2c99-4f5a-96f5-4819027fa3ac");
                IntPtr pSurfCheck = IntPtr.Zero;
                int hrq = VTableHelper.QueryInterface(pSurface, ref iidSurf, out pSurfCheck);
                L(log, "QI IDCompositionSurface -> hr=0x" + hrq.ToString("X8") + " ptr=0x" + pSurfCheck.ToInt64().ToString("X"));
                if (hrq < 0) return;

                var setContent = VTableHelper.GetDelegate<SetContentDelegate>(pVisual, 15);
                hr = setContent(pVisual, pSurface);
                L(log, "visual.SetContent(surface) hr=0x" + hr.ToString("X8"));
                var setRoot = VTableHelper.GetDelegate<SetRootDelegate>(pTarget, 3);
                hr = setRoot(pTarget, pVisual);
                L(log, "target.SetRoot hr=0x" + hr.ToString("X8"));
                var commit = VTableHelper.GetDelegate<CommitDelegate>(pDComp, 3);
                hr = commit(pDComp);
                L(log, "Commit hr=0x" + hr.ToString("X8"));

                var beginDraw = VTableHelper.GetDelegate<BeginDrawDelegate>(pSurface, 3);
                var endDraw = VTableHelper.GetDelegate<EndDrawDelegate>(pSurface, 4);
                var createRtv = VTableHelper.GetDelegate<CreateRenderTargetViewDelegate>(engine.pDevice, 9);
                var clearRtv = VTableHelper.GetDelegate<ClearRenderTargetViewDelegate>(engine.pContext, 50);
                Guid iidTex = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);

                // 诊断：先调 EndDraw/SuspendDraw 看 vtable 是否有效（正常应返回错误码而不是崩溃）
                int hrDiag1 = endDraw(pSurface);
                L(log, "diag EndDraw(before BeginDraw) hr=0x" + hrDiag1.ToString("X8"));
                var suspend = VTableHelper.GetDelegate<EndDrawDelegate>(pSurface, 5);
                int hrDiag2 = suspend(pSurface);
                L(log, "diag SuspendDraw hr=0x" + hrDiag2.ToString("X8"));

                long freq; QueryPerformanceFrequency(out freq);
                double qpcToMs = 1000.0 / (double)freq;

                // 阶段 1：红屏 2.5 秒，外部截图验证 DComp 层真的显示在屏幕上
                long start; QueryPerformanceCounter(out start);
                int redCount = 0;
                IntPtr pFullRect = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RectF)));
                RectF full = new RectF(); full.left = 0; full.top = 0; full.right = W; full.bottom = H;
                Marshal.StructureToPtr(full, pFullRect, false);
                while (true)
                {
                    long n; QueryPerformanceCounter(out n);
                    if ((n - start) * qpcToMs >= 2500.0) break;
                    IntPtr pUpdate = IntPtr.Zero;
                    L(log, "red: before BeginDraw");
                    Guid iidSurface = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec"); // IDXGISurface
                    hr = beginDraw(pSurface, pFullRect, ref iidSurface, out pUpdate);
                    L(log, "red: BeginDraw(IDXGISurface) hr=0x" + hr.ToString("X8") + " update=0x" + pUpdate.ToInt64().ToString("X"));
                    if (hr < 0) { L(log, "BeginDraw(red) hr=0x" + hr.ToString("X8")); break; }
                    IntPtr rtv = IntPtr.Zero;
                    L(log, "red: before CreateRTV");
                    hr = createRtv(engine.pDevice, pUpdate, IntPtr.Zero, out rtv);
                    L(log, "red: CreateRTV hr=0x" + hr.ToString("X8") + " rtv=0x" + rtv.ToInt64().ToString("X"));
                    float[] red = new float[] { 1f, 0f, 0f, 1f };
                    L(log, "red: before ClearRTV");
                    clearRtv(engine.pContext, rtv, ref red[0]);
                    L(log, "red: before EndDraw");
                    hr = endDraw(pSurface);
                    L(log, "red: EndDraw hr=0x" + hr.ToString("X8"));
                    L(log, "red: before Commit");
                    hr = commit(pDComp);
                    L(log, "red: Commit hr=0x" + hr.ToString("X8"));
                    if (rtv != IntPtr.Zero) VTableHelper.Release(rtv);
                    if (pUpdate != IntPtr.Zero) VTableHelper.Release(pUpdate);
                    redCount++;
                    Thread.Sleep(16);
                }
                L(log, "surface red frames=" + redCount);

                // 阶段 2：真实管线 —— 抓桌面 → 锐化渲染到 surface → EndDraw → Commit
                List<double> ages = new List<double>();
                List<double> pipes = new List<double>();
                int frames = 0, skipped = 0, drawErrors = 0;
                long swStart; QueryPerformanceCounter(out swStart);
                double endMs = 8000.0;
                while (true)
                {
                    long now; QueryPerformanceCounter(out now);
                    if ((now - swStart) * qpcToMs >= endMs) break;

                    bool ok = engine.CaptureAndCopy();
                    if (!ok) { skipped++; Thread.Sleep(1); continue; }
                    long t1; QueryPerformanceCounter(out t1);
                    long lp = engine.LastPresentTime;
                    double ageMs = (lp > 0) ? (t1 - lp) * qpcToMs : -1;

                    IntPtr pUpdate = IntPtr.Zero;
                    hr = beginDraw(pSurface, IntPtr.Zero, ref iidTex, out pUpdate);
                    if (hr < 0) { drawErrors++; if (drawErrors <= 3) L(log, "BeginDraw hr=0x" + hr.ToString("X8")); Thread.Sleep(1); continue; }
                    IntPtr rtv = IntPtr.Zero;
                    hr = createRtv(engine.pDevice, pUpdate, IntPtr.Zero, out rtv);
                    if (hr < 0) { drawErrors++; if (drawErrors <= 3) L(log, "CreateRTV(update) hr=0x" + hr.ToString("X8")); VTableHelper.Release(pUpdate); Thread.Sleep(1); continue; }
                    engine.RenderTargetOverride = rtv;
                    engine.Render();
                    engine.RenderTargetOverride = IntPtr.Zero;
                    VTableHelper.Release(rtv);
                    int hrEnd = endDraw(pSurface);
                    int hrCommit = commit(pDComp);
                    VTableHelper.Release(pUpdate);
                    long t2; QueryPerformanceCounter(out t2);
                    double pipeMs = (t2 - t1) * qpcToMs;
                    if (hrEnd < 0 || hrCommit < 0) { drawErrors++; if (drawErrors <= 3) L(log, "EndDraw hr=0x" + hrEnd.ToString("X8") + " Commit hr=0x" + hrCommit.ToString("X8")); }
                    frames++;
                    if (ageMs >= 0) ages.Add(ageMs);
                    pipes.Add(pipeMs);
                    Thread.Sleep(1);
                }
                double elapsedMs = 0; { long e; QueryPerformanceCounter(out e); elapsedMs = (e - swStart) * qpcToMs; }
                L(log, "surface phase2 frames=" + frames + " skipped=" + skipped + " errors=" + drawErrors + " elapsedMs=" + Math.Round(elapsedMs, 1) + " fps=" + Math.Round(frames / (elapsedMs / 1000.0), 1));
                L(log, "ageMs(capture时帧已经多旧) " + Stats(ages));
                L(log, "pipeMs(捕获完成→EndDraw+Commit返回) " + Stats(pipes));
            }
            catch (Exception ex) { L(log, "surface path exception: " + ex); }
            finally
            {
                if (pSurface != IntPtr.Zero) VTableHelper.Release(pSurface);
            }
        }

        private static string Stats(List<double> v)
        {
            if (v.Count == 0) return "n=0";
            List<double> s = new List<double>(v);
            s.Sort();
            double sum = 0; for (int i = 0; i < s.Count; i++) sum += s[i];
            double p50 = s[(int)((s.Count - 1) * 0.50)];
            double p95 = s[(int)((s.Count - 1) * 0.95)];
            return "n=" + s.Count + " avg=" + Math.Round(sum / s.Count, 2) + " p50=" + Math.Round(p50, 2) + " p95=" + Math.Round(p95, 2) + " max=" + Math.Round(s[s.Count - 1], 2);
        }
    }
}
