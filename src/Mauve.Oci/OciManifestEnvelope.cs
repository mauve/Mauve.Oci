namespace Mauve.Oci;

internal sealed record OciManifestEnvelope
{
    public required int SchemaVersion { get; init; }
    public required string MediaType { get; init; }
    public OciDescriptorEnvelope? Config { get; init; }
    public OciDescriptorEnvelope?[]? Layers { get; init; }
    public OciDescriptorEnvelope?[]? Manifests { get; init; }
}
