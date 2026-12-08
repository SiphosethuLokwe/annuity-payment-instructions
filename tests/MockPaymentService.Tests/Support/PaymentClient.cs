using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MockPaymentService.Tests.Support;

/// <summary>
/// A small typed client for the mock's endpoints, so tests read as "submit P-12345" rather than raw HTTP.
/// </summary>
/// <remarks>
/// Adds a token with the right scope by default; tests pass their own token to check security.
/// </remarks>
internal sealed class PaymentClient(HttpClient httpClient)
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotentReplayedHeader = "Idempotent-Replayed";
    public const string SubmitScope = "payments.submit";
    public const string ReadScope = "payments.read";

    /// <summary>
    /// A valid payment body (ANN-100245, R18 500 monthly on the 25th). Tests change one field to test one rule.
    /// </summary>
    public static JsonObject DefaultBody(string reference = "P-12345") => new()
    {
        ["reference"] = reference,
        ["annuityId"] = "ANN-100245",
        ["amount"] = 18500.00m,
        ["currency"] = "ZAR",
        ["frequency"] = "MONTHLY",
        ["paymentDay"] = 25,
        ["bankAccountId"] = "BA-4598",
    };

    /// <summary>
    /// Posts a payment with the given key (none if null) and body. Uses a <c>payments.submit</c> token unless one is
    /// given.
    /// </summary>
    public Task<HttpResponseMessage> SubmitAsync(
        string? idempotencyKey,
        JsonObject body,
        string? token = null,
        CancellationToken cancellationToken = default)
    {
        HttpRequestMessage request = new(HttpMethod.Post, "/payments") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? TestTokens.Create(SubmitScope));
        if (idempotencyKey is not null)
        {
            request.Headers.Add(IdempotencyKeyHeader, idempotencyKey);
        }

        return httpClient.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Posts the default body, using the reference as the idempotency key, as our service does.
    /// </summary>
    public Task<HttpResponseMessage> SubmitAsync(string reference) =>
        SubmitAsync(reference, DefaultBody(reference));

    /// <summary>
    /// Asks for a payment's status, with a <c>payments.read</c> token unless one is given.
    /// </summary>
    public Task<HttpResponseMessage> GetStatusAsync(string reference, string? token = null)
    {
        HttpRequestMessage request = new(HttpMethod.Get, $"/payments/{reference}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? TestTokens.Create(ReadScope));
        return httpClient.SendAsync(request);
    }

    /// <summary>
    /// Asks the mock to cancel a payment, with a <c>payments.submit</c> token unless one is given.
    /// </summary>
    public Task<HttpResponseMessage> CancelAsync(string reference, string? token = null)
    {
        HttpRequestMessage request = new(HttpMethod.Post, $"/payments/{reference}/cancel");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? TestTokens.Create(SubmitScope));
        return httpClient.SendAsync(request);
    }

    /// <summary>
    /// Queues a failure mode (for example "unavailable") for the next <paramref name="count"/> requests.
    /// </summary>
    public async Task EnqueueAsync(string mode, int count = 1)
    {
        using HttpResponseMessage response = await httpClient.PostAsJsonAsync("/admin/behaviour", new { mode, count });
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Everything in the mock's ledger, from the admin endpoint.
    /// </summary>
    public async Task<JsonArray> ListPaymentsAsync()
    {
        JsonNode? node = await httpClient.GetFromJsonAsync<JsonNode>("/admin/payments");
        return Assert.IsType<JsonArray>(node);
    }

    /// <summary>
    /// The ledger entry for one reference, with its request and execution counts; null if none.
    /// </summary>
    public async Task<JsonObject?> FindAdminPaymentAsync(string reference)
    {
        JsonArray payments = await ListPaymentsAsync();
        return payments.OfType<JsonObject>().SingleOrDefault(p => (string?)p["reference"] == reference);
    }

    /// <summary>
    /// Reads a response body as a JSON object.
    /// </summary>
    public static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response)
    {
        JsonNode? node = await response.Content.ReadFromJsonAsync<JsonNode>(JsonSerializerOptions.Web);
        return Assert.IsType<JsonObject>(node);
    }
}
