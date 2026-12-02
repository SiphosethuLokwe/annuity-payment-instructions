using System.Net;

namespace PaymentInstructions.UnitTests.Support;

/// <summary>Answers each request from a queue of responders and records what was sent.</summary>
internal sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responders = new();

    /// <summary>
    /// Every request sent, so a test can count calls and check headers.
    /// </summary>
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>
    /// The body of each request sent, as text.
    /// </summary>
    public List<string> Bodies { get; } = [];

    /// <summary>
    /// Queues a response with this status and JSON body.
    /// </summary>
    public StubHttpHandler Respond(HttpStatusCode status, string json = "{}")
    {
        _responders.Enqueue((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") }));
        return this;
    }

    /// <summary>
    /// Queues a failure, for example "connection refused".
    /// </summary>
    public StubHttpHandler Throw(Exception exception)
    {
        _responders.Enqueue((_, _) => Task.FromException<HttpResponseMessage>(exception));
        return this;
    }

    /// <summary>
    /// Queues a request that never answers, to trigger the client's timeout.
    /// </summary>
    public StubHttpHandler Hang()
    {
        _responders.Enqueue(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        return this;
    }

    /// <summary>
    /// Records the request and its body, then answers with the next queued responder.
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
        return await _responders.Dequeue()(request, cancellationToken);
    }
}
