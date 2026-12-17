using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Mauve.Oci;

/// <summary>Policy supplied by the consumer for one repository-scoped token exchange.</summary>
public sealed record OciTokenExchangePolicy(
    Uri RegistryOrigin,
    string Repository,
    Func<Uri, bool> IsTrustedRealm,
    int MaximumResponseBytes);

internal sealed class OciTokenStatusException : HttpRequestException
{
    public OciTokenStatusException()
    {
    }

    public OciTokenStatusException(string message)
        : base(message)
    {
    }

    public OciTokenStatusException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public OciTokenStatusException(HttpStatusCode statusCode)
        : base($"OCI token service returned HTTP {(int)statusCode}.", null, statusCode)
    {
    }
}

/// <summary>Single-attempt Bearer token exchange for a caller-authorized registry realm.</summary>
public static class OciTokenExchange
{
    /// <summary>The maximum accepted token response size in bytes.</summary>
    public const int MaximumResponseBytes = 1024 * 1024;

    /// <summary>
    /// Exchanges a validated, exact pull challenge. The caller must enforce its realm trust
    /// policy, apply a deadline, and supply a credential factory that redacts and applies
    /// the appropriate token expiry policy. Basic credentials are allowed only at the registry
    /// origin. The factory is never called on an unsuccessful or oversized response.
    /// </summary>
    public static async ValueTask<TResult> ExchangeAsync<TResult>(
        OciRegistryTransport transport,
        OciBearerChallenge challenge,
        OciTokenExchangePolicy policy,
        Func<AuthenticationHeaderValue?>? basicAuthorization,
        Func<DateTimeOffset> utcNow,
        Func<ReadOnlySpan<char>, DateTimeOffset?, TResult> createCredential,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.RegistryOrigin);
        ArgumentException.ThrowIfNullOrWhiteSpace(policy.Repository);
        ArgumentNullException.ThrowIfNull(policy.IsTrustedRealm);
        ArgumentNullException.ThrowIfNull(utcNow);
        ArgumentNullException.ThrowIfNull(createCredential);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(policy.MaximumResponseBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(policy.MaximumResponseBytes, MaximumResponseBytes);

        var registry = policy.RegistryOrigin;
        if (!registry.IsAbsoluteUri || registry.Scheme != Uri.UriSchemeHttps ||
            registry.UserInfo.Length != 0 || registry.AbsolutePath != "/" ||
            registry.Query.Length != 0 || registry.Fragment.Length != 0)
        {
            throw new ArgumentException("OCI token exchange requires an HTTPS registry origin.", nameof(policy));
        }

        var tokenUri = challenge.CreateTokenUri();
        if (challenge.Scope != $"repository:{policy.Repository}:pull")
        {
            throw new InvalidDataException("OCI token challenge scope did not match the requested repository.");
        }

        if (!policy.IsTrustedRealm(challenge.Realm))
        {
            throw new InvalidDataException("OCI token realm was not trusted by the caller.");
        }

        if (basicAuthorization is not null &&
            (!string.Equals(registry.IdnHost, challenge.Realm.IdnHost, StringComparison.OrdinalIgnoreCase) ||
             registry.Port != challenge.Realm.Port))
        {
            throw new InvalidDataException("OCI refused Basic authorization to a cross-origin token realm.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var response = await transport.GetAsync(
            tokenUri,
            OciRegistryRequestKind.Token,
            basicAuthorization is null ? null : () => GetBasicAuthorization(basicAuthorization),
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new OciTokenStatusException(response.StatusCode);
        }

        return await ReadTokenAsync(
            response.Content,
            policy.MaximumResponseBytes,
            utcNow,
            createCredential,
            cancellationToken).ConfigureAwait(false);
    }

    private static AuthenticationHeaderValue GetBasicAuthorization(Func<AuthenticationHeaderValue?> authorize)
    {
        var header = authorize();
        if (header is null || !string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("OCI token authorization must use Basic authentication.");
        }

        return header;
    }

    private static async ValueTask<TResult> ReadTokenAsync<TResult>(
        HttpContent content,
        int maximumBytes,
        Func<DateTimeOffset> utcNow,
        Func<ReadOnlySpan<char>, DateTimeOffset?, TResult> createCredential,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maximumBytes)
        {
            throw new InvalidDataException($"Protocol response exceeded {maximumBytes} bytes.");
        }

        using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[maximumBytes + 1];
        var length = 0;
        try
        {
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return OciTokenParser.Parse(buffer.AsSpan(0, length), utcNow(), createCredential);
                }

                length += read;
            }

            throw new InvalidDataException($"Protocol response exceeded {maximumBytes} bytes.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
