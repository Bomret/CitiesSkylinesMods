namespace WorkshopUpload.Tests;

/// <summary>
/// An <see cref="HttpMessageHandler"/> whose protected <c>SendAsync</c> forwards to a public abstract method, so
/// NSubstitute can configure the response. The override is sealed, so the substitute does not intercept it.
/// </summary>
public abstract class StubHandler : HttpMessageHandler
{
    public abstract Task<HttpResponseMessage> Send(HttpRequestMessage request);

    protected sealed override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Send(request);
}
