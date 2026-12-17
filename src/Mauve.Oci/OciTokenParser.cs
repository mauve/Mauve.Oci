using System.Text.Json;

namespace Mauve.Oci;

/// <summary>Parses registry token endpoint responses.</summary>
public static class OciTokenParser
{
    /// <summary>
    /// Parses a registry token response and passes the token directly to the caller's credential factory.
    /// The caller owns credential redaction and must apply its own expiry policy.
    /// </summary>
    public static TResult Parse<TResult>(
        ReadOnlySpan<byte> utf8Json,
        DateTimeOffset now,
        Func<ReadOnlySpan<char>, DateTimeOffset?, TResult> createCredential)
    {
        ArgumentNullException.ThrowIfNull(createCredential);
        var envelope = JsonSerializer.Deserialize(utf8Json, OciJsonContext.Strict.RegistryTokenEnvelope)
            ?? throw new JsonException("Registry token response cannot be null.");
        var token = envelope.Token ?? envelope.AccessToken;
        if (string.IsNullOrWhiteSpace(token) ||
            (envelope.Token is not null && envelope.AccessToken is not null &&
             !string.Equals(envelope.Token, envelope.AccessToken, StringComparison.Ordinal)))
        {
            throw new JsonException("Registry token response must contain a nonempty, unambiguous token.");
        }

        DateTimeOffset? expiresAt = envelope.ExpiresIn is > 0 ? now.AddSeconds(envelope.ExpiresIn.Value) : null;
        return createCredential(token.AsSpan(), expiresAt);
    }
}
