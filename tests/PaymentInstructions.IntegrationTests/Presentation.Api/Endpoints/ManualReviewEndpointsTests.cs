using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Presentation.Api.Endpoints;

/// <summary>
/// Tests for <c>POST /api/v1/payment-instructions/{id}/review</c>, where an operator resolves an instruction in
/// ManualReview, against a real database.
/// </summary>
/// <remarks>
/// Covers security (review scope needed), the Resend and MarkSucceeded decisions, that the operator and reason are
/// audited, and the error codes: 400 bad input, 404 unknown id, 409 not in ManualReview.
/// </remarks>
[Collection(SqlServerTestGroup.Name)]
public sealed class ManualReviewEndpointsTests(SqlServerFixture sql) : IAsyncDisposable
{
    private const string ReviewScope = "payment-instructions.review";
    private const string ReadScope = "payment-instructions.read";
    private const string ConsoleClient = "operations-console";

    [Fact]
    public async Task Review_NoToken_Returns401()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();
        using HttpClient client = api.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Path(instruction), Body("Resend"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Least privilege: a client that can only read statuses can't make payment decisions.
    /// </summary>
    [Fact]
    public async Task Review_ReadScopeOnly_Returns403()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReadScope).PostAsJsonAsync(Path(instruction), Body("Resend"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// A Resend puts it back to Pending and the audit row records which client did it and why.
    /// </summary>
    [Fact]
    public async Task Review_Resend_ReturnsItToPendingAndAuditsTheOperatorAndReason()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body("Resend"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        PaymentInstructionView? view = await response.Content.ReadFromJsonAsync<PaymentInstructionView>();
        Assert.Equal("Pending", view!.Status);
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(_connectionString!);
        PaymentInstructionAudit last = await db.Audit.OrderByDescending(a => a.StatusVersion).FirstAsync();
        Assert.Equal(PaymentInstructionStatus.ManualReview, last.FromStatus);
        Assert.Equal(PaymentInstructionStatus.Pending, last.ToStatus);
        Assert.Equal($"operator:{ConsoleClient}", last.Actor);
        Assert.Contains("Provider confirmed it never arrived", last.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_MarkSucceeded_StoresThePaymentId()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body("MarkSucceeded", "PAY-889"));

        PaymentInstructionView? view = await response.Content.ReadFromJsonAsync<PaymentInstructionView>();
        Assert.Equal("Succeeded", view!.Status);
        Assert.Equal("PAY-889", view.ExternalPaymentId);
    }

    /// <summary>
    /// Marking it paid needs the provider's payment id as evidence; without one the request is refused and the status
    /// stays ManualReview.
    /// </summary>
    [Fact]
    public async Task Review_MarkSucceededWithoutAPaymentId_Returns400AndChangesNothing()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body("MarkSucceeded"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PaymentInstructionStatus.ManualReview, await StatusAsync(instruction));
    }

    /// <summary>
    /// An unknown decision, an empty reason or a number instead of a decision name is refused.
    /// </summary>
    [Theory]
    [InlineData("Delete", "a reason")]
    [InlineData("Resend", "")]
    [InlineData("2", "a reason")]
    public async Task Review_InvalidDecisionOrReason_Returns400(string decision, string reason)
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), new { decision, reason });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Only instructions in ManualReview can be decided on; anything else is a conflict and nothing changes.
    /// </summary>
    [Fact]
    public async Task Review_InstructionNotInManualReview_Returns409()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await InManualReviewAsync();
        await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body("Cancel"));

        HttpResponseMessage second = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body("Resend"));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(PaymentInstructionStatus.Cancelled, await StatusAsync(instruction));
    }

    [Fact]
    public async Task Review_UnknownInstruction_Returns404()
    {
        (ManualReviewApiFactory api, _) = await InManualReviewAsync();

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync($"/api/v1/payment-instructions/{Guid.NewGuid()}/review", Body("Resend"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private string? _connectionString;
    private ManualReviewApiFactory? _api;

    /// <summary>
    /// Shuts down the test host created by the test.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }
    }

    /// <summary>
    /// Creates a database with one instruction already in ManualReview (a 503 with a limit of 1 attempt), and starts
    /// the API on it.
    /// </summary>
    private async Task<(ManualReviewApiFactory Api, PaymentInstruction Instruction)> InManualReviewAsync()
    {
        _connectionString = await sql.CreateDatabaseAsync();
        PaymentInstruction instruction = Builders.Instruction();
        instruction.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        instruction.MarkSubmissionTransientFailure("HTTP_503", Builders.Now, Builders.Now, maxSubmissionAttempts: 1, "test");
        await using (PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(_connectionString))
        {
            db.PaymentInstructions.Add(instruction);
            await db.SaveChangesAsync();
        }

        _api = new ManualReviewApiFactory(_connectionString);
        return (_api, instruction);
    }

    /// <summary>
    /// Reads the instruction's status straight from the database, to check what was really saved.
    /// </summary>
    private async Task<PaymentInstructionStatus> StatusAsync(PaymentInstruction instruction)
    {
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(_connectionString!);
        return (await db.PaymentInstructions.AsNoTracking().SingleAsync(i => i.Id == instruction.Id)).Status;
    }

    /// <summary>
    /// An API client with a token for the operations console carrying the given scope.
    /// </summary>
    private static HttpClient Client(ManualReviewApiFactory api, string scope)
    {
        HttpClient client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create(TestTokens.StatusApiAudience, scope, ConsoleClient));
        return client;
    }

    /// <summary>
    /// The review URL for the instruction.
    /// </summary>
    private static string Path(PaymentInstruction instruction) => $"/api/v1/payment-instructions/{instruction.Id}/review";

    /// <summary>
    /// A review request body with the given decision and a fixed reason.
    /// </summary>
    private static object Body(string decision, string? externalPaymentId = null) =>
        new { decision, reason = "Provider confirmed it never arrived", externalPaymentId };
}
