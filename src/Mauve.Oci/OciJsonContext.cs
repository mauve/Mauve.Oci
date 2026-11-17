using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mauve.Oci;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = false,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(RegistryTokenEnvelope))]
[JsonSerializable(typeof(OciManifestEnvelope))]
internal sealed partial class OciJsonContext : JsonSerializerContext
{
    public static OciJsonContext Strict { get; } = new(new JsonSerializerOptions
    {
        AllowDuplicateProperties = false,
        MaxDepth = 32,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });
}
