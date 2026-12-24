using System;
using System.Runtime.InteropServices;

namespace SharpenEngine
{
    public static class ComDelegates
    {
        // IDXGIFactory1 (VTable index 12)
        public delegate int EnumAdapters1(IntPtr pThis, uint Adapter, out IntPtr ppAdapter);
        
        // IDXGIFactory1 (VTable index 10)
        public delegate int CreateSwapChain(IntPtr pThis, IntPtr pDevice, ref DXGI_SWAP_CHAIN_DESC pDesc, out IntPtr ppSwapChain);
        public delegate int CreateSwapChainPtr(IntPtr pThis, IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
        public delegate int CreateSwapChainForHwnd(IntPtr pThis, IntPtr pDevice, IntPtr hWnd, IntPtr pDesc, IntPtr pFullscreenDesc, IntPtr pRestrictToOutput, out IntPtr ppSwapChain);

        // IDXGIAdapter (VTable index 7)
        public delegate int EnumOutputs(IntPtr pThis, uint Output, out IntPtr ppOutput);

        // IDXGIDevice (VTable index 7)
        public delegate int GetAdapter(IntPtr pThis, out IntPtr pAdapter);

        // IDXGIOutput1 (VTable index 19)
        public delegate int DuplicateOutput(IntPtr pThis, IntPtr pDevice, out IntPtr ppOutputDuplication);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int DuplicateOutputRaw(IntPtr pThis, IntPtr pDevice, IntPtr ppOutputDuplication);

        // IDXGIOutputDuplication (VTable index 3)
        public delegate int GetDesc(IntPtr pThis, IntPtr pDesc);

        // IDXGIOutputDuplication (VTable index 4)
        public delegate int AcquireNextFrame(IntPtr pThis, uint TimeoutInMilliseconds, out DXGI_OUTDUPL_FRAME_INFO pFrameInfo, out IntPtr ppDesktopResource);

        // IDXGIOutputDuplication (VTable index 8)
        public delegate int ReleaseFrame(IntPtr pThis);

        // ID3D11Device (VTable index 5)
        public delegate int CreateTexture2D(IntPtr pThis, ref D3D11_TEXTURE2D_DESC pDesc, IntPtr pInitialData, out IntPtr ppTexture2D);

        // ID3D11Device (VTable index 9)
        public delegate int CreateRenderTargetView(IntPtr pThis, IntPtr pResource, IntPtr pDesc, out IntPtr ppRTView);

        // ID3D11Device (VTable index 7)
        public delegate int CreateShaderResourceView(IntPtr pThis, IntPtr pResource, IntPtr pDesc, out IntPtr ppSRView);

        // ID3D11Texture2D (VTable index 10)
        public delegate int Texture2DGetDesc(IntPtr pThis, ref D3D11_TEXTURE2D_DESC pDesc);

        // ID3D11Device (VTable index 3)
        public delegate int CreateBuffer(IntPtr pThis, ref D3D11_BUFFER_DESC pDesc, IntPtr pInitialData, out IntPtr ppBuffer);

        // ID3D11Device (VTable index 12)
        public delegate int CreateVertexShader(IntPtr pThis, IntPtr pShaderBytecode, IntPtr BytecodeLength, IntPtr pClassLinkage, out IntPtr ppVertexShader);

        // ID3D11Device (VTable index 14)
        public delegate int CreatePixelShader(IntPtr pThis, IntPtr pShaderBytecode, IntPtr BytecodeLength, IntPtr pClassLinkage, out IntPtr ppPixelShader);

        // ID3D11Device (VTable index 23) - D3D11_SAMPLER_DESC
        public delegate int CreateSamplerState(IntPtr pThis, ref D3D11_SAMPLER_DESC pDesc, out IntPtr ppSamplerState);

        // ID3D11DeviceContext (VTable index 43)
        public delegate int CopyResource(IntPtr pThis, IntPtr pDstResource, IntPtr pSrcResource);

        // ID3D11DeviceContext (VTable index 44)
        public delegate void RSSetViewports(IntPtr pThis, uint NumViewports, ref D3D11_VIEWPORT pViewports);

        [StructLayout(LayoutKind.Sequential)]
        public struct D3D11_VIEWPORT
        {
            public float TopLeftX;
            public float TopLeftY;
            public float Width;
            public float Height;
            public float MinDepth;
            public float MaxDepth;
        }

        // ID3D11DeviceContext (VTable index 46)
        public delegate void CopySubresourceRegion(IntPtr pThis, IntPtr pDstResource, uint dstSubresource,
            uint dstX, uint dstY, uint dstZ, IntPtr pSrcResource, uint srcSubresource, IntPtr pSrcBox);

        [StructLayout(LayoutKind.Sequential)]
        public struct D3D11_BOX
        {
            public uint left;
            public uint top;
            public uint front;
            public uint right;
            public uint bottom;
            public uint back;
        }

        // ID3D11DeviceContext (VTable index 10)
        public delegate int Map(IntPtr pThis, IntPtr pResource, uint Subresource, uint MapType, uint MapFlags, out D3D11_MAPPED_SUBRESOURCE pMappedResource);

        // ID3D11DeviceContext (VTable index 11)
        public delegate void Unmap(IntPtr pThis, IntPtr pResource, uint Subresource);

        // ID3D11DeviceContext (VTable index 44)
        public delegate void UpdateSubresource(IntPtr pThis, IntPtr pDstResource, uint DstSubresource, IntPtr pDstBox, IntPtr pSrcData, uint SrcRowPitch, uint SrcDepthPitch);

        // ID3D11DeviceContext (VTable index 29)
        public delegate void OMSetRenderTargets(IntPtr pThis, uint NumViews, ref IntPtr ppRenderTargetViews, IntPtr pDepthStencilView);

        // ID3D11DeviceContext (VTable index 20)
        public delegate void IASetPrimitiveTopology(IntPtr pThis, uint Topology);

        // ID3D11DeviceContext (VTable index 5)
        public delegate void PSSetShader(IntPtr pThis, IntPtr pPixelShader, IntPtr ppClassInstances, uint NumClassInstances);

        // ID3D11DeviceContext (VTable index 4)
        public delegate void PSSetShaderResources(IntPtr pThis, uint StartSlot, uint NumViews, ref IntPtr ppShaderResourceViews);

        // ID3D11DeviceContext (VTable index 6)
        public delegate void PSSetSamplers(IntPtr pThis, uint StartSlot, uint NumSamplers, ref IntPtr ppSamplers);

        // ID3D11DeviceContext (VTable index 9)
        public delegate void Draw(IntPtr pThis, uint VertexCount, uint StartVertexLocation);

        // IDXGISwapChain (VTable index 8)
        public delegate int Present(IntPtr pThis, uint SyncInterval, uint Flags);


        // ID3D11DeviceContext (VTable index 50)
        public delegate void ClearRenderTargetView(IntPtr pThis, IntPtr pRenderTargetView, ref float colorRGBA);

        // IDXGISwapChain (VTable index 9)
        public delegate int GetBuffer(IntPtr pThis, uint Buffer, ref Guid riid, out IntPtr ppSurface);

        // ID3DBlob
        public delegate IntPtr GetBufferPointerDelegate(IntPtr pThis);
        public delegate IntPtr GetBufferSizeDelegate(IntPtr pThis);

        // ID3D11Resource (via QueryInterface)
        // IntPtr vtable = Marshal.ReadIntPtr(pResource);
        // QueryInterfaceDelegate
        public delegate int QueryInterface(IntPtr pThis, ref Guid riid, out IntPtr ppvObject);

        [StructLayout(LayoutKind.Sequential)]
        public struct D3D11_BUFFER_DESC
        {
            public uint ByteWidth;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
            public uint StructureByteStride;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct D3D11_MAPPED_SUBRESOURCE
        {
            public IntPtr pData;
            public uint RowPitch;
            public uint DepthPitch;
        }
    }

}
