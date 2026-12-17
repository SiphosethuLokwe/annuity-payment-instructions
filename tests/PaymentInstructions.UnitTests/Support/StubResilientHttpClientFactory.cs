using PaymentInstructions.Application.HttpService.Interfaces;

namespace PaymentInstructions.UnitTests.Support;

/// <summary>
/// A resilient client factory with no pipeline: every client sends straight to the stub handler. Records which names
/// were asked for, so a test can see a client was taken per request.
/// </summary>
internal sealed class StubResilientHttpClientFactory(StubHttpHandler handler, Uri? baseAddress = null) : IResilientHttpClientFactory
{
    public List<string> Created { get; } = [];

    public IResilientHttpClient Create(string name)
    {
        Created.Add(name);
        return new Client(new HttpClient(handler, disposeHandler: false) { BaseAddress = baseAddress });
    }

    private sealed class Client(HttpClient http) : IResilientHttpClient
    {
        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            http.SendAsync(request, cancellationToken);
    }
}
