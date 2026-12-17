namespace Mauve.Oci.Tests;

internal sealed class DelegateHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = handler(request);
        response.RequestMessage ??= request;
        return Task.FromResult(response);
    }
}
