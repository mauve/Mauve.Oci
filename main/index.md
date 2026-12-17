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
- Requirements: [FEAT-22](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/docs/Requirements/FEAT-22-Mauve-Oci.md)

## Packages

| Package | Contents |
|---|---|
| [`Mauve.Oci`](https://www.nuget.org/packages/Mauve.Oci) | References, digests, manifest resolution, image configuration, anonymous session, transport |
| [`Mauve.Oci.Storage`](https://www.nuget.org/packages/Mauve.Oci.Storage) | Verified blob transfer and strict image pull into `Mauve.Storage` |

```sh
dotnet add package Mauve.Oci
dotnet add package Mauve.Oci.Storage
```

Both target .NET 10 on Linux. `Mauve.Oci` depends only on the BCL.
`Mauve.Oci.Storage` also depends on `Mauve.Storage` and `Mauve.Storage.Oci`. The
[package README](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/src/Mauve.Oci/README.md) has examples.

## Build and test

The repository uses the .NET 11 SDK (`global.json`).

```sh
dotnet restore Mauve.Oci.slnx
dotnet build Mauve.Oci.slnx -c Release
dotnet test --solution Mauve.Oci.slnx -c Release --no-build
```

Tests run offline against an in-memory registry. Live-registry pulls are not
covered here; see [docs/validation-gaps.md](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/docs/validation-gaps.md) and
[docs/validation-targets.md](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/docs/validation-targets.md). Contributions: see
[CONTRIBUTING.md](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/CONTRIBUTING.md). Releases: see [docs/RELEASING.md](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/docs/RELEASING.md).

## License

MIT, see [LICENSE](https://github.com/mauve/Mauve.Oci/blob/a68048ddc16b33c69ffe1a2c0d345decccd247f4/LICENSE).
