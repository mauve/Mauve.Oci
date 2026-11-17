namespace Mauve.Oci.TestSupport;

public sealed record OciTestRequest(OciRegistryRequestKind Kind, string Digest);
