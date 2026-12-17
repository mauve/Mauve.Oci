using System.Text;

namespace Mauve.Oci;

/// <summary>A parsed registry Bearer authentication challenge.</summary>
/// <param name="Realm">The token endpoint URI named by the challenge.</param>
/// <param name="Service">The service name to request a token for.</param>
/// <param name="Scope">The access scope to request a token for.</param>
public sealed record OciBearerChallenge(Uri Realm, string Service, string Scope)
{
    /// <summary>The maximum accepted challenge header size in UTF-8 bytes.</summary>
    public const int MaximumHeaderBytes = 4096;

    /// <summary>The maximum number of challenge parameters accepted.</summary>
    public const int MaximumParameters = 16;

    /// <summary>
    /// Builds the pull-token URI from this challenge. Existing query parameters must use
    /// unreserved ASCII characters and cannot duplicate or override service or scope.
    /// The caller must separately establish realm trust and the requested repository scope.
    /// </summary>
    public Uri CreateTokenUri()
    {
        if (Realm is null || !Realm.IsAbsoluteUri || Realm.Scheme != Uri.UriSchemeHttps ||
            Realm.UserInfo.Length != 0 || Realm.Fragment.Length != 0 ||
            string.IsNullOrWhiteSpace(Service) || Service.Any(char.IsControl) ||
            Scope is null || Scope.Any(char.IsControl) || !TryParsePullScope(Scope, out _) ||
            (long)Encoding.UTF8.GetByteCount(Realm.AbsoluteUri) +
            Encoding.UTF8.GetByteCount(Service) + Encoding.UTF8.GetByteCount(Scope) > MaximumHeaderBytes ||
            !HasSafeRealmQuery(Realm.Query))
        {
            throw new FormatException("OCI bearer challenge cannot form a safe pull-token URI.");
        }

        var separator = string.IsNullOrEmpty(Realm.Query) ? "?" : "&";
        return new Uri(
            Realm.AbsoluteUri +
            separator +
            "service=" + Uri.EscapeDataString(Service) +
            "&scope=" + Uri.EscapeDataString(Scope));
    }

    private static bool HasSafeRealmQuery(string query)
    {
        if (query.Length == 0)
        {
            return true;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in query[1..].Split('&'))
        {
            var separator = parameter.IndexOf('=', StringComparison.Ordinal);
            var name = separator < 0 ? parameter : parameter[..separator];
            var value = separator < 0 ? string.Empty : parameter[(separator + 1)..];
            if (name.Length == 0 ||
                !name.All(IsUnreservedQueryCharacter) ||
                !value.All(IsUnreservedQueryCharacter) ||
                name.Equals("scope", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("service", StringComparison.OrdinalIgnoreCase) ||
                !names.Add(name))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsUnreservedQueryCharacter(char value) =>
        value is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '.' or '_' or '~';

    /// <summary>Parses a <c>WWW-Authenticate</c> Bearer challenge header.</summary>
    /// <param name="header">The header value.</param>
    /// <returns>The parsed challenge.</returns>
    /// <exception cref="ArgumentException"><paramref name="header"/> is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidDataException">The header is oversized or malformed.</exception>
    public static OciBearerChallenge Parse(string header)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(header);
        if (Encoding.UTF8.GetByteCount(header) > MaximumHeaderBytes)
        {
            throw new FormatException("OCI bearer challenge exceeded its size limit.");
        }

        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Only OCI bearer challenges are supported.");
        }

        var parameters = ParseParameters(header[prefix.Length..]);
        if (!parameters.TryGetValue("realm", out var realmText) ||
            !Uri.TryCreate(realmText, UriKind.Absolute, out var realm) ||
            realm.Scheme != Uri.UriSchemeHttps ||
            realm.UserInfo.Length != 0 ||
            realm.Fragment.Length != 0 ||
            !HasSafeRealmQuery(realm.Query))
        {
            throw new FormatException("OCI bearer realm must be an absolute HTTPS URI.");
        }

        if (!parameters.TryGetValue("service", out var service) || string.IsNullOrWhiteSpace(service))
        {
            throw new FormatException("OCI bearer challenge is missing service.");
        }

        if (!parameters.TryGetValue("scope", out var scope) ||
            !TryParsePullScope(scope, out _))
        {
            throw new FormatException("OCI bearer challenge must request a repository pull scope.");
        }

        return new OciBearerChallenge(realm, service, scope);
    }

    private static bool TryParsePullScope(string scope, out string repository)
    {
        repository = string.Empty;
        const string prefix = "repository:";
        const string suffix = ":pull";
        if (!scope.StartsWith(prefix, StringComparison.Ordinal) ||
            !scope.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        repository = scope[prefix.Length..^suffix.Length];
        return repository.Length > 0 &&
               !repository.Contains(':', StringComparison.Ordinal) &&
               !repository.StartsWith('/') &&
               !repository.EndsWith('/');
    }

    private static Dictionary<string, string> ParseParameters(string value)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var position = 0;
        while (position < value.Length)
        {
            while (position < value.Length && (value[position] == ',' || char.IsWhiteSpace(value[position])))
            {
                position++;
            }

            var equals = value.IndexOf('=', position);
            if (equals <= position)
            {
                throw new FormatException("OCI bearer challenge parameter was malformed.");
            }

            var name = value[position..equals].Trim();
            if (name.Length == 0 || name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-'))
            {
                throw new FormatException("OCI bearer challenge parameter name was malformed.");
            }

            position = equals + 1;
            if (position >= value.Length || value[position] != '"')
            {
                throw new FormatException("OCI bearer challenge values must be quoted.");
            }

            position++;
            var end = value.IndexOf('"', position);
            if (end < 0)
            {
                throw new FormatException("OCI bearer challenge contained an unterminated value.");
            }

            var parameterValue = value[position..end];
            if (parameterValue.Contains('\\', StringComparison.Ordinal) ||
                parameterValue.Any(char.IsControl))
            {
                throw new FormatException("OCI bearer challenge contained unsafe characters.");
            }

            if (result.Count >= MaximumParameters)
            {
                throw new FormatException("OCI bearer challenge exceeded its parameter limit.");
            }

            if (!result.TryAdd(name, parameterValue))
            {
                throw new FormatException($"OCI bearer challenge repeated '{name}'.");
            }

            position = end + 1;
            while (position < value.Length && char.IsWhiteSpace(value[position]))
            {
                position++;
            }

            if (position < value.Length && value[position] != ',')
            {
                throw new FormatException("OCI bearer challenge parameters were not comma separated.");
            }
        }

        return result;
    }
}

/// <summary>A parsed registry Basic authentication challenge.</summary>
/// <param name="Realm">The realm named by the challenge.</param>
public sealed record OciBasicChallenge(string Realm)
{
    /// <summary>Parses a <c>WWW-Authenticate</c> Basic challenge header.</summary>
    /// <param name="header">The header value.</param>
    /// <returns>The parsed challenge.</returns>
    /// <exception cref="ArgumentException"><paramref name="header"/> is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidDataException">The header is oversized or malformed.</exception>
    public static OciBasicChallenge Parse(string header)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(header);
        if (Encoding.UTF8.GetByteCount(header) > OciBearerChallenge.MaximumHeaderBytes)
        {
            throw new FormatException("OCI basic challenge exceeded its size limit.");
        }

        const string prefix = "Basic ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Challenge was not Basic authentication.");
        }

        var parameter = header[prefix.Length..].Trim();
        const string realmPrefix = "realm=\"";
        if (!parameter.StartsWith(realmPrefix, StringComparison.OrdinalIgnoreCase) ||
            parameter[^1] != '"' ||
            parameter.Length <= realmPrefix.Length + 1)
        {
            throw new FormatException("Basic challenge must contain exactly one quoted realm.");
        }

        var realm = parameter[realmPrefix.Length..^1];
        if (realm.Contains('"', StringComparison.Ordinal) ||
            realm.Contains('\\', StringComparison.Ordinal) ||
            realm.Any(char.IsControl))
        {
            throw new FormatException("Basic challenge realm contained unsafe characters.");
        }

        return new OciBasicChallenge(realm);
    }
}
