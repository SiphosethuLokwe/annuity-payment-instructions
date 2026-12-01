using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Presentation.Api.Endpoints;

/// <summary>
/// Tests for the status API (<c>GET /api/v1/payment-instructions</c>...) against a fake read store: security,
/// response shapes and error codes.
/// </summary>
/// <remarks>
/// The service checks the token itself even though the gateway already does (defence in depth): wrong audience,
/// expired token or missing scope are refused here too.
/// </remarks>
public sealed class StatusEndpointsTests(StatusApiFactory factory) : IClassFixture<StatusApiFactory>
{
    private static readonly string KnownPath = $"/api/v1/payment-instructions/{FakeReadStore.KnownId}";

    [Fact]
    public async Task Get_NoToken_Returns401()
    {
        HttpResponseMessage response = await factory.CreateClient().GetAsync(KnownPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_TokenWithoutTheReadScope_Returns403()
    {
        HttpResponseMessage response = await Client(TestTokens.Create(TestTokens.StatusApiAudience, "payments.submit")).GetAsync(KnownPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// A token issued for the Payment Service can't be used on our API.
    /// </summary>
    [Fact]
    public async Task Get_TokenForAnotherAudience_Returns401()
    {
        HttpResponseMessage response = await Client(TestTokens.Create(TestTokens.PaymentServiceAudience, "payment-instructions.read")).GetAsync(KnownPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_ExpiredToken_Returns401()
    {
        HttpResponseMessage response = await Client(TestTokens.Create(TestTokens.StatusApiAudience, "payment-instructions.read", lifetime: TimeSpan.FromMinutes(-5))).GetAsync(KnownPath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_ValidToken_ReturnsTheLatestStatus()
    {
        PaymentInstructionView? view = await ReaderClient().GetFromJsonAsync<PaymentInstructionView>(KnownPath);

        Assert.NotNull(view);
        Assert.Equal("P-12345", view.Reference);
        Assert.Equal("Succeeded", view.Status);
        Assert.Equal(4, view.StatusVersion);
    }

    /// <summary>
    /// An unknown id returns 404 as a standard problem-details body.
    /// </summary>
    [Fact]
    public async Task Get_UnknownId_Returns404ProblemDetails()
    {
        HttpResponseMessage response = await ReaderClient().GetAsync($"/api/v1/payment-instructions/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task List_ByAnnuity_ReturnsItsInstructions()
    {
        List<PaymentInstructionView>? views = await ReaderClient().GetFromJsonAsync<List<PaymentInstructionView>>("/api/v1/payment-instructions?annuityId=ANN-100245");

        Assert.Equal("P-12345", Assert.Single(views!).Reference);
    }

    [Fact]
    public async Task List_WithoutAnnuityId_Returns400()
    {
        HttpResponseMessage response = await ReaderClient().GetAsync("/api/v1/payment-instructions");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task History_KnownId_ReturnsTheAuditTrail()
    {
        List<StatusHistoryEntry>? history = await ReaderClient().GetFromJsonAsync<List<StatusHistoryEntry>>($"{KnownPath}/history");

        Assert.Equal("Pending", Assert.Single(history!).ToStatus);
    }

    [Fact]
    public async Task HealthLive_NoToken_Returns200()
    {
        HttpResponseMessage response = await factory.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// A client with a valid token carrying the read scope.
    /// </summary>
    private HttpClient ReaderClient() => Client(TestTokens.Create(TestTokens.StatusApiAudience, "openid payment-instructions.read"));

    /// <summary>
    /// A client that sends the given bearer token.
    /// </summary>
    private HttpClient Client(string token)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
