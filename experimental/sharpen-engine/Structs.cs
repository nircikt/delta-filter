using System;
using System.Runtime.InteropServices;

namespace SharpenEngine
{
    public static class Dxgi
    {
        // DXGI_FORMAT
        public const uint DXGI_FORMAT_UNKNOWN = 0;
        public const uint DXGI_FORMAT_R32G32B32A32_FLOAT = 2;
        public const uint DXGI_FORMAT_R32G32B32A32_UINT = 3;
        public const uint DXGI_FORMAT_R32G32B32A32_SINT = 4;
        public const uint DXGI_FORMAT_R32G32B32_FLOAT = 6;
        public const uint DXGI_FORMAT_R32G32B32_UINT = 7;
        public const uint DXGI_FORMAT_R32G32B32_SINT = 8;
        public const uint DXGI_FORMAT_R16G16B16A16_FLOAT = 10;
        public const uint DXGI_FORMAT_R16G16B16A16_UNORM = 11;
        public const uint DXGI_FORMAT_R16G16B16A16_UINT = 12;
        public const uint DXGI_FORMAT_R16G16B16A16_SNORM = 13;
        public const uint DXGI_FORMAT_R16G16B16A16_SINT = 14;
        public const uint DXGI_FORMAT_R32G32_FLOAT = 16;
        public const uint DXGI_FORMAT_R32G32_UINT = 17;
        public const uint DXGI_FORMAT_R32G32_SINT = 18;
        public const uint DXGI_FORMAT_R8G8B8A8_UNORM = 28;
        public const uint DXGI_FORMAT_R8G8B8A8_UNORM_SRGB = 29;
        public const uint DXGI_FORMAT_R8G8B8A8_UINT = 30;
        public const uint DXGI_FORMAT_R8G8B8A8_SNORM = 31;
        public const uint DXGI_FORMAT_R8G8B8A8_SINT = 32;
        public const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        public const uint DXGI_FORMAT_B8G8R8A8_UNORM_SRGB = 91;

        // DXGI_USAGE
        public const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
        public const uint DXGI_USAGE_SHADER_INPUT = 0x10;

        // DXGI_SWAP_EFFECT
        public const uint DXGI_SWAP_EFFECT_DISCARD = 0;
        public const uint DXGI_SWAP_EFFECT_SEQUENTIAL = 1;
        public const uint DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL = 3;
        public const uint DXGI_SWAP_EFFECT_FLIP_DISCARD = 4;

        // DXGI_SWAP_CHAIN_FLAG
        public const uint DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH = 2;
        public const uint DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING = 0x400;

        // IDXGIOutputDuplication
        public const uint DXGI_OUTDUPL_FRAME_INFO_SIZE = 48;
    }

    public static class D3D11
    {
        public const uint D3D11_SDK_VERSION = 7;

        // D3D11_CREATE_DEVICE_FLAG
        public const uint D3D11_CREATE_DEVICE_DEBUG = 0x2;
        public const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;

        // D3D11_USAGE
        public const uint D3D11_USAGE_DEFAULT = 0;
        public const uint D3D11_USAGE_IMMUTABLE = 1;
        public const uint D3D11_USAGE_DYNAMIC = 2;
        public const uint D3D11_USAGE_STAGING = 3;

        // D3D11_BIND_FLAG
        public const uint D3D11_BIND_VERTEX_BUFFER = 0x1;
        public const uint D3D11_BIND_INDEX_BUFFER = 0x2;
        public const uint D3D11_BIND_CONSTANT_BUFFER = 0x4;
        public const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
        public const uint D3D11_BIND_STREAM_OUTPUT = 0x10;
        public const uint D3D11_BIND_RENDER_TARGET = 0x20;
        public const uint D3D11_BIND_DEPTH_STENCIL = 0x40;
        public const uint D3D11_BIND_UNORDERED_ACCESS = 0x80;

        // D3D11_CPU_ACCESS_FLAG
        public const uint D3D11_CPU_ACCESS_WRITE = 0x10000;
        public const uint D3D11_CPU_ACCESS_READ = 0x20000;

        // D3D11_RESOURCE_MISC_FLAG
        public const uint D3D11_RESOURCE_MISC_SHARED = 0x2;
        public const uint D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX = 0x100;
        public const uint D3D11_RESOURCE_MISC_GDI_COMPATIBLE = 0x200;

        // D3D11_SRV_DIMENSION
        public const uint D3D11_SRV_DIMENSION_UNKNOWN = 0;
        public const uint D3D11_SRV_DIMENSION_BUFFER = 1;
        public const uint D3D11_SRV_DIMENSION_TEXTURE1D = 2;
        public const uint D3D11_SRV_DIMENSION_TEXTURE1DARRAY = 3;
        public const uint D3D11_SRV_DIMENSION_TEXTURE2D = 4;
        public const uint D3D11_SRV_DIMENSION_TEXTURE2DARRAY = 5;
        public const uint D3D11_SRV_DIMENSION_TEXTURE2DMS = 6;
        public const uint D3D11_SRV_DIMENSION_TEXTURE2DMSARRAY = 7;
        public const uint D3D11_SRV_DIMENSION_TEXTURE3D = 8;

        // D3D11_FILTER
        public const uint D3D11_FILTER_MIN_MAG_MIP_POINT = 0;
        public const uint D3D11_FILTER_MIN_MAG_MIP_LINEAR = 0x15;

        // D3D11_TEXTURE_ADDRESS_MODE
        public const uint D3D11_TEXTURE_ADDRESS_WRAP = 1;
        public const uint D3D11_TEXTURE_ADDRESS_CLAMP = 3;

        // D3D11_COMPARISON_FUNC
        public const uint D3D11_COMPARISON_NEVER = 1;
        public const uint D3D11_COMPARISON_LESS = 2;
        public const uint D3D11_COMPARISON_EQUAL = 3;
        public const uint D3D11_COMPARISON_LESS_EQUAL = 4;
        public const uint D3D11_COMPARISON_GREATER = 5;
        public const uint D3D11_COMPARISON_NOT_EQUAL = 6;
        public const uint D3D11_COMPARISON_GREATER_EQUAL = 7;
        public const uint D3D11_COMPARISON_ALWAYS = 8;

        // D3D11_PRIMITIVE_TOPOLOGY
        public const uint D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;

        // D3D_FEATURE_LEVEL
        public const uint D3D_FEATURE_LEVEL_11_0 = 0xb000;
        public const uint D3D_FEATURE_LEVEL_10_1 = 0xa100;
        public const uint D3D_FEATURE_LEVEL_10_0 = 0xa000;
        public const uint D3D_FEATURE_LEVEL_9_3 = 0x9300;
        public const uint D3D_FEATURE_LEVEL_9_2 = 0x9200;
        public const uint D3D_FEATURE_LEVEL_9_1 = 0x9100;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_SAMPLE_DESC
    {
        public uint Count;
        public uint Quality;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_MODE_DESC
    {
        public uint Width;
        public uint Height;
        public DXGI_RATIONAL RefreshRate;
        public uint Format;
        public uint ScanlineOrdering;
        public uint Scaling;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_RATIONAL
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_SWAP_CHAIN_DESC
    {
        public DXGI_MODE_DESC BufferDesc;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint BufferUsage;
        public uint BufferCount;
        public IntPtr OutputWindow;
        public int Windowed;
        public uint SwapEffect;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_SWAP_CHAIN_DESC1
    {
        public uint Width;
        public uint Height;
        public uint Format;
        public int Stereo;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint BufferUsage;
        public uint BufferCount;
        public uint Scaling;
        public uint SwapEffect;
        public uint AlphaMode;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_TEXTURE2D_DESC
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_SHADER_RESOURCE_VIEW_DESC
    {
        public uint Format;
        public uint ViewDimension;
        public uint MostDetailedMip;
        public uint MipLevels;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_SAMPLER_DESC
    {
        public uint Filter;
        public uint AddressU;
        public uint AddressV;
        public uint AddressW;
        public float MipLODBias;
        public uint MaxAnisotropy;
        public uint ComparisonFunc;
        public float BorderColor0;
        public float BorderColor1;
        public float BorderColor2;
        public float BorderColor3;
        public float MinLOD;
        public float MaxLOD;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DXGI_OUTDUPL_FRAME_INFO
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public int PointerPositionX;
        public int PointerPositionY;
        public int PointerPositionVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }
}
