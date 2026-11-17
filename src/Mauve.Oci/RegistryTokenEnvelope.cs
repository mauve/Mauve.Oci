using System.Text.Json.Serialization;

namespace Mauve.Oci;

internal sealed record RegistryTokenEnvelope
{
    public string? Token { get; init; }

    [JsonPropertyName("access_token")]
    public string? AccessToken { get; init; }

    [JsonPropertyName("expires_in")]
    public int? ExpiresIn { get; init; }
}
