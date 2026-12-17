namespace Mauve.Oci;

/// <summary>An OCI content descriptor.</summary>
/// <param name="MediaType">The content media type.</param>
/// <param name="Digest">The content digest, such as <c>sha256:...</c>.</param>
/// <param name="Size">The content size in bytes.</param>
public sealed record OciDescriptor(string MediaType, string Digest, long Size);
