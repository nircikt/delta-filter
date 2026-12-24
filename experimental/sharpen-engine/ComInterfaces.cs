using System;
using System.Runtime.InteropServices;

namespace SharpenEngine
{
    [ComImport, Guid("00cddea8-939b-4b83-a340-a685226666cc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDXGIOutput1
    {
        // IDXGIObject
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
        // IDXGIOutput
        [PreserveSig] int GetDesc(IntPtr pDesc);
        [PreserveSig] int GetDisplayModeList(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int WaitForVBlank();
        [PreserveSig] int TakeOwnership(IntPtr pDevice, int Exclusive);
        [PreserveSig] int ReleaseOwnership();
        [PreserveSig] int GetGammaControlCapabilities(IntPtr pGammaCaps);
        [PreserveSig] int SetGammaControl(IntPtr pArray);
        [PreserveSig] int GetGammaControl(IntPtr pArray);
        [PreserveSig] int SetDisplaySurface(IntPtr pScanoutSurface);
        [PreserveSig] int GetDisplaySurfaceData(IntPtr pDestination);
        [PreserveSig] int GetFrameStatistics(IntPtr pStats);
        // IDXGIOutput1
        [PreserveSig] int GetDisplayModeList1(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode1(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int GetDisplaySurfaceData1(IntPtr pDestination);
        [PreserveSig] int DuplicateOutput(IntPtr pDevice, out IntPtr ppOutputDuplication);
    }

    [ComImport, Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDXGIFactory2
    {
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
        [PreserveSig] int EnumAdapters(uint Adapter, out IntPtr ppAdapter);
        [PreserveSig] int MakeWindowAssociation(IntPtr WindowHandle, uint Flags);
        [PreserveSig] int GetWindowAssociation(out IntPtr pWindowHandle);
        [PreserveSig] int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
        [PreserveSig] int CreateSoftwareAdapter(IntPtr Module, out IntPtr ppAdapter);
        [PreserveSig] int EnumAdapters1(uint Adapter, out IntPtr ppAdapter);
        [PreserveSig] bool IsCurrent();
        [PreserveSig] bool IsWindowedStereoEnabled();
        [PreserveSig] int CreateSwapChainForHwnd(IntPtr pDevice, IntPtr hWnd, IntPtr pDesc, IntPtr pFullscreenDesc, IntPtr pRestrictToOutput, out IntPtr ppSwapChain);
        [PreserveSig] int CreateSwapChainForCoreWindow(IntPtr pDevice, IntPtr pWindow, IntPtr pDesc, IntPtr pRestrictToOutput, out IntPtr ppSwapChain);
        [PreserveSig] int GetSharedResourceAdapterLuid(IntPtr hWnd, IntPtr pLuid);
        [PreserveSig] int RegisterStereoStatusWindow(IntPtr WindowHandle, uint wMsg, out uint pdwCookie);
        [PreserveSig] int RegisterStereoStatusEvent(IntPtr hEvent, out uint pdwCookie);
        [PreserveSig] void UnregisterStereoStatus(uint dwCookie);
        [PreserveSig] int RegisterOcclusionStatusWindow(IntPtr WindowHandle, uint wMsg, out uint pdwCookie);
        [PreserveSig] int RegisterOcclusionStatusEvent(IntPtr hEvent, out uint pdwCookie);
        [PreserveSig] void UnregisterOcclusionStatus(uint dwCookie);
        [PreserveSig] int CreateSwapChainForComposition(IntPtr pDevice, IntPtr pDesc, IntPtr pRestrictToOutput, out IntPtr ppSwapChain);
    }

    [ComImport, Guid("80a07424-ab52-42eb-833c-0c42fd282d98"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDXGIOutput5
    {
        // IDXGIObject
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
        // IDXGIOutput
        [PreserveSig] int GetDesc(IntPtr pDesc);
        [PreserveSig] int GetDisplayModeList(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int WaitForVBlank();
        [PreserveSig] int TakeOwnership(IntPtr pDevice, int Exclusive);
        [PreserveSig] int ReleaseOwnership();
        [PreserveSig] int GetGammaControlCapabilities(IntPtr pGammaCaps);
        [PreserveSig] int SetGammaControl(IntPtr pArray);
        [PreserveSig] int GetGammaControl(IntPtr pArray);
        [PreserveSig] int SetDisplaySurface(IntPtr pScanoutSurface);
        [PreserveSig] int GetDisplaySurfaceData(IntPtr pDestination);
        [PreserveSig] int GetFrameStatistics(IntPtr pStats);
        // IDXGIOutput1
        [PreserveSig] int GetDisplayModeList1(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode1(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int GetDisplaySurfaceData1(IntPtr pDestination);
        [PreserveSig] int DuplicateOutput(IntPtr pDevice, out IntPtr ppOutputDuplication);
        // IDXGIOutput2
        [PreserveSig] int SupportsOverlays();
        // IDXGIOutput3
        [PreserveSig] int CheckOverlaySupport(uint EnumFormat, IntPtr pConcernedDevice, out uint pFlags);
        // IDXGIOutput4
        [PreserveSig] int CheckOverlayColorSpaceSupport(uint Format, uint ColorSpace, IntPtr pConcernedDevice, out uint pFlags);
        // IDXGIOutput5
        [PreserveSig] int DuplicateOutput1(IntPtr pDevice, uint Flags, uint SupportedFormatsCount, IntPtr pSupportedFormats, out IntPtr ppOutputDuplication);
    }
}
