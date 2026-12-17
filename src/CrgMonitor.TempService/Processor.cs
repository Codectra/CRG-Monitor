using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace CrgMonitor.TempService;

internal static class Processor
{
    public static bool IsAmd
    {
        get
        {
            if (!X86Base.IsSupported) return false;
            var (_, ebx, ecx, edx) = X86Base.CpuId(0, 0);
            return ebx == 0x68747541 && edx == 0x69746E65 && ecx == 0x444D4163; // "AuthenticAMD"
        }
    }

    public static bool IsRyzen => IsAmd && Family(X86Base.CpuId(1, 0).Eax) >= 0x17;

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

    internal static int Family(int signature) => (signature >> 8 & 0xF) + (signature >> 20 & 0xFF);
}
