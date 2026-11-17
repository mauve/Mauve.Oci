using System.Text.Json;

namespace Mauve.Oci;

public sealed class OciManifest
{
    public const string ImageManifestMediaType = "application/vnd.oci.image.manifest.v1+json";
    public const string DockerManifestMediaType = "application/vnd.docker.distribution.manifest.v2+json";
    public const string ImageIndexMediaType = "application/vnd.oci.image.index.v1+json";
    public const string DockerManifestListMediaType = "application/vnd.docker.distribution.manifest.list.v2+json";
    public const int MaximumBytes = 4 * 1024 * 1024;
    private readonly OciManifestEnvelope _envelope;

    private OciManifest(OciManifestEnvelope envelope)
    {
        _envelope = envelope;
    }

    public bool IsIndex => _envelope.MediaType is ImageIndexMediaType or DockerManifestListMediaType;

    public string MediaType => _envelope.MediaType;

    /// <summary>Parses bounded manifest bytes; callers must verify their digest and descriptor size separately.</summary>
    public static OciManifest Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length is 0 or > MaximumBytes)
        {
            throw new InvalidDataException("OCI manifest was empty or exceeded the size limit.");
        }

        var envelope = JsonSerializer.Deserialize(json, OciJsonContext.Strict.OciManifestEnvelope)
            ?? throw new JsonException("OCI manifest cannot be null.");
        if (envelope.SchemaVersion != 2 ||
            envelope.MediaType is not (ImageManifestMediaType or DockerManifestMediaType or
                ImageIndexMediaType or DockerManifestListMediaType))
        {
            throw new InvalidDataException("OCI manifest schema or media type was unsupported.");
        }

        return new OciManifest(envelope);
    }

    public OciDescriptor SelectPlatform(OciPlatform platform)
    {
        if (!IsIndex || _envelope.Manifests is null)
        {
            throw new InvalidDataException("OCI image index omitted manifests.");
        }

        if (_envelope.Manifests.Any(static descriptor => descriptor is null))
        {
            throw new InvalidDataException("OCI image index contained a null descriptor.");
        }

        var architecture = platform switch
        {
            OciPlatform.LinuxAmd64 => "amd64",
            OciPlatform.LinuxArm64 => "arm64",
            _ => throw new ArgumentOutOfRangeException(nameof(platform))
        };
        var matches = _envelope.Manifests.Where(
            descriptor => descriptor?.Platform is
            {
                Os: "linux",
                Architecture: var candidate
            } && candidate == architecture).ToArray();
        if (matches.Length != 1)
        {
            throw new InvalidDataException("OCI image index must contain exactly one matching Linux platform.");
        }

        return ToDescriptor(matches[0]);
    }

    public (OciDescriptor Config, IReadOnlyList<OciDescriptor> Layers) GetImageDescriptors()
    {
        if (IsIndex || _envelope.Config is null || _envelope.Layers is not { Length: > 0 } layers)
        {
            throw new InvalidDataException("OCI image manifest omitted its config or layers.");
        }

        return (ToDescriptor(_envelope.Config), Array.AsReadOnly(layers.Select(ToDescriptor).ToArray()));
    }

    private static OciDescriptor ToDescriptor(OciDescriptorEnvelope? descriptor)
    {
        if (descriptor is null || string.IsNullOrWhiteSpace(descriptor.MediaType) || descriptor.Size < 0)
        {
            throw new InvalidDataException("OCI descriptor was invalid.");
        }

        var digest = descriptor.Digest ?? string.Empty;
        OciDigest.Validate(digest);
        return new OciDescriptor(descriptor.MediaType, digest, descriptor.Size);
    }
}
