using System;
using System.Runtime.InteropServices;

namespace SharpenEngine
{
    public static class PInvokes
    {
        [DllImport("dxgi.dll", SetLastError = true)]
        public static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("d3d11.dll", SetLastError = true)]
        public static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            uint DriverType,
            IntPtr Software,
            uint Flags,
            [In] uint[] pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            out IntPtr ppDevice,
            out uint pFeatureLevel,
            out IntPtr ppImmediateContext);

        [DllImport("kernel32.dll")]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll")]
        public static extern IntPtr GetProcessWindowStation();

        [DllImport("user32.dll")]
        public static extern IntPtr GetThreadDesktop(uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, System.Text.StringBuilder pvInfo, uint nLength, out uint lpnLengthNeeded);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetThreadDesktop(IntPtr hDesktop);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool CloseDesktop(IntPtr hDesktop);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDPIAware();

        [DllImport("d3dcompiler_47.dll", SetLastError = true)]
        public static extern int D3DCompile(
            byte[] pSrcData,
            IntPtr SrcDataSize,
            string pSourceName,
            IntPtr pDefines,
            IntPtr pInclude,
            string pEntrypoint,
            string pTarget,
            uint Flags1,
            uint Flags2,
            out IntPtr ppCode,
            out IntPtr ppErrorMsgs);

        public const uint D3D_DRIVER_TYPE_UNKNOWN = 0;
        public const uint D3D_DRIVER_TYPE_HARDWARE = 1;
        public const uint D3D_DRIVER_TYPE_WARP = 5;
    }

    public static class VTableHelper
    {
        public static T GetDelegate<T>(IntPtr pInterface, int index) where T : class
        {
            IntPtr pVTable = Marshal.ReadIntPtr(pInterface);
            IntPtr pMethod = Marshal.ReadIntPtr(pVTable, index * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(pMethod, typeof(T));
        }

        public static int QueryInterface(IntPtr pInterface, ref Guid riid, out IntPtr ppvObject)
        {
            var qi = GetDelegate<ComDelegates.QueryInterface>(pInterface, 0);
            return qi(pInterface, ref riid, out ppvObject);
        }

        public static int Release(IntPtr pInterface)
        {
            if (pInterface == IntPtr.Zero) return 0;
            IntPtr pVTable = Marshal.ReadIntPtr(pInterface);
            IntPtr pMethod = Marshal.ReadIntPtr(pVTable, 2 * IntPtr.Size);
            ReleaseDelegate release = (ReleaseDelegate)Marshal.GetDelegateForFunctionPointer(pMethod, typeof(ReleaseDelegate));
            return release(pInterface);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int ReleaseDelegate(IntPtr pThis);
    }
}
