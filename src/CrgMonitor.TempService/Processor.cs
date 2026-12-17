using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace CrgMonitor.TempService;

internal enum CpuVendor { Other, Amd, Intel }

/// <summary>Processors whose temperature is read in the same way.</summary>
internal enum CpuKind
{
    Unsupported,
    Ryzen,
    /// <summary>AMD families 15h and 16h, for example Athlon 5350.</summary>
    OlderAmd,
    /// <summary>The first models of family 15h, for example FX-8350.</summary>
    Fx,
    /// <summary>The last models of family 15h, for example A10-9700.</summary>
    LateApu,
    /// <summary>Intel with a sensor for the whole processor, which means the second generation of Core or newer.</summary>
    Intel,
}

internal static class Processor
{
    public static CpuVendor Vendor
    {
        get
        {
            if (!X86Base.IsSupported) return CpuVendor.Other;
            var (_, ebx, ecx, edx) = X86Base.CpuId(0, 0);
            return (ebx, edx, ecx) switch
            {
                (0x68747541, 0x69746E65, 0x444D4163) => CpuVendor.Amd, // "AuthenticAMD"
                (0x756E6547, 0x49656E69, 0x6C65746E) => CpuVendor.Intel, // "GenuineIntel"
                _ => CpuVendor.Other,
            };
        }
    }

    public static CpuKind Kind
    {
        get
        {
            var vendor = Vendor;
            if (vendor == CpuVendor.Other) return CpuKind.Unsupported;
            bool hasThermalLeaf = X86Base.CpuId(0, 0).Eax >= 6;
            return KindOf(vendor, X86Base.CpuId(1, 0).Eax, hasThermalLeaf ? X86Base.CpuId(6, 0).Eax : 0);
        }
    }

    /// <summary>For example "AMD Ryzen 7 9800X3D 8-Core Processor".</summary>
    public static string Name
    {
        get
        {
            const int firstPart = unchecked((int)0x80000002);
            if (!X86Base.IsSupported || (uint)X86Base.CpuId(int.MinValue, 0).Eax < 0x80000004) return "";
            Span<int> text = stackalloc int[12];
            for (int part = 0; part < 3; part++)
                (text[part * 4], text[part * 4 + 1], text[part * 4 + 2], text[part * 4 + 3]) = X86Base.CpuId(firstPart + part, 0);
            return Encoding.ASCII.GetString(MemoryMarshal.AsBytes(text)).Trim('\0', ' ');
        }
    }

    /// <param name="signature">Leaf 1 of CPUID: family, model and stepping.</param>
    /// <param name="thermal">Leaf 6 of CPUID: what the processor can measure.</param>
    internal static CpuKind KindOf(CpuVendor vendor, int signature, int thermal)
    {
        if (vendor == CpuVendor.Intel) return (thermal & 1 << 6) != 0 ? CpuKind.Intel : CpuKind.Unsupported;
        if (vendor != CpuVendor.Amd) return CpuKind.Unsupported;
        int family = (signature >> 8 & 0xF) + (signature >> 20 & 0xFF);
        int model = signature >> 4 & 0xF | signature >> 12 & 0xF0;
        return family switch
        {
            >= 0x17 => CpuKind.Ryzen,
            0x16 => CpuKind.OlderAmd,
            0x15 when model <= 0x0F => CpuKind.Fx,
            0x15 when model is >= 0x60 and <= 0x7F => CpuKind.LateApu,
            0x15 => CpuKind.OlderAmd,
            _ => CpuKind.Unsupported,
        };
    }
}
