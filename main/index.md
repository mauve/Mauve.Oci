# Mauve.Oci

`Mauve.Oci` is a Native AOT-compatible .NET library for pulling OCI images by
digest. It parses and validates image references and digests, resolves
manifests and indexes for `linux/amd64` and `linux/arm64`, runs the anonymous
pull-only Bearer exchange for a realm you authorize, and verifies every
descriptor while streaming. `Mauve.Oci.Storage` pulls the verified blobs into a
[Mauve.Storage](https://github.com/mauve/Mauve.Storage) store and unpacks the
layers. It needs no container engine.

- Documentation: <https://mauve.github.io/Mauve.Oci/latest/>
- Feature overview: [FEATURES.md](FEATURES.md)
- Changelog: [CHANGELOG.md](CHANGELOG.md)
- Diagnostic codes: [docs/ERROR_CODES.md](docs/ERROR_CODES.md)
- Requirements: [FEAT-22](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/Requirements/FEAT-22-Mauve-Oci.md)

## Packages

| Package | Contents |
|---|---|
| [`Mauve.Oci`](https://www.nuget.org/packages/Mauve.Oci) | References, digests, manifest resolution, image configuration, anonymous session, transport |
| [`Mauve.Oci.Storage`](https://www.nuget.org/packages/Mauve.Oci.Storage) | Verified blob transfer and strict image pull into `Mauve.Storage` |
| [`Mauve.Oci.TestSupport`](https://www.nuget.org/packages/Mauve.Oci.TestSupport) | `OciTestRegistry`, an in-memory registry for offline tests of consumers |

```sh
dotnet add package Mauve.Oci
dotnet add package Mauve.Oci.Storage
```

Both target .NET 10 on Linux. `Mauve.Oci` depends only on the BCL.
`Mauve.Oci.Storage` also depends on `Mauve.Storage` and `Mauve.Storage.Oci`. The
[package README](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/src/Mauve.Oci/README.md) has examples.

## Build and test

The repository uses the .NET 11 SDK (`global.json`).

```sh
dotnet restore Mauve.Oci.slnx
dotnet build Mauve.Oci.slnx -c Release
dotnet test --solution Mauve.Oci.slnx -c Release --no-build
```

Tests run offline against an in-memory registry. Live-registry pulls are not
covered here; see [docs/validation-gaps.md](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/validation-gaps.md) and
[docs/validation-targets.md](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/validation-targets.md). Contributions: see
[CONTRIBUTING.md](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/CONTRIBUTING.md). Releases: see [docs/RELEASING.md](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/docs/RELEASING.md).

## License

MIT, see [LICENSE](https://github.com/mauve/Mauve.Oci/blob/b7a7f540aa1610fc8c27bb5d331940dea1e0add2/LICENSE).
