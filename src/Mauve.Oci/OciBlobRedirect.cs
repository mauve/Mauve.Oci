using System.Net;

namespace Mauve.Oci;

/// <summary>A validated blob redirect and whether it may receive the registry's Bearer credential.</summary>
public sealed class OciBlobRedirect
{
    private OciBlobRedirect(Uri target, bool allowRegistryBearer)
    {
        Target = target;
        AllowRegistryBearer = allowRegistryBearer;
    }

    /// <summary>The absolute HTTPS redirect target.</summary>
    public Uri Target { get; }

    /// <summary>Whether the target is the registry origin and may receive the registry Bearer credential.</summary>
    public bool AllowRegistryBearer { get; }

    /// <summary>
    /// Resolves a redirect under the Fleet public-HTTPS redirect policy. Callers must bound
    /// redirect count, enforce address policy when connecting, and dispose prior responses.
    /// </summary>
    public static OciBlobRedirect Resolve(Uri requestUri, Uri? location, Uri registryOrigin)
    {
        ArgumentNullException.ThrowIfNull(requestUri);
        ArgumentNullException.ThrowIfNull(registryOrigin);
        if (!IsHttpsWithoutUserInfo(requestUri) ||
            !IsHttpsWithoutUserInfo(registryOrigin) ||
            registryOrigin.AbsolutePath != "/" ||
            registryOrigin.Query.Length != 0)
        {
            throw new ArgumentException("OCI redirects require an HTTPS request and registry origin.");
        }

        var target = location is null
            ? null
            : location.IsAbsoluteUri ? location : new Uri(requestUri, location);
        if (target is null || !IsHttpsWithoutUserInfo(target) ||
            !target.IsDefaultPort ||
            string.Equals(target.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(target.Host, out _))
        {
            throw new InvalidDataException("OCI blob redirect target was unsafe.");
        }

        return new OciBlobRedirect(
            target,
            string.Equals(target.IdnHost, registryOrigin.IdnHost, StringComparison.OrdinalIgnoreCase) &&
            target.Port == registryOrigin.Port);
    }

    private static bool IsHttpsWithoutUserInfo(Uri uri) =>
        uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
}
