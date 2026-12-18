namespace Mauve.Oci.TestSupport;

/// <summary>A request recorded by <see cref="OciTestRegistry"/>.</summary>
/// <param name="Kind">The kind of registry request.</param>
/// <param name="Digest">The requested digest.</param>
public sealed record OciTestRequest(OciRegistryRequestKind Kind, string Digest);
