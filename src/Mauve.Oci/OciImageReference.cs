using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Mauve.Oci;

/// <summary>A digest-pinned image reference.</summary>
/// <param name="RegistryAndRepository">The registry authority and repository path.</param>
/// <param name="Algorithm">The digest algorithm name.</param>
/// <param name="Digest">The lowercase hexadecimal digest value.</param>
public sealed partial record OciImageReference(string RegistryAndRepository, string Algorithm, string Digest)
{
    /// <summary>Attempts to parse a <c>registry/repository@sha256:digest</c> reference.</summary>
    /// <param name="value">The text to parse.</param>
    /// <param name="reference">The parsed reference, or <see langword="null"/> on failure.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string value, [NotNullWhen(true)] out OciImageReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var match = DigestReferencePattern().Match(value);
        if (!match.Success)
        {
            return false;
        }

        var name = match.Groups["name"].Value;
        var authority = name[..name.IndexOf('/', StringComparison.Ordinal)];
        var portSeparator = authority.LastIndexOf(':');
        if (portSeparator >= 0 &&
            (!ushort.TryParse(authority.AsSpan(portSeparator + 1), out var port) || port == 0))
        {
            return false;
        }

        reference = new OciImageReference(
            name,
            "sha256",
            ToLowerAscii(match.Groups["digest"].Value));
        return true;
    }

    /// <summary>Formats the reference as <c>registry/repository@algorithm:digest</c>.</summary>
    /// <returns>The canonical reference text.</returns>
    public override string ToString() => $"{RegistryAndRepository}@{Algorithm}:{Digest}";

    private static string ToLowerAscii(string value) =>
        string.Create(
            value.Length,
            value,
            static (destination, source) =>
            {
                for (var index = 0; index < source.Length; index++)
                {
                    var character = source[index];
                    destination[index] = character is >= 'A' and <= 'F'
                        ? (char)(character + ('a' - 'A'))
                        : character;
                }
            });

    [GeneratedRegex(
        @"\A(?<name>[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*(?::[0-9]{1,5})?/[a-z0-9]+(?:(?:__|[._]|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:__|[._]|-+)[a-z0-9]+)*)*)@sha256:(?<digest>[0-9a-fA-F]{64})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex DigestReferencePattern();
}
