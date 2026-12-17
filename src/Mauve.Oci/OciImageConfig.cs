using System.Text.Json;

namespace Mauve.Oci;

/// <summary>Validated platform, layer identities, and selected runtime values from an OCI image configuration.</summary>
public sealed class OciImageConfig
{
    /// <summary>The maximum accepted configuration size in bytes.</summary>
    public const int MaximumBytes = 1024 * 1024;

    /// <summary>The maximum accepted number of layers.</summary>
    public const int MaximumLayers = 128;
    private const int MaximumEnvironmentEntries = 4096;
    private const int MaximumEnvironmentCharacters = 32768;
    private const int MaximumWorkingDirectoryCharacters = 4096;

    private OciImageConfig(OciPlatform platform, IReadOnlyList<string> diffIds, IReadOnlyList<string> environment, string workingDirectory)
    {
        Platform = platform;
        DiffIds = diffIds;
        Environment = environment;
        WorkingDirectory = workingDirectory;
    }

    /// <summary>The platform the configuration was validated against.</summary>
    public OciPlatform Platform { get; }

    /// <summary>The ordered uncompressed layer digests (diff IDs).</summary>
    public IReadOnlyList<string> DiffIds { get; }

    /// <summary>Ordered OCI environment entries, before consumer-specific validation or merging.</summary>
    public IReadOnlyList<string> Environment { get; }

    /// <summary>The OCI working directory, or an empty string when absent.</summary>
    public string WorkingDirectory { get; }

    /// <summary>
    /// Parses the platform and required layer identities. The caller must separately verify
    /// the configuration descriptor's digest and size against the same stable bytes
    /// before trusting the result.
    /// Environment entries and working directory are exposed as raw OCI values;
    /// interpreting and validating them for execution is the consumer's responsibility.
    /// </summary>
    public static OciImageConfig Parse(ReadOnlyMemory<byte> json, OciPlatform platform, int layerCount)
    {
        if (json.Length is 0 or > MaximumBytes)
        {
            throw new InvalidDataException("OCI image configuration was empty or exceeded the size limit.");
        }

        if (layerCount is < 0 or > MaximumLayers)
        {
            throw new ArgumentOutOfRangeException(nameof(layerCount));
        }

        var architecture = platform switch
        {
            OciPlatform.LinuxAmd64 => "amd64",
            OciPlatform.LinuxArm64 => "arm64",
            _ => throw new ArgumentOutOfRangeException(nameof(platform))
        };
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowDuplicateProperties = false,
            MaxDepth = 32
        });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !HasStringValue(root, "os", "linux") ||
            !HasStringValue(root, "architecture", architecture) ||
            !root.TryGetProperty("rootfs", out var rootFs) ||
            rootFs.ValueKind != JsonValueKind.Object ||
            !HasStringValue(rootFs, "type", "layers") ||
            !rootFs.TryGetProperty("diff_ids", out var diffIds) ||
            diffIds.ValueKind != JsonValueKind.Array ||
            diffIds.GetArrayLength() != layerCount)
        {
            throw new InvalidDataException("OCI image configuration platform or root filesystem is invalid.");
        }

        var ids = new string[layerCount];
        var index = 0;
        foreach (var item in diffIds.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } id)
            {
                throw new InvalidDataException("OCI image configuration contains an invalid diff ID.");
            }

            OciDigest.Validate(id);
            ids[index++] = id;
        }

        var (environment, workingDirectory) = ParseRuntimeValues(root);
        return new OciImageConfig(platform, Array.AsReadOnly(ids), environment, workingDirectory);
    }

    private static (IReadOnlyList<string> Environment, string WorkingDirectory) ParseRuntimeValues(JsonElement root)
    {
        if (!root.TryGetProperty("config", out var config) || config.ValueKind == JsonValueKind.Null)
        {
            return (Array.Empty<string>(), string.Empty);
        }

        if (config.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("OCI runtime configuration is invalid.");
        }

        var workingDirectory = string.Empty;
        if (config.TryGetProperty("WorkingDir", out var workdir) && workdir.ValueKind != JsonValueKind.Null)
        {
            if (workdir.ValueKind != JsonValueKind.String ||
                workdir.GetString() is not { } value || value.Length > MaximumWorkingDirectoryCharacters ||
                value.Contains('\0', StringComparison.Ordinal))
            {
                throw new InvalidDataException("OCI runtime working directory is invalid.");
            }

            workingDirectory = value;
        }

        if (!config.TryGetProperty("Env", out var env) || env.ValueKind == JsonValueKind.Null)
        {
            return (Array.Empty<string>(), workingDirectory);
        }

        if (env.ValueKind != JsonValueKind.Array || env.GetArrayLength() > MaximumEnvironmentEntries)
        {
            throw new InvalidDataException("OCI runtime environment is invalid.");
        }

        var entries = new string[env.GetArrayLength()];
        var index = 0;
        foreach (var item in env.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String ||
                item.GetString() is not { } value || value.Length > MaximumEnvironmentCharacters ||
                value.Contains('\0', StringComparison.Ordinal))
            {
                throw new InvalidDataException("OCI runtime environment entry is invalid.");
            }

            entries[index++] = value;
        }

        return (Array.AsReadOnly(entries), workingDirectory);
    }

    private static bool HasStringValue(JsonElement element, string property, string value) =>
        element.TryGetProperty(property, out var item) &&
        item.ValueKind == JsonValueKind.String &&
        string.Equals(item.GetString(), value, StringComparison.Ordinal);
}
