using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Mauve.Oci;

public sealed partial record OciImageReference(string RegistryAndRepository, string Algorithm, string Digest)
{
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
