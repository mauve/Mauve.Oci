# Mauve.Oci

`Mauve.Oci` is a .NET library for pulling OCI images by digest from a registry.
It validates references and digests, resolves and verifies manifests, parses
image configuration, and runs an anonymous pull-only Bearer exchange. It
depends only on the BCL. Pair it with `Mauve.Oci.Storage` to pull into a
`Mauve.Storage` store.

The requirements are in
[FEAT-22](https://github.com/mauve/Mauve.Oci/blob/main/docs/Requirements/FEAT-22-Mauve-Oci.md).
The design decisions are in
[ADR-0001](https://github.com/mauve/Mauve.Oci/blob/main/docs/Architecture/ADR-0001-reusable-oci-client.md).
Diagnostic codes use the `MO-OCI-NNNN` prefix and are listed in
[ERROR_CODES.md](https://github.com/mauve/Mauve.Oci/blob/main/docs/ERROR_CODES.md).

## Resolve an image

```csharp
using Mauve.Oci;

using var transport = new OciRegistryTransport(TimeSpan.FromSeconds(30));
var session = new OciAnonymousPullSession(
    transport,
    "registry.example/team/app",
    static realm => realm.Host == "auth.registry.example");

var (manifest, configuration) = await session.ResolveImageMetadataAsync(
    "sha256:" + new string('a', 64), OciPlatform.LinuxAmd64, cancellationToken);
```

The realm predicate decides which token services may receive a request. Resolve
returns only after the root and selected manifest digests, the descriptor sizes,
the media types and the configuration digest verified. No layer is downloaded.

## Pull into storage

`Mauve.Oci.Storage` adds `OciAnonymousImagePuller.PullAsync`, which downloads
each layer by its verified descriptor, publishes verified blobs to a
`Mauve.Storage` store and unpacks the layers with the strict policy. The caller
owns the session, the lease, realm and network policy, and deadlines.

## Safety

- References and digests are validated before any network request.
- Manifests never redirect; blobs follow at most three safe public HTTPS
  redirects, and the Bearer token stays on the registry origin.
- Tokens are not cached; there is no credentialed authentication, retry or push.
