# Mauve.Oci features

This guide is the feature overview for Mauve.Oci. Each section names the owning
requirement in [FEAT-22](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/Requirements/FEAT-22-Mauve-Oci.md) and its
evidence status. **IMPLEMENTED** items are covered by portable offline tests;
**PROTECTED/ENVIRONMENT-GATED** items are evidence only where the consumer's
lane ran; **PLANNED** items do not exist yet. Per-requirement evidence is in
[docs/validation-gaps.md](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/validation-gaps.md). Installation is described in
the [README](index.md#packages); diagnostics are in
[ERROR_CODES.md](docs/ERROR_CODES.md).

## Parse references and verify digests

`OciImageReference.TryParse` accepts only `registry/repository@sha256:<hex>`
and validates the registry and repository grammar before any network request.
`OciDigest.Validate` and `OciDigest.Verify` check canonical SHA-256 digests
(FEAT-22-001). **IMPLEMENTED.**

```csharp
using Mauve.Oci;

if (OciImageReference.TryParse(
        "registry.example/team/app@sha256:" + new string('a', 64), out var reference))
{
    Console.WriteLine(reference.RegistryAndRepository);
}
```

## Resolve manifests

`OciManifestResolver` selects one `linux/amd64` or `linux/arm64` manifest from
an index and verifies the root and selected manifest digests, descriptor size
and media type. Parsing rejects duplicate JSON properties and deep nesting
(FEAT-22-001). **IMPLEMENTED.**

## Parse image configuration

`OciImageConfig.Parse` bounds the configuration to 1 MiB and 128 layers,
requires the requested architecture and one canonical diff ID per layer, and
exposes bounded raw `Env` and `WorkingDir` values (FEAT-22-002). Mapping the
configuration to a runtime configuration is **PLANNED**. Parsing is
**IMPLEMENTED.**

## Authenticate anonymously

`OciAnonymousPullSession` performs at most one anonymous Bearer exchange per
request, with the exact repository pull scope and a realm your predicate
authorizes. Redirects are confined: manifests never redirect, blobs follow at
most three safe redirects, and the token stays on the registry origin
(FEAT-22-003). Credentialed authentication and token caching are **PLANNED**.
The anonymous session is **IMPLEMENTED.**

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

## Pin connections to approved addresses

`OciAddressCheckedConnector` resolves each new connection once and connects
only to addresses your predicate approves, while the HTTPS handler keeps TLS
hostname and certificate validation (FEAT-22-001). **IMPLEMENTED.**

## Pull into storage

`OciBlobStorePuller` streams a blob into a `Mauve.Storage` store and publishes
it only after exact size and digest verification (FEAT-22-004).
`OciAnonymousImagePuller` verifies metadata, downloads each layer, unpacks the
layers with the strict policy and diff-ID verification, and returns the leased
chain snapshot (FEAT-22-005). An ID-shift overload preserves ownership within a
range you choose (FEAT-22-006). **IMPLEMENTED.**

```csharp
using Mauve.Oci;
using Mauve.Oci.Storage;

var pulled = await OciAnonymousImagePuller.PullAsync(
    session, rootDigest, OciPlatform.LinuxAmd64, layerStore, lease, cancellationToken);
```

## Test against an in-memory registry

`Mauve.Oci.TestSupport` is a test-support package (reference it only from test
projects). Its `OciTestRegistry` serves configured digest-addressed responses
for one HTTPS origin without opening a socket.

## Known limits

- Linux only. Anonymous pull-only access is the only authentication mode.
- No retries, resumable transfers, token caching or image push.
- The caller owns realm trust, address policy, overall deadlines and the
  storage lease; the libraries do not infer them.
- Live registries and mapped user namespaces are validated by consumers, not by
  this repository's tests.
