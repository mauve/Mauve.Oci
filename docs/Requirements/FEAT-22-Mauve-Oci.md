# FEAT-22: Mauve.Oci reusable OCI registry client

## Status

`Mauve.Oci` and `Mauve.Oci.Storage` are **PARTIAL**. Digest-pinned reference
parsing, SHA-256 digest validation and verification, bounded manifest and index
resolution, image configuration parsing, the anonymous Bearer session with
confined redirects, the address-checked transport, the verified blob transfer
into `Mauve.Storage`, and the strict anonymous image pull (with the optional
ownership-preserving overload) are **IMPLEMENTED** and covered by portable
offline tests that use an in-memory registry. Pulls from a live registry,
pulls into a mapped user namespace on a real store, and appliance use are
**PROTECTED/ENVIRONMENT-GATED**; they are exercised by Mauve.Fleet and
Mauve.Build and are not evidence for this repository. Credentialed
authentication, token caching, retries, resumable transfers, mapping the image
configuration to a runtime configuration, and pushing images are **PLANNED**
and not implemented.

## Capability

Two .NET libraries pull OCI images by digest. `Mauve.Oci` has no dependencies
beyond the BCL: it parses and validates image references and digests, resolves
manifests and indexes for `linux/amd64` or `linux/arm64`, parses image
configurations, runs the anonymous Bearer token exchange for a caller-authorized
realm, and sends requests over a single-attempt HTTPS transport that can pin
each connection to a caller-approved address. `Mauve.Oci.Storage` pulls the
verified blobs into a `Mauve.Storage` store and unpacks the layers into a
chain-addressed snapshot.

## Context

TLS authenticates an allowed endpoint but does not establish image identity.
Manifest and index selection, descriptor digest and size, redirect policy, blob
publication, diff IDs, and archive paths are therefore independent checks.
Registry credentials are repository pull-only and never cross an origin. The
client was extracted from Mauve.Fleet, which keeps its own copy until it
migrates to the published packages. `Mauve.Oci` never references a
`Mauve.Fleet*` or `Mauve.Build*` project or package
([ADR-0001](../Architecture/ADR-0001-reusable-oci-client.md)).

## Requirements

### FEAT-22-001 - Digest-pinned references and bounded manifest resolution

`Mauve.Oci` MUST accept only canonical `sha256` digests and registry/repository
names that match the reference grammar, and directly constructed references MUST
pass the same validation before any network request. Manifest parsing MUST
reject duplicate JSON properties and nesting deeper than 32. Index resolution
MUST select exactly one `linux/amd64` or `linux/arm64` manifest. The resolver
MUST independently verify the root and selected manifest digests and descriptor
size, reject unsupported selected media types, and require the selected
manifest's media type to match its descriptor. Blob redirect targets MUST be
HTTPS without user information, fragments, IP literals or non-default ports,
and the registry Bearer credential MUST be allowed only on the registry origin.
The transport MAY accept an address-checked connector that resolves each new
connection once and connects to a caller-approved address; TLS hostname and
certificate validation remain in force.

**Acceptance:** offline tests cover direct manifests, both index platforms,
digest, size and media-type failures, no configuration or layer request after a
mismatch, and relative, same-origin and cross-origin redirect targets.

**Security:** automatic redirects are disabled, manifest redirects are
prohibited, and an unverified manifest is never used to select content.

### FEAT-22-002 - Bounded image configuration parsing

`OciImageConfig` MUST accept at most 1 MiB of JSON and 128 expected layers,
reject duplicate properties and excessive nesting, require the requested Linux
architecture, and require `rootfs` type `layers` with exactly one canonical
SHA-256 diff ID per expected layer. The ordered result MUST be immutable. It
MUST expose bounded raw `Env` entries and `WorkingDir`, rejecting malformed
types, NUL characters and excessive lengths or counts. The caller MUST verify
the configuration descriptor's digest and size against the same bytes first.

**Acceptance:** tests cover both platforms, ordered diff IDs, invalid platforms,
missing or malformed `rootfs`, invalid digests, duplicate properties, nesting,
layer-count mismatch and the size limit.

**Security:** an unbounded or ambiguous configuration cannot reach a consumer.

### FEAT-22-003 - Anonymous registry request session

`OciAnonymousPullSession` MUST provide digest-addressed manifest and blob
requests. An unauthorized response MAY trigger one anonymous Bearer exchange
with the exact repository pull scope and a caller-authorized HTTPS realm. It
MUST prohibit manifest redirects, follow at most three safe blob redirects, and
send the exchanged credential only to the original registry origin. Tokens are
not cached; each request starts unauthenticated and permits at most one
exchange. The caller MAY set a positive token response limit, a token-exchange
deadline and a per-metadata-request deadline. Composed operations MUST bound
each response to 4 MiB and verify digest, size and media type. Image metadata
resolution MUST accept at most 128 layers, bound the configuration to 1 MiB and
verify it, and download no layer.

**Acceptance:** offline tests cover the challenge exchange, trusted realm and
exact scope, redirect limits and credential confinement, response disposal,
oversized and stalled token and metadata bodies, caller cancellation, and
invalid inputs.

**Security:** an untrusted realm or scope cannot receive a token request, and a
Bearer credential cannot reach a different origin.

### FEAT-22-004 - Verified blob transfer into storage

`OciBlobStorePuller` MUST accept only canonical SHA-256 descriptors within a
caller-selected positive limit of at most 8 GiB, protect and reverify cached
content before reuse, and for a missing blob check the response status and any
`Content-Length`, stream into the storage ingest area, and publish only after
exact size and digest verification. It MUST reverify the stored object,
including when another writer publishes the same digest concurrently.

**Acceptance:** offline tests cover authenticated redirected transfer, verified
cache reuse, corrupt stored content, malformed and oversized responses and
cancellation without a published blob.

**Security:** unverified, truncated or oversized content is never visible under
a digest name.

### FEAT-22-005 - Anonymous strict image pull

`OciAnonymousImagePuller` MUST resolve and verify image metadata, reject
unsupported layer media types and layers over the strict compressed limit before
any layer download, download each blob by its verified descriptor, unpack the
ordered layers with `OciUnpackPolicy.Strict` and mandatory diff-ID verification,
and return the verified metadata and leased chain snapshot only after every
layer succeeds. A caller MAY set a separate per-layer deadline.

**Acceptance:** tests cover a verified pull, warm reuse of blob and chain,
invalid layers leaving no committed snapshot, stalled layers, and pre-cancelled
pulls making no request.

**Security:** a failed layer publishes no partial snapshot, and strict path,
mode and special-file checks always apply.

### FEAT-22-006 - Bounded ownership-preserving pull

The anonymous puller MAY expose an explicit ID-shift overload that preserves
image ownership while keeping every other strict check. It MUST reject an empty
range, overflow or a range containing the reserved ID before any registry
request. Image UIDs and GIDs outside the range MUST fail during unpack. Default
overloads MUST continue to squash ownership, and a chain snapshot unpacked under
another ownership policy MUST fail closed rather than be reused.

**Acceptance:** tests reject invalid shifts before any request or snapshot
publication.

**Security:** the ownership choice does not weaken any other strict check.

### FEAT-22-007 - Separate product root and dependency direction

`Mauve.Oci` MUST depend only on the BCL. `Mauve.Oci.Storage` MAY additionally
depend on `Mauve.Oci`, `Mauve.Storage` and `Mauve.Storage.Oci`. Neither package
nor their tests MUST reference a `Mauve.Fleet*` or `Mauve.Build*` project or
package. Storage dependencies MUST be consumed as published packages.

**Acceptance:** the repository restores and builds with no Fleet package, and
the packed packages declare exactly the documented dependencies.

**Security:** the reusable client cannot silently acquire appliance policy,
secrets handling or diagnostics.

## Metrics Impact

**Instruments:** none - the libraries emit no metrics and perform no logging.
Consumers instrument pulls themselves.

**Tags:** none.

**Emission points:** none.

**Privacy:** the libraries emit no telemetry, so no registry name, digest or
token can leak through this repository.

**Dashboards:** none.

**Tests:** none; the absence of instruments needs no test.

## Verification

Portable tests in `tests/Mauve.Oci.Tests` run offline against
`Mauve.Oci.TestSupport.OciTestRegistry`, an in-memory registry for one HTTPS
origin and repository that opens no sockets. They do not model every real
registry behavior, and they are not evidence of a live-registry pull. Storage
tests use an unprivileged reflink store with the copy fallback. Pulls against
live registries, mapped user namespaces and appliances are covered in the
Mauve.Fleet and Mauve.Build repositories and are not evidence here. The
`verify-packages` script packs all three packages and restores them from a local feed
in a fresh consumer. Declarative checks that tests do not cover are in
`scripts/verify.sh`.

## Diagrams

### Placement

```mermaid
flowchart LR
    CONSUMER["Consumer application"] --> OCS["Mauve.Oci.Storage<br/>OciAnonymousImagePuller"]
    OCS --> OCI["Mauve.Oci<br/>session, resolver, transport"]
    OCS --> STO["Mauve.Storage / Mauve.Storage.Oci"]
    OCI -->|"HTTPS"| REG["OCI registry"]
    OCI -.->|"no reference"| NOFLEET["Mauve.Fleet* / Mauve.Build*"]
```

### Anonymous pull sequence

```mermaid
sequenceDiagram
    participant C as Caller
    participant P as OciAnonymousImagePuller
    participant S as OciAnonymousPullSession
    participant R as Registry
    participant L as OciLayerStore
    C->>P: PullAsync(session, digest, platform, layers, lease)
    P->>S: ResolveImageMetadataAsync
    S->>R: GET manifest (401, one token exchange, retry)
    S->>R: GET config
    S-->>P: verified metadata
    loop each layer
        P->>S: GetAsync(blob)
        S->>R: GET blob (at most three safe redirects)
        P->>P: verify size and digest, publish blob
    end
    P->>L: UnpackAsync(strict, diff IDs)
    P-->>C: metadata and leased chain snapshot
```
