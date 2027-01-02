using System.Security.Cryptography;
using System.Text;

namespace CrgMonitor.Core;

/// <summary>
/// What the file update.txt of a release says: the number of the version and the checksum of its installer, signed by the author.
/// installer\sign-update.ps1 creates it.
/// </summary>
/// <param name="PortableSha256">The checksum of the .zip with the portable version, which has a signature of its own. Null when the release has none.</param>
public sealed record UpdateInfo(Version Version, string Sha256, string? PortableSha256 = null)
{
    public const string FileName = "update.txt";
    public const int MaxLength = 1024;

    private const int ChecksumLength = 64, SignatureLength = 64, CoordinateLength = 32;

    /// <summary>Null when the text is damaged or not signed by the owner of the key.</summary>
    /// <param name="publicKey">Both coordinates of a point on the curve P-256, in base64.</param>
    public static UpdateInfo? Read(string text, string publicKey)
    {
        if (text.Length > MaxLength) return null;
        string version = "", checksum = "", signature = "", portable = "", portableSignature = "";
        foreach (string line in text.Split('\n'))
        {
            int separator = line.IndexOf('=');
            if (separator < 0) continue;
            string value = line[(separator + 1)..].Trim();
            switch (line[..separator])
            {
                case "version": version = value; break;
                case "sha256": checksum = value; break;
                case "signature": signature = value; break;
                case "portable-sha256": portable = value; break;
                case "portable-signature": portableSignature = value; break;
            }
        }
        if (!Version.TryParse(version, out var number) || number.Build < 0 || number.ToString(3) != version) return null;
        // The names are there so that a signature can never be used for something else, not even the one of the installer for the portable version.
        if (!IsChecksum(checksum) || !IsSigned($"CRG Monitor {version} {checksum}", signature, publicKey)) return null;
        bool hasPortable = IsChecksum(portable) && IsSigned($"CRG Monitor portable {version} {portable}", portableSignature, publicKey);
        return new(number, checksum, hasPortable ? portable : null);
    }

    private static bool IsChecksum(string text) => text.Length == ChecksumLength && text.All(char.IsAsciiHexDigitLower);

    private static bool IsSigned(string text, string signature, string publicKey)
    {
        Span<byte> signed = stackalloc byte[SignatureLength + 2], key = stackalloc byte[2 * CoordinateLength + 2];
        if (!Convert.TryFromBase64String(signature, signed, out int length) || length != SignatureLength) return false;
        if (!Convert.TryFromBase64String(publicKey, key, out int keyLength) || keyLength != 2 * CoordinateLength) return false;
        try
        {
            using var algorithm = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new() { X = key[..CoordinateLength].ToArray(), Y = key[CoordinateLength..keyLength].ToArray() },
            });
            return algorithm.VerifyData(Encoding.UTF8.GetBytes(text), signed[..length], HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException or PlatformNotSupportedException) { return false; } // not a point on the curve
    }
}
