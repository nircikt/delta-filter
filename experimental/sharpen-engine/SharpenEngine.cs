using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpenEngine
{
    /// <summary>
    /// DXGI Desktop Duplication + D3D11 CAS sharpening engine.
    /// Works without injection, DLL hooking, or process memory access.
    /// Pure P/Invoke + COM interop; no third-party libraries.
    /// </summary>
    public class SharpenEngine
    {
        private const string ShaderSource = @"
Texture2D InputTexture : register(t0);
SamplerState InputSampler : register(s0);
cbuffer Constants : register(b0)
{
    float2 TexelSize;
    float Sharpness;
    float Padding;
};

struct VS_OUTPUT
{
    float4 Pos : SV_POSITION;
    float2 Tex : TEXCOORD0;
};

VS_OUTPUT VS(uint id : SV_VertexID)
{
    VS_OUTPUT output;
    output.Tex = float2((id << 1) & 2, id & 2);
    output.Pos = float4(output.Tex * float2(2, -2) + float2(-1, 1), 0, 1);
    return output;
}

float4 PS(VS_OUTPUT input) : SV_Target
{
    float2 uv = input.Tex;
    float3 a = InputTexture.Sample(InputSampler, uv + float2(-TexelSize.x, -TexelSize.y)).rgb;
    float3 b = InputTexture.Sample(InputSampler, uv + float2(0, -TexelSize.y)).rgb;
    float3 c = InputTexture.Sample(InputSampler, uv + float2(TexelSize.x, -TexelSize.y)).rgb;
    float3 d = InputTexture.Sample(InputSampler, uv + float2(-TexelSize.x, 0)).rgb;
    float3 e = InputTexture.Sample(InputSampler, uv).rgb;
    float3 f = InputTexture.Sample(InputSampler, uv + float2(TexelSize.x, 0)).rgb;
    float3 g = InputTexture.Sample(InputSampler, uv + float2(-TexelSize.x, TexelSize.y)).rgb;
    float3 h = InputTexture.Sample(InputSampler, uv + float2(0, TexelSize.y)).rgb;
    float3 i = InputTexture.Sample(InputSampler, uv + float2(TexelSize.x, TexelSize.y)).rgb;

    float3 mn = min(min(min(a,b),min(c,d)),min(min(f,g),min(h,i)));
    float3 mx = max(max(max(a,b),max(c,d)),max(max(f,g),max(h,i)));
    float3 rcpMx = 1.0 / max(mx, 1e-5);
    float3 amp = saturate(min(mn, 1.0 - mx) * rcpMx);
    float peak = -3.0 * Sharpness + 8.0;
    float w = -1.0 / (peak * 8.0);

    float3 outColor = e;
    outColor += (a + c + g + i) * w;
    outColor += (b + d + f + h) * (w * 2.0);
    outColor *= 1.0 / (1.0 + 12.0 * w);

    return float4(saturate(outColor), 1.0);
}
";

        [StructLayout(LayoutKind.Sequential)]
        public struct ShaderParams
        {
            public float TexelX;
            public float TexelY;
            public float Sharpness;
            public float Padding;
        }

        public IntPtr pDevice = IntPtr.Zero;
        public IntPtr pContext = IntPtr.Zero;
        public IntPtr pFactory = IntPtr.Zero;
        public IntPtr pAdapter = IntPtr.Zero;
        public IntPtr pOutput = IntPtr.Zero;
        public IntPtr pDuplication = IntPtr.Zero;
        public IntPtr pSwapChain = IntPtr.Zero;
        public IntPtr pVS = IntPtr.Zero;
        public IntPtr pPS = IntPtr.Zero;
        public IntPtr pSS = IntPtr.Zero;
        public IntPtr pSamplerState = IntPtr.Zero;
        public Action<string> Trace = null;
        private int traceCount = 0;
        public int SourceWidth = 0;
        public int SourceHeight = 0;
        public IntPtr pWgcTex = IntPtr.Zero;
        public IntPtr pWgcSRV = IntPtr.Zero;
        public IntPtr pSrcFrameTex = IntPtr.Zero;
        public string FrameFormat = "";
        public bool UseSourceTex = false;
        public IntPtr pCB = IntPtr.Zero;
        public IntPtr pSRV = IntPtr.Zero;
        public IntPtr pRTV = IntPtr.Zero;
        public IntPtr pTex = IntPtr.Zero;
        public IntPtr pTexOut = IntPtr.Zero;
        public IntPtr pRTVOut = IntPtr.Zero;
        public IntPtr pBackBuffer = IntPtr.Zero;
        public int Width = 1920;
        public int Height = 1080;
        public bool Tearing = false;
        public float Sharpness = 0.5f;
        public long LastPresentTime = 0;
        public IntPtr RenderTargetOverride = IntPtr.Zero;

        public string LastError = "";

        public bool Init()
        {
            LastError = "";
            try
            {
                PInvokes.SetProcessDPIAware();
                PInvokes.SetThreadExecutionState(0x80000000 | 0x00000002 | 0x00000001);
                // 不再切换线程桌面：窗口和 swapchain 必须留在当前输入桌面，切桌面可能导致 DXGI 拒绝

                Guid guidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                int hr = PInvokes.CreateDXGIFactory1(ref guidFactory1, out pFactory);
                if (hr < 0) { LastError = "CreateDXGIFactory1 failed: 0x" + hr.ToString("X8"); return false; }

                uint[] featureLevels = new uint[] {
                    D3D11.D3D_FEATURE_LEVEL_11_0,
                    D3D11.D3D_FEATURE_LEVEL_10_1,
                    D3D11.D3D_FEATURE_LEVEL_10_0
                };
                var enumAdapters = VTableHelper.GetDelegate<ComDelegates.EnumAdapters1>(pFactory, 12);

                int lastErr = 0;
                for (uint ai = 0; ai < 8; ai++)
                {
                    IntPtr pAdapterTry = IntPtr.Zero;
                    hr = enumAdapters(pFactory, ai, out pAdapterTry);
                    if (hr == unchecked((int)0x887A0002)) break;
                    if (hr < 0) break;

                    uint fl;
                    IntPtr pDeviceTry = IntPtr.Zero;
                    IntPtr pContextTry = IntPtr.Zero;
                    hr = PInvokes.D3D11CreateDevice(pAdapterTry, PInvokes.D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero,
                        D3D11.D3D11_CREATE_DEVICE_BGRA_SUPPORT, featureLevels, (uint)featureLevels.Length, D3D11.D3D11_SDK_VERSION,
                        out pDeviceTry, out fl, out pContextTry);
                    if (hr < 0)
                    {
                        VTableHelper.Release(pAdapterTry);
                        continue;
                    }

                    var enumOutputs = VTableHelper.GetDelegate<ComDelegates.EnumOutputs>(pAdapterTry, 7);
                    for (uint oi = 0; oi < 8; oi++)
                    {
                        IntPtr pOutputTry = IntPtr.Zero;
                        hr = enumOutputs(pAdapterTry, oi, out pOutputTry);
                        if (hr == unchecked((int)0x887A0002)) break;
                        if (hr < 0) break;

                        // Prefer IDXGIOutput5::DuplicateOutput1 (Windows 10+).
                        Guid guidOut5 = new Guid("80a07424-ab52-42eb-833c-0c42fd282d98");
                        IntPtr pOut5 = IntPtr.Zero;
                        hr = VTableHelper.QueryInterface(pOutputTry, ref guidOut5, out pOut5);
                        if (hr >= 0)
                        {
                            object obj5 = Marshal.GetObjectForIUnknown(pOut5);
                            IDXGIOutput5 out5 = (IDXGIOutput5)obj5;
                            IntPtr pFormat = Marshal.AllocHGlobal(4);
                            Marshal.WriteInt32(pFormat, 87); // DXGI_FORMAT_B8G8R8A8_UNORM
                            IntPtr pDup1 = IntPtr.Zero;
                            int dup1Hr = out5.DuplicateOutput1(pDeviceTry, 0, 1, pFormat, out pDup1);
                            Marshal.FreeHGlobal(pFormat);
                            Marshal.ReleaseComObject(out5);
                            VTableHelper.Release(pOut5);

                            if (dup1Hr >= 0)
                            {
                                pAdapter = pAdapterTry;
                                pDevice = pDeviceTry;
                                pContext = pContextTry;
                                pOutput = pOutputTry;
                                pDuplication = pDup1;
                                return true;
                            }
                            lastErr = dup1Hr;
                        }

                        // Fall back to IDXGIOutput1::DuplicateOutput.
                        Guid guidOut1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
                        IntPtr pOut1 = IntPtr.Zero;
                        hr = VTableHelper.QueryInterface(pOutputTry, ref guidOut1, out pOut1);
                        if (hr >= 0)
                        {
                            object obj = Marshal.GetObjectForIUnknown(pOut1);
                            IDXGIOutput1 out1 = (IDXGIOutput1)obj;
                            IntPtr pDup = IntPtr.Zero;
                            int dupHr = out1.DuplicateOutput(pDeviceTry, out pDup);
                            Marshal.ReleaseComObject(out1);
                            VTableHelper.Release(pOut1);

                            if (dupHr >= 0)
                            {
                                pAdapter = pAdapterTry;
                                pDevice = pDeviceTry;
                                pContext = pContextTry;
                                pOutput = pOutputTry;
                                pDuplication = pDup;
                                return true;
                            }
                            lastErr = dupHr;
                        }
                        else
                        {
                            lastErr = hr;
                        }
                        VTableHelper.Release(pOutputTry);
                    }
                    VTableHelper.Release(pAdapterTry);
                    VTableHelper.Release(pDeviceTry);
                    VTableHelper.Release(pContextTry);
                }

                LastError = "All adapter/output pairs failed, last error: 0x" + lastErr.ToString("X8");
                return false;
            }
            catch (Exception ex)
            {
                LastError = "Init exception: " + ex.Message;
                return false;
            }
        }

        public bool InitGraphicResources(uint format, int w, int h)
        {
            try
            {
                Width = w;
                Height = h;

                byte[] shaderBytes = Encoding.UTF8.GetBytes(ShaderSource);
                IntPtr pCode = IntPtr.Zero;
                IntPtr pError = IntPtr.Zero;
                int hr = PInvokes.D3DCompile(shaderBytes, (IntPtr)shaderBytes.Length, null, IntPtr.Zero, IntPtr.Zero,
                    "VS", "vs_5_0", 0, 0, out pCode, out pError);
                if (hr < 0 || pCode == IntPtr.Zero)
                {
                    if (pError != IntPtr.Zero) Marshal.Release(pError);
                    LastError = "VS compile failed";
                    return false;
                }

                IntPtr blobPtr = GetBlobPointer(pCode);
                IntPtr blobSize = GetBlobSize(pCode);
                var createVS = VTableHelper.GetDelegate<ComDelegates.CreateVertexShader>(pDevice, 12);
                hr = createVS(pDevice, blobPtr, blobSize, IntPtr.Zero, out pVS);
                Marshal.Release(pCode);
                if (hr < 0) { LastError = "CreateVertexShader failed: 0x" + hr.ToString("X8"); return false; }

                hr = PInvokes.D3DCompile(shaderBytes, (IntPtr)shaderBytes.Length, null, IntPtr.Zero, IntPtr.Zero,
                    "PS", "ps_5_0", 0, 0, out pCode, out pError);
                if (hr < 0 || pCode == IntPtr.Zero)
                {
                    if (pError != IntPtr.Zero) Marshal.Release(pError);
                    LastError = "PS compile failed";
                    return false;
                }

                IntPtr blobPtrPS = GetBlobPointer(pCode);
                IntPtr blobSizePS = GetBlobSize(pCode);
                var createPS = VTableHelper.GetDelegate<ComDelegates.CreatePixelShader>(pDevice, 15);
                hr = createPS(pDevice, blobPtrPS, blobSizePS, IntPtr.Zero, out pPS);
                Marshal.Release(pCode);
                if (hr < 0) { LastError = "CreatePixelShader failed: 0x" + hr.ToString("X8"); return false; }

                D3D11_SAMPLER_DESC ssDesc = new D3D11_SAMPLER_DESC();
                ssDesc.Filter = D3D11.D3D11_FILTER_MIN_MAG_MIP_LINEAR;
                ssDesc.AddressU = D3D11.D3D11_TEXTURE_ADDRESS_CLAMP;
                ssDesc.AddressV = D3D11.D3D11_TEXTURE_ADDRESS_CLAMP;
                ssDesc.AddressW = D3D11.D3D11_TEXTURE_ADDRESS_CLAMP;
                ssDesc.MinLOD = -3.402823466e+38f;
                ssDesc.MaxLOD = 3.402823466e+38f;
                var createSampler = VTableHelper.GetDelegate<ComDelegates.CreateSamplerState>(pDevice, 23);
                hr = createSampler(pDevice, ref ssDesc, out pSamplerState);
                if (hr < 0) { LastError = "CreateSamplerState failed: 0x" + hr.ToString("X8"); return false; }

                ComDelegates.D3D11_BUFFER_DESC cbDesc = new ComDelegates.D3D11_BUFFER_DESC();
                cbDesc.ByteWidth = 16;
                cbDesc.Usage = D3D11.D3D11_USAGE_DYNAMIC;
                cbDesc.BindFlags = D3D11.D3D11_BIND_CONSTANT_BUFFER;
                cbDesc.CPUAccessFlags = D3D11.D3D11_CPU_ACCESS_WRITE;
                var createBuffer = VTableHelper.GetDelegate<ComDelegates.CreateBuffer>(pDevice, 3);
                hr = createBuffer(pDevice, ref cbDesc, IntPtr.Zero, out pCB);
                if (hr < 0) { LastError = "CreateBuffer failed: 0x" + hr.ToString("X8"); return false; }

                D3D11_TEXTURE2D_DESC texDesc = new D3D11_TEXTURE2D_DESC();
                texDesc.Width = (uint)Width;
                texDesc.Height = (uint)Height;
                texDesc.MipLevels = 1;
                texDesc.ArraySize = 1;
                texDesc.Format = format;
                texDesc.SampleDesc.Count = 1;
                texDesc.Usage = D3D11.D3D11_USAGE_DEFAULT;
                texDesc.BindFlags = D3D11.D3D11_BIND_SHADER_RESOURCE | D3D11.D3D11_BIND_RENDER_TARGET;
                var createTexture = VTableHelper.GetDelegate<ComDelegates.CreateTexture2D>(pDevice, 5);
                hr = createTexture(pDevice, ref texDesc, IntPtr.Zero, out pTex);
                if (hr < 0) { LastError = "CreateTexture2D failed: 0x" + hr.ToString("X8"); return false; }

                var createSRV = VTableHelper.GetDelegate<ComDelegates.CreateShaderResourceView>(pDevice, 7);
                hr = createSRV(pDevice, pTex, IntPtr.Zero, out pSRV);
                if (hr < 0) { LastError = "CreateShaderResourceView failed: 0x" + hr.ToString("X8"); return false; }

                var createRTV = VTableHelper.GetDelegate<ComDelegates.CreateRenderTargetView>(pDevice, 9);
                hr = createRTV(pDevice, pTex, IntPtr.Zero, out pRTV);
                if (hr < 0) { LastError = "CreateRenderTargetView failed: 0x" + hr.ToString("X8"); return false; }

                // 独立的输出纹理：避免 SRV 与 RTV 是同一张纹理（就地读写 → 某些驱动返回黑）
                IntPtr pTexOutTmp = IntPtr.Zero;
                hr = createTexture(pDevice, ref texDesc, IntPtr.Zero, out pTexOutTmp);
                if (hr < 0) { LastError = "CreateTexture2D(out) failed: 0x" + hr.ToString("X8"); return false; }
                pTexOut = pTexOutTmp;
                hr = createRTV(pDevice, pTexOut, IntPtr.Zero, out pRTVOut);
                if (hr < 0) { LastError = "CreateRenderTargetView(out) failed: 0x" + hr.ToString("X8"); return false; }

                return true;
            }
            catch (Exception ex)
            {
                LastError = "InitGraphicResources exception: " + ex.Message;
                return false;
            }
        }

        public bool CreateSwapChain(IntPtr hWnd)
        {
            try
            {
                Guid guidFactory2 = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
                IntPtr pFactory2 = IntPtr.Zero;
                int hr = VTableHelper.QueryInterface(pFactory, ref guidFactory2, out pFactory2);
                if (hr < 0) { LastError = "QI IDXGIFactory2 failed: 0x" + hr.ToString("X8"); return false; }

                Guid guidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                IntPtr pDxgiDevice = IntPtr.Zero;
                hr = VTableHelper.QueryInterface(pDevice, ref guidDxgiDevice, out pDxgiDevice);
                if (hr < 0) { VTableHelper.Release(pFactory2); LastError = "QI IDXGIDevice failed: 0x" + hr.ToString("X8"); return false; }

                object objF2 = Marshal.GetObjectForIUnknown(pFactory2);
                IDXGIFactory2 f2 = (IDXGIFactory2)objF2;

                IntPtr pDesc = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(DXGI_SWAP_CHAIN_DESC1)));
                IntPtr pFs = Marshal.AllocHGlobal(20);
                for (int i = 0; i < 20; i++) Marshal.WriteByte(pFs, i, 0);
                Marshal.WriteInt32(pFs, 16, 1); // Windowed = TRUE

                // 参数扫描：flags(无/撕裂) × alpha(UNSPECIFIED/IGNORE) × fullscreenDesc(空/窗口) × restrict(空/输出)
                uint[] flagArr = new uint[] { 0, Dxgi.DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING };
                uint[] alphaArr = new uint[] { 0, 2 };
                bool ok = false;
                StringBuilder log = new StringBuilder();
                for (int fi = 0; fi < flagArr.Length && !ok; fi++)
                for (int ai = 0; ai < alphaArr.Length && !ok; ai++)
                for (int uf = 0; uf < 2 && !ok; uf++)
                for (int ur = 0; ur < 2 && !ok; ur++)
                {
                    DXGI_SWAP_CHAIN_DESC1 d = new DXGI_SWAP_CHAIN_DESC1();
                    d.Width = 0; d.Height = 0;
                    d.Format = Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM;
                    d.Stereo = 0;
                    d.SampleDesc.Count = 1; d.SampleDesc.Quality = 0;
                    d.BufferUsage = Dxgi.DXGI_USAGE_RENDER_TARGET_OUTPUT;
                    d.BufferCount = 2;
                    d.Scaling = 0;
                    d.SwapEffect = Dxgi.DXGI_SWAP_EFFECT_FLIP_DISCARD;
                    d.AlphaMode = alphaArr[ai];
                    d.Flags = flagArr[fi];
                    Marshal.StructureToPtr(d, pDesc, false);
                    IntPtr fsPtr = uf == 1 ? pFs : IntPtr.Zero;
                    IntPtr restrict = ur == 1 ? pOutput : IntPtr.Zero;
                    hr = f2.CreateSwapChainForHwnd(pDevice, hWnd, pDesc, fsPtr, restrict, out pSwapChain);
                    log.AppendLine(string.Format("flags=0x{0:X} alpha={1} fs={2} restrict={3} -> 0x{4:X8}", d.Flags, d.AlphaMode, uf, ur, hr));
                    if (hr >= 0) { ok = true; Tearing = d.Flags != 0; }
                }
                if (!ok) LastError = log.ToString();
                Marshal.FreeHGlobal(pFs);
                Marshal.ReleaseComObject(f2);
                VTableHelper.Release(pDxgiDevice);
                VTableHelper.Release(pFactory2);
                Marshal.FreeHGlobal(pDesc);
                if (!ok) return false;
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "sharpen_swapchain.log"), log.ToString());
                return true;
            }
            catch (Exception ex)
            {
                LastError = "CreateSwapChain exception: " + ex.Message;
                return false;
            }
        }

        // 备用：IDXGIFactory::CreateSwapChain（旧式 blt 模型）。用同一个 pDevice/pContext，
        // 所以 DuplicateOutput 绑定的设备不用换，也不需要跨设备共享纹理。
        public bool CreateSwapChainLegacy(IntPtr hWnd)
        {
            try
            {
                var createSC = VTableHelper.GetDelegate<ComDelegates.CreateSwapChain>(pFactory, 10);
                DXGI_SWAP_CHAIN_DESC sd = new DXGI_SWAP_CHAIN_DESC();
                sd.BufferDesc.Width = (uint)Width;
                sd.BufferDesc.Height = (uint)Height;
                sd.BufferDesc.RefreshRate.Numerator = 60;
                sd.BufferDesc.RefreshRate.Denominator = 1;
                sd.BufferDesc.Format = Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM;
                sd.BufferDesc.ScanlineOrdering = 0;
                sd.BufferDesc.Scaling = 0;
                sd.SampleDesc.Count = 1;
                sd.SampleDesc.Quality = 0;
                sd.BufferUsage = Dxgi.DXGI_USAGE_RENDER_TARGET_OUTPUT;
                sd.BufferCount = 1;
                sd.OutputWindow = hWnd;
                sd.Windowed = 1;
                sd.SwapEffect = 0; // DXGI_SWAP_EFFECT_DISCARD
                sd.Flags = 0;
                int hr = createSC(pFactory, pDevice, ref sd, out pSwapChain);
                if (hr < 0) { LastError = "CreateSwapChain(legacy) failed: 0x" + hr.ToString("X8"); return false; }
                Tearing = false;
                return true;
            }
            catch (Exception ex) { LastError = "CreateSwapChainLegacy exception: " + ex.Message; return false; }
        }

        public void Render()
        {
            var setRT = VTableHelper.GetDelegate<ComDelegates.OMSetRenderTargets>(pContext, 33);
            var setTopo = VTableHelper.GetDelegate<ComDelegates.IASetPrimitiveTopology>(pContext, 24);
            var setPS = VTableHelper.GetDelegate<ComDelegates.PSSetShader>(pContext, 9);
            var setSRV = VTableHelper.GetDelegate<ComDelegates.PSSetShaderResources>(pContext, 8);
            var setSampler = VTableHelper.GetDelegate<ComDelegates.PSSetSamplers>(pContext, 10);
            var draw = VTableHelper.GetDelegate<ComDelegates.Draw>(pContext, 13);
            var setVS = VTableHelper.GetDelegate<ComDelegates.PSSetShader>(pContext, 11);
            var setPSConst = VTableHelper.GetDelegate<ComDelegates.PSSetSamplers>(pContext, 16);
            var map = VTableHelper.GetDelegate<ComDelegates.Map>(pContext, 14);
            var unmap = VTableHelper.GetDelegate<ComDelegates.Unmap>(pContext, 15);
            var setVP = VTableHelper.GetDelegate<ComDelegates.RSSetViewports>(pContext, 44);

            ShaderParams p = new ShaderParams();
            // CAS 的采样步长按「源纹理」算；输出到屏幕的缩放交给视口+双线性采样
            int srcW = SourceWidth > 0 ? SourceWidth : Width;
            int srcH = SourceHeight > 0 ? SourceHeight : Height;
            p.TexelX = 1.0f / srcW;
            p.TexelY = 1.0f / srcH;
            p.Sharpness = Sharpness;
            p.Padding = 0.0f;

            ComDelegates.D3D11_MAPPED_SUBRESOURCE mapped;
            int mapHr = map(pContext, pCB, 0, 4, 0, out mapped);
            if (mapHr >= 0 && mapped.pData != IntPtr.Zero)
            {
                Marshal.StructureToPtr(p, mapped.pData, false);
                unmap(pContext, pCB, 0);
            }

            IntPtr rt = RenderTargetOverride != IntPtr.Zero ? RenderTargetOverride : pRTV;

            // 清黑：letterbox 的黑边来自这里
            var clearT = VTableHelper.GetDelegate<ComDelegates.ClearRenderTargetView>(pContext, 50);
            float[] black = new float[] { 0f, 0f, 0f, 1f };
            clearT(pContext, rt, ref black[0]);

            // 视口必须设：D3D11 新建设备时视口为空，不设就什么都栅格化不出来（输出会全黑）
            // 源尺寸与输出不同时，等比缩放并居中（保持宽高比，不拉伸变形）
            ComDelegates.D3D11_VIEWPORT vp = new ComDelegates.D3D11_VIEWPORT();
            float vw = (float)Width, vh = (float)Height, vx = 0f, vy = 0f;
            if (srcW != Width || srcH != Height)
            {
                float scale = Math.Min((float)Width / srcW, (float)Height / srcH);
                vw = srcW * scale; vh = srcH * scale;
                vx = (Width - vw) * 0.5f; vy = (Height - vh) * 0.5f;
            }
            vp.TopLeftX = vx; vp.TopLeftY = vy; vp.Width = vw; vp.Height = vh; vp.MaxDepth = 1.0f;
            setVP(pContext, 1, ref vp);
            if (Trace != null && traceCount < 2) { traceCount++; Trace("vp x=" + vx + " y=" + vy + " w=" + vw + " h=" + vh + " | src=" + srcW + "x" + srcH + " dst=" + Width + "x" + Height + " rt=0x" + rt.ToInt64().ToString("X")); }
            setRT(pContext, 1, ref rt, IntPtr.Zero);
            setTopo(pContext, D3D11.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            setPS(pContext, pPS, IntPtr.Zero, 0);
            IntPtr pSrvActive = UseSourceTex ? pWgcSRV : pSRV;
            setSRV(pContext, 0, 1, ref pSrvActive);
            setSampler(pContext, 0, 1, ref pSamplerState);
            setVS(pContext, pVS, IntPtr.Zero, 0);
            setPSConst(pContext, 0, 1, ref pCB);
            draw(pContext, 3, 0);
        }

        public bool CaptureAndCopy()
        {
            var acquire = VTableHelper.GetDelegate<ComDelegates.AcquireNextFrame>(pDuplication, 8);
            var release = VTableHelper.GetDelegate<ComDelegates.ReleaseFrame>(pDuplication, 14);
            var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(pContext, 47);

            DXGI_OUTDUPL_FRAME_INFO info;
            IntPtr pResource = IntPtr.Zero;
            int hr = acquire(pDuplication, 100, out info, out pResource);
            if (hr < 0)
            {
                if (hr == unchecked((int)0x887A0027)) return false; // WAIT_TIMEOUT
                LastError = "AcquireNextFrame failed: 0x" + hr.ToString("X8");
                return false;
            }
            LastPresentTime = info.LastPresentTime;

            try
            {
                Guid guidTexture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                IntPtr pTexture2D = IntPtr.Zero;
                hr = VTableHelper.QueryInterface(pResource, ref guidTexture2D, out pTexture2D);
                if (hr < 0) return false;

                copyRes(pContext, pTex, pTexture2D);
                VTableHelper.Release(pTexture2D);
            }
            finally
            {
                release(pDuplication);
                VTableHelper.Release(pResource);
            }
            return true;
        }

        public bool ReadBack(out byte[] data)
        {
            data = null;
            try
            {
                return ReadBackTexture(pTexOut != IntPtr.Zero ? pTexOut : pTex, out data);
            }
            catch (Exception ex)
            {
                LastError = "ReadBack exception: " + ex.Message;
                return false;
            }
        }

        /// <summary>从指定纹理回读（WGC 路径用来分别验证「原始捕获帧」和「锐化输出」）。</summary>
        public bool ReadBackTexture(IntPtr pTexSrc, out byte[] data)
        {
            return ReadBackTexture(pTexSrc, Width, Height, out data);
        }

        public bool ReadBackTexture(IntPtr pTexSrc, int w, int h, out byte[] data)
        {
            data = null;
            if (pTexSrc == IntPtr.Zero) return false;
            try
            {
                D3D11_TEXTURE2D_DESC desc = new D3D11_TEXTURE2D_DESC();
                desc.Width = (uint)w;
                desc.Height = (uint)h;
                desc.MipLevels = 1;
                desc.ArraySize = 1;
                desc.Format = Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM;
                desc.SampleDesc.Count = 1;
                desc.Usage = D3D11.D3D11_USAGE_STAGING;
                desc.CPUAccessFlags = D3D11.D3D11_CPU_ACCESS_READ;

                var createTex = VTableHelper.GetDelegate<ComDelegates.CreateTexture2D>(pDevice, 5);
                IntPtr pStagingTex;
                int hr = createTex(pDevice, ref desc, IntPtr.Zero, out pStagingTex);
                if (hr < 0) return false;

                var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(pContext, 47);
                copyRes(pContext, pStagingTex, pTexSrc);

                var map = VTableHelper.GetDelegate<ComDelegates.Map>(pContext, 14);
                var unmap = VTableHelper.GetDelegate<ComDelegates.Unmap>(pContext, 15);
                ComDelegates.D3D11_MAPPED_SUBRESOURCE mapped;
                hr = map(pContext, pStagingTex, 0, 1, 0, out mapped);
                if (hr < 0)
                {
                    VTableHelper.Release(pStagingTex);
                    return false;
                }

                int rowPitch = (int)mapped.RowPitch;
                int size = rowPitch * h;
                data = new byte[size];
                Marshal.Copy(mapped.pData, data, 0, size);

                unmap(pContext, pStagingTex, 0);
                VTableHelper.Release(pStagingTex);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "ReadBackTexture exception: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 为 WGC 帧建立「与窗口同尺寸」的捕获纹理。
        /// 整屏纹理（2560x1440）只把窗口放在左上角，缩放到视口后窗口反而被缩进黑边里；
        /// 源尺寸纹理 + 等比视口才能得到正确的满屏/黑边布局。
        /// </summary>
        private bool EnsureSourceTexture(int w, int h)
        {
            if (pWgcTex != IntPtr.Zero && SourceWidth == w && SourceHeight == h) return true;
            if (pWgcTex != IntPtr.Zero) { VTableHelper.Release(pWgcTex); pWgcTex = IntPtr.Zero; }
            if (pWgcSRV != IntPtr.Zero) { VTableHelper.Release(pWgcSRV); pWgcSRV = IntPtr.Zero; }
            var createTexture = VTableHelper.GetDelegate<ComDelegates.CreateTexture2D>(pDevice, 5);
            var createSRV = VTableHelper.GetDelegate<ComDelegates.CreateShaderResourceView>(pDevice, 7);
            D3D11_TEXTURE2D_DESC desc = new D3D11_TEXTURE2D_DESC();
            desc.Width = (uint)w; desc.Height = (uint)h;
            desc.MipLevels = 1; desc.ArraySize = 1;
            desc.Format = Dxgi.DXGI_FORMAT_B8G8R8A8_UNORM;
            desc.SampleDesc.Count = 1;
            desc.Usage = D3D11.D3D11_USAGE_DEFAULT;
            desc.BindFlags = D3D11.D3D11_BIND_SHADER_RESOURCE;
            int hr = createTexture(pDevice, ref desc, IntPtr.Zero, out pWgcTex);
            if (hr < 0) { LastError = "CreateTexture2D(wgc) failed: 0x" + hr.ToString("X8"); return false; }
            hr = createSRV(pDevice, pWgcTex, IntPtr.Zero, out pWgcSRV);
            if (hr < 0) { LastError = "CreateSRV(wgc) failed: 0x" + hr.ToString("X8"); return false; }
            SourceWidth = w; SourceHeight = h;
            return true;
        }

        /// <summary>
        /// 把外部纹理（WGC 帧）拷进「窗口同尺寸」的捕获纹理，后续 Render 复用同一条着色管线，
        /// 再由 Render 的等比视口做缩放/黑边。
        /// </summary>
        public bool CopyFromTexture(IntPtr pTexSrc, int srcWidth, int srcHeight)
        {
            if (pTexSrc == IntPtr.Zero) return false;
            if (!EnsureSourceTexture(srcWidth, srcHeight)) return false;
            var copyRes = VTableHelper.GetDelegate<ComDelegates.CopyResource>(pContext, 47);
            copyRes(pContext, pWgcTex, pTexSrc);
            UseSourceTex = true;
            return true;
        }

        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.StdCall)]
        private delegate int AddRefFn(IntPtr pThis);

        private static void AddRefPtr(IntPtr p)
        {
            var f = VTableHelper.GetDelegate<AddRefFn>(p, 1);
            f(p);
        }

        /// <summary>
        /// 直接在 WGC 帧纹理上建 SRV，省掉每帧一次 2560x1440 的 CopyResource（约 14 MB/帧）。
        /// 失败时调用方回退到 CopyFromTexture。
        /// </summary>
        public bool BindFrameTexture(IntPtr pTexSrc, int srcWidth, int srcHeight)
        {
            if (pTexSrc == IntPtr.Zero) return false;
            try
            {
                var getDesc = VTableHelper.GetDelegate<ComDelegates.Texture2DGetDesc>(pTexSrc, 10);
                D3D11_TEXTURE2D_DESC d = new D3D11_TEXTURE2D_DESC();
                if (getDesc(pTexSrc, ref d) >= 0)
                    FrameFormat = "fmt=" + d.Format + " " + d.Width + "x" + d.Height + " bind=0x" + d.BindFlags.ToString("X");

                var createSRV = VTableHelper.GetDelegate<ComDelegates.CreateShaderResourceView>(pDevice, 7);
                if (pWgcSRV != IntPtr.Zero) { VTableHelper.Release(pWgcSRV); pWgcSRV = IntPtr.Zero; }
                int hr = createSRV(pDevice, pTexSrc, IntPtr.Zero, out pWgcSRV);
                if (hr < 0 || pWgcSRV == IntPtr.Zero)
                {
                    LastError = "CreateSRV(frame) failed: 0x" + hr.ToString("X8");
                    return false;
                }

                if (pSrcFrameTex != IntPtr.Zero) { VTableHelper.Release(pSrcFrameTex); pSrcFrameTex = IntPtr.Zero; }
                pSrcFrameTex = pTexSrc;
                AddRefPtr(pSrcFrameTex);

                SourceWidth = srcWidth; SourceHeight = srcHeight;
                UseSourceTex = true;
                return true;
            }
            catch (Exception ex)
            {
                LastError = "BindFrameTexture exception: " + ex.Message;
                return false;
            }
        }
        private static IntPtr GetBlobPointer(IntPtr pCode)
        {
            var getPtr = VTableHelper.GetDelegate<ComDelegates.GetBufferPointerDelegate>(pCode, 3);
            return getPtr(pCode);
        }

        private static IntPtr GetBlobSize(IntPtr pCode)
        {
            var getSize = VTableHelper.GetDelegate<ComDelegates.GetBufferSizeDelegate>(pCode, 4);
            return getSize(pCode);
        }

        public void Cleanup()
        {
            if (pWgcSRV != IntPtr.Zero) VTableHelper.Release(pWgcSRV);
            if (pWgcTex != IntPtr.Zero) VTableHelper.Release(pWgcTex);
            if (pBackBuffer != IntPtr.Zero) VTableHelper.Release(pBackBuffer);
            if (pRTVOut != IntPtr.Zero) VTableHelper.Release(pRTVOut);
            if (pRTV != IntPtr.Zero) VTableHelper.Release(pRTV);
            if (pCB != IntPtr.Zero) VTableHelper.Release(pCB);
            if (pSamplerState != IntPtr.Zero) VTableHelper.Release(pSamplerState);
            if (pSS != IntPtr.Zero) VTableHelper.Release(pSS);
            if (pPS != IntPtr.Zero) VTableHelper.Release(pPS);
            if (pVS != IntPtr.Zero) VTableHelper.Release(pVS);
            if (pSwapChain != IntPtr.Zero) VTableHelper.Release(pSwapChain);
            if (pDuplication != IntPtr.Zero) VTableHelper.Release(pDuplication);
            if (pOutput != IntPtr.Zero) VTableHelper.Release(pOutput);
            if (pAdapter != IntPtr.Zero) VTableHelper.Release(pAdapter);
            if (pFactory != IntPtr.Zero) VTableHelper.Release(pFactory);
            if (pContext != IntPtr.Zero) VTableHelper.Release(pContext);
            if (pDevice != IntPtr.Zero) VTableHelper.Release(pDevice);
        }
    }
}
