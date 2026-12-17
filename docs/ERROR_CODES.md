# Mauve.Oci diagnostic codes

Every visible Mauve.Oci warning or error carries a stable `MO-OCI-NNNN` code.
Codes `01xx` are emitted by the repository's build and verification scripts.
Codes are never reused.

## Library exceptions

The libraries do not log and do not define runtime codes. They fail closed with
standard .NET exceptions, which consumers map to their own diagnostics:

| Exception | Meaning |
| --- | --- |
| `ArgumentException`, `ArgumentOutOfRangeException`, `FormatException` | A reference, digest, redirect target, deadline, limit or ID shift was invalid; raised before any network request or publication. |
| `InvalidDataException` | Registry content was malformed, oversized, unsupported, or did not match its descriptor size or digest. Nothing was published. |
| `JsonException` | A manifest or configuration had duplicate properties, excessive nesting or invalid structure. |
| `TimeoutException` | A caller-set token, metadata or blob deadline elapsed. |
| `OperationCanceledException` | The caller cancelled the operation. Nothing was published. |
| `StorageException` | `Mauve.Storage` rejected a layer or digest; see the Mauve.Storage diagnostic codes. |

## Build and verification diagnostics

| Code | Severity | Requirement | Meaning | Operator action |
| --- | --- | --- | --- | --- |
| `MO-OCI-0102` | Error | FEAT-22-007 | A required command is missing for a repository verification script. | Install the listed commands and rerun the script. |
