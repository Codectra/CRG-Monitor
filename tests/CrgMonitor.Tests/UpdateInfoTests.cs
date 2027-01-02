using System.Security.Cryptography;
using System.Text;

/// <summary>A pair of keys made for one run of the tests.</summary>
internal static class TestKey
{
    private static readonly ECDsa Pair = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public static readonly string Public = Encode(Pair);

    public static string Encode(ECDsa pair) => pair.ExportParameters(false).Q is var point ? Convert.ToBase64String([.. point.X!, .. point.Y!]) : "";

    /// <param name="portable">The checksum of the portable program, releases before it had none.</param>
    public static string Sign(string version, string sha256, ECDsa? pair = null, string? portable = null)
    {
        string SignatureOf(string text) => Convert.ToBase64String((pair ?? Pair).SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256));
        string installer = $"version={version}\nsha256={sha256}\nsignature={SignatureOf($"CRG Monitor {version} {sha256}")}\n";
        return portable is null ? installer : $"{installer}portable-sha256={portable}\nportable-signature={SignatureOf($"CRG Monitor portable {version} {portable}")}\n";
    }
}

public class UpdateInfoTests
{
    private static readonly string Checksum = new('a', 64), Portable = new('c', 64);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Reads_what_the_author_signed(string newLine) =>
        Assert.Equal(new UpdateInfo(new(1, 10, 0), Checksum), UpdateInfo.Read(TestKey.Sign("1.10.0", Checksum).Replace("\n", newLine), TestKey.Public));

    [Theory]
    [InlineData("version=1.1.0", "version=1.1.1")]
    [InlineData("sha256=a", "sha256=b")]
    [InlineData("signature=", "signature=A")]
    [InlineData("signature=", "signed=")]
    [InlineData("sha256=", "")]
    public void Refuses_a_changed_file(string before, string after)
    {
        string text = TestKey.Sign("1.1.0", Checksum);
        Assert.NotNull(UpdateInfo.Read(text, TestKey.Public));
        Assert.Contains(before, text);
        Assert.Null(UpdateInfo.Read(text.Replace(before, after), TestKey.Public));
    }

    [Fact]
    public void Reads_also_the_portable_program() =>
        Assert.Equal(new UpdateInfo(new(1, 1, 0), Checksum, Portable), UpdateInfo.Read(TestKey.Sign("1.1.0", Checksum, portable: Portable), TestKey.Public));

    /// <summary>The installed copies do not care about it, so they can still update.</summary>
    [Theory]
    [InlineData("portable-sha256=c", "portable-sha256=d")]
    [InlineData("portable-signature=", "portable-signature=A")]
    [InlineData("portable-signature=", "portable-signed=")]
    public void A_changed_portable_part_is_left_out(string before, string after)
    {
        string text = TestKey.Sign("1.1.0", Checksum, portable: Portable);
        Assert.Contains(before, text);
        Assert.Equal(new UpdateInfo(new(1, 1, 0), Checksum), UpdateInfo.Read(text.Replace(before, after), TestKey.Public));
    }

    /// <summary>Otherwise somebody could let portable copies replace themselves with the installer.</summary>
    [Fact]
    public void The_signature_of_the_installer_does_not_work_for_the_portable_program()
    {
        string text = TestKey.Sign("1.1.0", Checksum), signature = text.Split("signature=")[1];
        Assert.Equal(new UpdateInfo(new(1, 1, 0), Checksum), UpdateInfo.Read($"{text}portable-sha256={Checksum}\nportable-signature={signature}", TestKey.Public));
    }

    [Fact]
    public void Refuses_the_signature_of_somebody_else()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string text = TestKey.Sign("1.1.0", Checksum, other);
        Assert.Null(UpdateInfo.Read(text, TestKey.Public));
        Assert.NotNull(UpdateInfo.Read(text, TestKey.Encode(other)));
    }

    /// <summary>The address of the installer is made from the version, so it must not hide anything else.</summary>
    [Theory]
    [InlineData("1.1")]
    [InlineData("1.1.0.0")]
    [InlineData("01.1.0")]
    [InlineData("1.1.0 ")]
    [InlineData("1.1.0/../../other")]
    [InlineData("-1.1.0")]
    [InlineData("")]
    public void Refuses_an_unusual_version_even_when_signed(string version) =>
        Assert.Null(UpdateInfo.Read(TestKey.Sign(version, Checksum), TestKey.Public));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Refuses_an_unusual_checksum_even_when_signed(string checksum) =>
        Assert.Null(UpdateInfo.Read(TestKey.Sign("1.1.0", checksum), TestKey.Public));

    [Theory]
    [InlineData("")] // before the author creates the key
    [InlineData("not base64")]
    [InlineData("AAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")] // not on the curve
    public void Trusts_nobody_without_a_proper_key(string key) => Assert.Null(UpdateInfo.Read(TestKey.Sign("1.1.0", Checksum), key));

    [Theory]
    [InlineData("")]
    [InlineData("<!DOCTYPE html><html>Sign in</html>")]
    [InlineData("version=1.1.0")]
    [InlineData("=\n==\n\0")]
    public void Refuses_something_else(string text) => Assert.Null(UpdateInfo.Read(text, TestKey.Public));

    [Fact]
    public void Refuses_a_text_that_is_too_long() =>
        Assert.Null(UpdateInfo.Read(TestKey.Sign("1.1.0", Checksum) + new string(' ', UpdateInfo.MaxLength), TestKey.Public));

    /// <summary>An empty key is fine only until the first release.</summary>
    [Fact]
    public void The_key_of_the_program_is_empty_or_usable()
    {
        byte[] key = Convert.FromBase64String(UpdateKey.Public);
        if (key.Length == 0) return;
        Assert.Equal(64, key.Length);
        using var pair = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = key[..32], Y = key[32..] } });
        Assert.Equal(256, pair.KeySize);
    }
}
