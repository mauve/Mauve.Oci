using System.Security.Cryptography;

namespace Mauve.Oci;

public static class OciDigest
{
    public static void Validate(string digest)
    {
        ArgumentNullException.ThrowIfNull(digest);
        if (digest.Length != 71 || !digest.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new InvalidDataException("OCI digest must be lowercase sha256.");
        }

        foreach (var character in digest.AsSpan(7))
        {
            if (character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
            {
                throw new InvalidDataException("OCI digest must be lowercase sha256.");
            }
        }
    }

    public static void Verify(ReadOnlySpan<byte> content, string expectedDigest)
    {
        Validate(expectedDigest);
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(content, actual);
        if (!CryptographicOperations.FixedTimeEquals(
                actual,
                Convert.FromHexString(expectedDigest["sha256:".Length..])))
        {
            throw new InvalidDataException("OCI content digest validation failed.");
        }
    }
}
