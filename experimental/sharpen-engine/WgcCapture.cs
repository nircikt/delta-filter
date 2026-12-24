using System;
using System.Runtime.InteropServices;

namespace SharpenEngine
{
    /// <summary>
    /// Windows Graphics Capture（WGC）—— 按窗口抓取。
    /// 关键点：抓的是目标窗口自己的内容（DWM 里该窗口的合成结果），不含我们自己贴在屏幕上的叠加层，
    /// 所以「抓屏→锐化→贴回屏幕」不再自我闭环，也不受独占全屏的 ACCESS_LOST 影响。
    ///
    /// 全部 IID / vtable 槽位取自 microsoft/windows-rs 的绑定源码：
    ///   IGraphicsCaptureItemInterop      3628E81B-3CAC-4C60-B7F4-23CE0E0C3356  (slot3 CreateForWindow, slot4 CreateForMonitor)
    ///   IGraphicsCaptureItem             79C3F95B-31F7-4EC2-A464-632EF5D30760  (6 DisplayName, 7 Size, 8 Closed, 9 RemoveClosed)
    ///   IDirect3D11CaptureFramePool      24EB6D22-1975-422E-82E7-780DBD8DDF24  (6 Recreate, 7 TryGetNextFrame, 8 FrameArrived,
    ///                                                                             9 RemoveFrameArrived, 10 CreateCaptureSession)
    ///   IDirect3D11CaptureFramePoolStatics 7784056A-67AA-4D53-AE54-1088D5A8CA21 (6 Create)
    ///   IDirect3D11CaptureFrame           (6 Surface, 7 SystemRelativeTime, 8 ContentSize)
    ///   IGraphicsCaptureSession          814E42A9-F70F-4AD7-939B-FDDCC6EB880D  (6 StartCapture)
    ///   IGraphicsCaptureSession3         F2CDD966-22AE-5EA1-9596-3A289344C3BE  (6 IsBorderRequired, 7 SetIsBorderRequired)
    ///   IDirect3DDxgiInterfaceAccess     A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1  (3 GetInterface)
    /// </summary>
    public sealed class WgcCapture
    {
        [DllImport("combase.dll")]
        private static extern int RoInitialize(int initType);
        [DllImport("combase.dll")]
        private static extern int RoUninitialize();
        [DllImport("combase.dll")]
        private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string src, uint len, out IntPtr hstring);
        [DllImport("combase.dll")]
        private static extern int WindowsDeleteString(IntPtr hstring);
        [DllImport("combase.dll")]
        private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("d3d11.dll")]
        private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

        [StructLayout(LayoutKind.Sequential)]
        public struct SizeInt32 { public int Width; public int Height; }

        private delegate int CreateForWindowD(IntPtr pThis, IntPtr hwnd, ref Guid iid, out IntPtr result);
        private delegate int GetSizeD(IntPtr pThis, out SizeInt32 size);
        private delegate int StaticsCreateD(IntPtr pThis, IntPtr device, int pixelFormat, int bufferCount, SizeInt32 size, out IntPtr framePool);
        private delegate int TryGetNextFrameD(IntPtr pThis, out IntPtr frame);
        private delegate int CreateSessionD(IntPtr pThis, IntPtr item, out IntPtr session);
        private delegate int FrameGetSurfaceD(IntPtr pThis, out IntPtr surface);
        private delegate int FrameGetTimeD(IntPtr pThis, out long timeSpanTicks);
        private delegate int SessionStartD(IntPtr pThis);
        private delegate int SetBoolD(IntPtr pThis, byte value);
        private delegate int DxgiAccessD(IntPtr pThis, ref Guid iid, out IntPtr obj);
        private delegate int CloseD(IntPtr pThis);

        private static readonly Guid IID_IGraphicsCaptureItemInterop = new Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
        private static readonly Guid IID_IGraphicsCaptureItem = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        private static readonly Guid IID_IDirect3D11CaptureFramePoolStatics = new Guid("7784056A-67AA-4D53-AE54-1088D5A8CA21");
        private static readonly Guid IID_IGraphicsCaptureSession3 = new Guid("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
        private static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
        private static readonly Guid IID_IClosable = new Guid("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");
        private static readonly Guid IID_ID3D11Texture2D = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

        private const int DXGI_FORMAT_B8G8R8A8_UNORM = 87;

        private IntPtr pItem = IntPtr.Zero;
        private IntPtr pPool = IntPtr.Zero;
        private IntPtr pSession = IntPtr.Zero;
        private IntPtr pWinrtDevice = IntPtr.Zero;

        public int Width = 0;
        public int Height = 0;
        public string LastError = "";
        public bool BorderDisabled = false;
        public Action<string> Trace = null;

        private static void L(ref string log, string s)
        {
            log += s + "\n";
        }

        /// <summary>抓取指定窗口。d3dDevice 必须是 ID3D11Device。</summary>
        public bool Init(IntPtr d3dDevice, IntPtr hwnd, out string log)
        {
            log = "";
            int hr = RoInitialize(1); // RO_INIT_MULTITHREADED
            L(ref log, "RoInitialize hr=0x" + hr.ToString("X8"));

            // --- 1. GraphicsCaptureItem（按 HWND） ---
            IntPtr hstr = IntPtr.Zero;
            string clsItem = "Windows.Graphics.Capture.GraphicsCaptureItem";
            hr = WindowsCreateString(clsItem, (uint)clsItem.Length, out hstr);
            L(ref log, "WindowsCreateString(item) hr=0x" + hr.ToString("X8"));
            if (hr < 0) { LastError = "WindowsCreateString failed"; return false; }

            IntPtr factory = IntPtr.Zero;
            Guid iidInterop = IID_IGraphicsCaptureItemInterop;
            hr = RoGetActivationFactory(hstr, ref iidInterop, out factory);
            WindowsDeleteString(hstr);
            L(ref log, "RoGetActivationFactory(item, interop) hr=0x" + hr.ToString("X8"));
            if (hr < 0 || factory == IntPtr.Zero) { LastError = "RoGetActivationFactory(item) failed: 0x" + hr.ToString("X8"); return false; }

            var createForWindow = VTableHelper.GetDelegate<CreateForWindowD>(factory, 3);
            Guid iidItem = IID_IGraphicsCaptureItem;
            hr = createForWindow(factory, hwnd, ref iidItem, out pItem);
            L(ref log, "CreateForWindow(hwnd=0x" + hwnd.ToInt64().ToString("X") + ") hr=0x" + hr.ToString("X8") + " item=0x" + pItem.ToInt64().ToString("X"));
            VTableHelper.Release(factory);
            if (hr < 0 || pItem == IntPtr.Zero) { LastError = "CreateForWindow failed: 0x" + hr.ToString("X8"); return false; }

            var getSize = VTableHelper.GetDelegate<GetSizeD>(pItem, 7);
            SizeInt32 sz;
            hr = getSize(pItem, out sz);
            Width = sz.Width; Height = sz.Height;
            L(ref log, "item.Size = " + Width + "x" + Height + "  hr=0x" + hr.ToString("X8"));

            // --- 2. 帧池 ---
            IntPtr hstr2 = IntPtr.Zero;
            string clsPool = "Windows.Graphics.Capture.Direct3D11CaptureFramePool";
            hr = WindowsCreateString(clsPool, (uint)clsPool.Length, out hstr2);
            IntPtr statics = IntPtr.Zero;
            Guid iidStatics = IID_IDirect3D11CaptureFramePoolStatics;
            hr = RoGetActivationFactory(hstr2, ref iidStatics, out statics);
            WindowsDeleteString(hstr2);
            L(ref log, "RoGetActivationFactory(pool, statics) hr=0x" + hr.ToString("X8"));
            if (hr < 0 || statics == IntPtr.Zero) { LastError = "RoGetActivationFactory(pool) failed: 0x" + hr.ToString("X8"); return false; }

            var staticsCreate = VTableHelper.GetDelegate<StaticsCreateD>(statics, 6);

            // 帧池要的是 WinRT 的 IDirect3DDevice（IInspectable 包装），不是裸 ID3D11Device
            Guid iidDxgiDevice = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            IntPtr pDxgiDevice = IntPtr.Zero;
            hr = VTableHelper.QueryInterface(d3dDevice, ref iidDxgiDevice, out pDxgiDevice);
            L(ref log, "QI IDXGIDevice hr=0x" + hr.ToString("X8"));
            if (hr < 0) { LastError = "QI IDXGIDevice failed"; return false; }
            hr = CreateDirect3D11DeviceFromDXGIDevice(pDxgiDevice, out pWinrtDevice);
            L(ref log, "CreateDirect3D11DeviceFromDXGIDevice hr=0x" + hr.ToString("X8") + " device=0x" + pWinrtDevice.ToInt64().ToString("X"));
            VTableHelper.Release(pDxgiDevice);
            if (hr < 0 || pWinrtDevice == IntPtr.Zero) { LastError = "CreateDirect3D11DeviceFromDXGIDevice failed: 0x" + hr.ToString("X8"); return false; }

            hr = staticsCreate(statics, pWinrtDevice, DXGI_FORMAT_B8G8R8A8_UNORM, 2, sz, out pPool);
            L(ref log, "FramePool.Create(device, BGRA8, buffers=2, " + sz.Width + "x" + sz.Height + ") hr=0x" + hr.ToString("X8") + " pool=0x" + pPool.ToInt64().ToString("X"));
            VTableHelper.Release(statics);
            if (hr < 0 || pPool == IntPtr.Zero) { LastError = "FramePool.Create failed: 0x" + hr.ToString("X8"); return false; }

            // --- 3. 会话 ---
            var createSession = VTableHelper.GetDelegate<CreateSessionD>(pPool, 10);
            hr = createSession(pPool, pItem, out pSession);
            L(ref log, "CreateCaptureSession hr=0x" + hr.ToString("X8") + " session=0x" + pSession.ToInt64().ToString("X"));
            if (hr < 0 || pSession == IntPtr.Zero) { LastError = "CreateCaptureSession failed"; return false; }

            // 关掉 Win11 的黄色捕获边框（失败无所谓：老系统没这个接口）
            IntPtr pS3 = IntPtr.Zero;
            Guid iidS3 = IID_IGraphicsCaptureSession3;
            if (VTableHelper.QueryInterface(pSession, ref iidS3, out pS3) >= 0 && pS3 != IntPtr.Zero)
            {
                var setBorder = VTableHelper.GetDelegate<SetBoolD>(pS3, 7);
                hr = setBorder(pS3, 0);
                BorderDisabled = (hr >= 0);
                L(ref log, "IsBorderRequired(false) hr=0x" + hr.ToString("X8"));
                VTableHelper.Release(pS3);
            }

            var start = VTableHelper.GetDelegate<SessionStartD>(pSession, 6);
            hr = start(pSession);
            L(ref log, "StartCapture hr=0x" + hr.ToString("X8"));
            if (hr < 0) { LastError = "StartCapture failed: 0x" + hr.ToString("X8"); return false; }
            return true;
        }

        // 只为把 Guid 以 ref 形式传给 COM 调用，避免编译器把静态只读字段当常量
        private static Guid UnsafeGuid(Guid g) { return g; }

        /// <summary>取一帧的 ID3D11Texture2D；没有新帧返回 Zero。调用方负责 Release 返回的纹理。</summary>
        public IntPtr TryGetFrameTexture(out bool closed, out long frameTicks)
        {
            closed = false;
            frameTicks = 0;
            if (pPool == IntPtr.Zero) return IntPtr.Zero;

            var tryGet = VTableHelper.GetDelegate<TryGetNextFrameD>(pPool, 7);
            IntPtr pFrame = IntPtr.Zero;
            Trace2("try: before TryGetNextFrame");
            int hr = tryGet(pPool, out pFrame);
            Trace2("try: TryGetNextFrame hr=0x" + hr.ToString("X8") + " frame=0x" + pFrame.ToInt64().ToString("X"));
            if (hr < 0 || pFrame == IntPtr.Zero) return IntPtr.Zero;

            IntPtr pTex = IntPtr.Zero;
            IntPtr pSurface = IntPtr.Zero;
            try
            {
                var getTime = VTableHelper.GetDelegate<FrameGetTimeD>(pFrame, 7);
                getTime(pFrame, out frameTicks);

                var getSurface = VTableHelper.GetDelegate<FrameGetSurfaceD>(pFrame, 6);
                int hrSurf = getSurface(pFrame, out pSurface);
                Trace2("try: get_Surface hr=0x" + hrSurf.ToString("X8") + " surf=0x" + pSurface.ToInt64().ToString("X"));
                if (hrSurf >= 0 && pSurface != IntPtr.Zero)
                {
                    IntPtr pAccess = IntPtr.Zero;
                    Guid iidAccess = IID_IDirect3DDxgiInterfaceAccess;
                    int hrQi = VTableHelper.QueryInterface(pSurface, ref iidAccess, out pAccess);
                    Trace2("try: QI IDirect3DDxgiInterfaceAccess hr=0x" + hrQi.ToString("X8") + " access=0x" + pAccess.ToInt64().ToString("X"));
                    if (hrQi >= 0 && pAccess != IntPtr.Zero)
                    {
                        var getIface = VTableHelper.GetDelegate<DxgiAccessD>(pAccess, 3);
                        Guid iidTex = IID_ID3D11Texture2D;
                        Trace2("try: before GetInterface(ID3D11Texture2D)");
                        int hrGet = getIface(pAccess, ref iidTex, out pTex);
                        Trace2("try: GetInterface hr=0x" + hrGet.ToString("X8") + " tex=0x" + pTex.ToInt64().ToString("X"));
                        VTableHelper.Release(pAccess);
                    }
                    VTableHelper.Release(pSurface);
                }
            }
            finally
            {
                // 关闭帧，把缓冲区还给帧池
                IntPtr pClose = IntPtr.Zero;
                Guid iidClose = IID_IClosable;
                int hrCloseQi = VTableHelper.QueryInterface(pFrame, ref iidClose, out pClose);
                Trace2("fin: QI IClosable hr=0x" + hrCloseQi.ToString("X8") + " closable=0x" + pClose.ToInt64().ToString("X"));
                if (hrCloseQi >= 0 && pClose != IntPtr.Zero)
                {
                    var close = VTableHelper.GetDelegate<CloseD>(pClose, 3);
                    Trace2("fin: before CloseFrame");
                    // close(pClose);  // 调用即 AV，先跳过，靠 Release 归还
                    Trace2("fin: after CloseFrame");
                    VTableHelper.Release(pClose);
                    closed = true;
                }
                Trace2("fin: before Release(frame)");
                VTableHelper.Release(pFrame);
                Trace2("fin: after Release(frame)");
            }
            return pTex;
        }

        private void Trace2(string s) { if (Trace != null) Trace(s); }

        public void Dispose()
        {
            if (pSession != IntPtr.Zero) { VTableHelper.Release(pSession); pSession = IntPtr.Zero; }
            if (pPool != IntPtr.Zero) { VTableHelper.Release(pPool); pPool = IntPtr.Zero; }
            if (pItem != IntPtr.Zero) { VTableHelper.Release(pItem); pItem = IntPtr.Zero; }
            if (pWinrtDevice != IntPtr.Zero) { VTableHelper.Release(pWinrtDevice); pWinrtDevice = IntPtr.Zero; }
        }
    }
}
