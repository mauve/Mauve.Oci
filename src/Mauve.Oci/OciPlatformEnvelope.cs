namespace Mauve.Oci;

internal sealed record OciPlatformEnvelope
{
    public required string Architecture { get; init; }
    public required string Os { get; init; }
}
