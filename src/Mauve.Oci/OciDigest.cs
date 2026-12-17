using System.Security.Cryptography;

namespace Mauve.Oci;

/// <summary>Validates and verifies lowercase SHA-256 OCI digests.</summary>
public static class OciDigest
{
    /// <summary>Validates that a digest is <c>sha256:</c> followed by 64 lowercase hexadecimal characters.</summary>
    /// <param name="digest">The digest to validate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="digest"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The digest is not a lowercase SHA-256 digest.</exception>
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

    /// <summary>Verifies that content hashes to the expected SHA-256 digest.</summary>
    /// <param name="content">The content to hash.</param>
    /// <param name="expectedDigest">The expected digest.</param>
    /// <exception cref="InvalidDataException">The digest is invalid or does not match the content.</exception>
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
