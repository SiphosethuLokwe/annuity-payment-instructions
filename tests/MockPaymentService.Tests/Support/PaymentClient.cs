using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MockPaymentService.Tests.Support;

internal sealed class PaymentClient(HttpClient httpClient)
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotentReplayedHeader = "Idempotent-Replayed";
    public const string SubmitScope = "payments.submit";
    public const string ReadScope = "payments.read";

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

    public Task<HttpResponseMessage> SubmitAsync(string reference) =>
        SubmitAsync(reference, DefaultBody(reference));

    public Task<HttpResponseMessage> GetStatusAsync(string reference, string? token = null)
    {
        HttpRequestMessage request = new(HttpMethod.Get, $"/payments/{reference}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? TestTokens.Create(ReadScope));
        return httpClient.SendAsync(request);
    }

    public async Task EnqueueAsync(string mode, int count = 1)
    {
        using HttpResponseMessage response = await httpClient.PostAsJsonAsync("/admin/behaviour", new { mode, count });
        response.EnsureSuccessStatusCode();
    }

    public async Task<JsonArray> ListPaymentsAsync()
    {
        JsonNode? node = await httpClient.GetFromJsonAsync<JsonNode>("/admin/payments");
        return Assert.IsType<JsonArray>(node);
    }

    public async Task<JsonObject?> FindAdminPaymentAsync(string reference)
    {
        JsonArray payments = await ListPaymentsAsync();
        return payments.OfType<JsonObject>().SingleOrDefault(p => (string?)p["reference"] == reference);
    }

    public static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response)
    {
        JsonNode? node = await response.Content.ReadFromJsonAsync<JsonNode>(JsonSerializerOptions.Web);
        return Assert.IsType<JsonObject>(node);
    }
}
