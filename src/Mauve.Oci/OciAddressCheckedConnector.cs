using System.Net;
using System.Net.Sockets;

namespace Mauve.Oci;

/// <summary>
/// Resolves each connection once, applies a caller-owned address policy, and connects
/// directly to an approved address. This is not itself a registry or realm trust policy.
/// </summary>
public sealed class OciAddressCheckedConnector
{
    private const int MaximumAddresses = 256;
    private readonly Func<DnsEndPoint, IPAddress, bool> _isAllowed;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    /// <summary>Creates a connector that resolves hosts with DNS and connects only to addresses approved by the policy.</summary>
    /// <param name="isAllowed">Returns whether the resolved address may be used for the requested endpoint.</param>
    /// <exception cref="ArgumentNullException"><paramref name="isAllowed"/> is <see langword="null"/>.</exception>
    public OciAddressCheckedConnector(Func<DnsEndPoint, IPAddress, bool> isAllowed)
        : this(isAllowed, static (host, cancellationToken) => Dns.GetHostAddressesAsync(host, cancellationToken))
    {
    }

    internal OciAddressCheckedConnector(
        Func<DnsEndPoint, IPAddress, bool> isAllowed,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve)
    {
        _isAllowed = isAllowed ?? throw new ArgumentNullException(nameof(isAllowed));
        _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
    }

    /// <summary>
    /// Supplies a raw connected stream to <see cref="SocketsHttpHandler.ConnectCallback"/>.
    /// The handler retains responsibility for TLS hostname and certificate validation.
    /// The caller must keep its address policy valid for the transport's connection lifetime.
    /// </summary>
    public ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ConnectAsync(context.DnsEndPoint, cancellationToken);
    }

    internal async ValueTask<Stream> ConnectAsync(DnsEndPoint endpoint, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var addresses = await _resolve(endpoint.Host, cancellationToken).ConfigureAwait(false);
        if (addresses.Length > MaximumAddresses)
        {
            throw new InvalidDataException("OCI endpoint resolved to too many addresses.");
        }

        SocketException? lastFailure = null;
        foreach (var address in addresses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_isAllowed(endpoint, address))
            {
                continue;
            }

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, endpoint.Port), cancellationToken)
                    .ConfigureAwait(false);
                var stream = new NetworkStream(socket, ownsSocket: true);
                socket = null;
                return stream;
            }
            catch (SocketException exception)
            {
                lastFailure = exception;
            }
            finally
            {
                socket?.Dispose();
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (lastFailure is not null)
        {
            throw new IOException("OCI endpoint could not be connected.", lastFailure);
        }

        throw new InvalidDataException("OCI endpoint had no permitted addresses.");
    }
}
