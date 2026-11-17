namespace Mauve.Oci;

internal sealed record OciDescriptorEnvelope
{
    public required string MediaType { get; init; }
    public required string Digest { get; init; }
    public required long Size { get; init; }
    public OciPlatformEnvelope? Platform { get; init; }
}
