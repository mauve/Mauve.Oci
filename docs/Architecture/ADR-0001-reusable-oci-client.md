# ADR-0001: Reusable OCI client boundary

**Status:** Accepted

> This decision was first recorded as ADR-0024 in Mauve.Fleet and moved with
> `Mauve.Oci` into its own repository. References to Fleet describe its original
> consumer; Fleet-side adoption is tracked in the Mauve.Fleet repository.

## Context

Mauve.Build and Mauve.Fleet both need digest-pinned OCI pulls without depending
on each other's product types. Fleet's distribution client combined registry
protocol handling with its configuration, credentials, metrics and diagnostics.

## Decision

1. **Separate product root.** `Mauve.Oci` holds registry protocol primitives and
   depends only on the BCL. `Mauve.Oci.Storage` adapts them to `Mauve.Storage`.
   Neither references `Mauve.Fleet*` or `Mauve.Build*`; consumers keep adapters
   for their own contracts and metrics.
2. **Caller-owned policy.** The token exchange requires a caller-supplied
   realm-trust predicate, checks the exact repository pull scope, and bounds the
   response. The caller owns realm and network policy, deadlines, credential
   redaction, retries and expiry. The transport follows no redirects.
3. **Address-checked connections.** `OciAddressCheckedConnector` resolves each
   new connection once, applies the caller's address predicate to each candidate
   and connects directly to an approved address. TLS hostname verification stays
   with the HTTP handler.
4. **Verify before trusting.** The resolver verifies manifest digests and the
   selected descriptor size and media type against private copies of the bytes.
   The configuration parser requires prior digest and size verification by its
   caller. Blobs are published to storage only after exact size and digest
   verification.
5. **Credentials stay on the origin.** Redirect targets must be credential-free
   public HTTPS targets, and the registry Bearer credential is never sent to
   another origin. Tokens are not cached.
6. **No execution mapping.** Image configuration is parsed into bounded raw
   values; mapping it to a runtime configuration is **PLANNED** and left to
   consumers.

## Consequences

Consumers pin a package version instead of copying protocol code. Anonymous
pull-only access is the only authentication mode until credentialed pulls are
specified, and live registry behavior is validated by consumers' own lanes.
