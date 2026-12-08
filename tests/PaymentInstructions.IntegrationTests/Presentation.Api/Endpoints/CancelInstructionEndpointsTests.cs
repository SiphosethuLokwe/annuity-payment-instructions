using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models.Queries;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.IntegrationTests.Support;

namespace PaymentInstructions.IntegrationTests.Presentation.Api.Endpoints;

/// <summary>
/// Tests for <c>POST /api/v1/payment-instructions/{id}/cancel</c>, where an operator cancels an instruction so it
/// can be corrected, against a real database.
/// </summary>
/// <remarks>
/// Covers security (review scope needed), that a Pending instruction is cancelled with the operator and reason
/// audited and the annuity freed for a corrected instruction, and the error codes: 400 no reason, 404 unknown id,
/// 409 for an instruction that may already have reached the Payment Service.
/// </remarks>
[Collection(SqlServerTestGroup.Name)]
public sealed class CancelInstructionEndpointsTests(SqlServerFixture sql) : IAsyncDisposable
{
    private const string ReviewScope = "payment-instructions.review";
    private const string ReadScope = "payment-instructions.read";
    private const string ConsoleClient = "operations-console";

    [Fact]
    public async Task Cancel_NoToken_Returns401()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(TestInstruction());
        using HttpClient client = api.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Path(instruction), Body());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Least privilege: a client that can only read statuses can't cancel payments.
    /// </summary>
    [Fact]
    public async Task Cancel_ReadScopeOnly_Returns403()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(TestInstruction());

        HttpResponseMessage response = await Client(api, ReadScope).PostAsJsonAsync(Path(instruction), Body());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(PaymentInstructionStatus.Pending, await StatusAsync(instruction));
    }

    /// <summary>
    /// The correction case: a Pending instruction is cancelled, the audit row records who and why, and the annuity no
    /// longer has a live instruction, so the corrected activation can create a new one (the filtered unique index
    /// allows a second instruction for the same annuity).
    /// </summary>
    [Fact]
    public async Task Cancel_Pending_CancelsAuditsTheOperatorAndFreesTheAnnuity()
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(TestInstruction());

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        PaymentInstructionView? view = await response.Content.ReadFromJsonAsync<PaymentInstructionView>();
        Assert.Equal("Cancelled", view!.Status);
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(_connectionString!);
        PaymentInstructionAudit last = await db.Audit.OrderByDescending(a => a.StatusVersion).FirstAsync();
        Assert.Equal(PaymentInstructionStatus.Pending, last.FromStatus);
        Assert.Equal(PaymentInstructionStatus.Cancelled, last.ToStatus);
        Assert.Equal($"operator:{ConsoleClient}", last.Actor);
        Assert.Contains("Amount corrected", last.Reason, StringComparison.Ordinal);

        db.PaymentInstructions.Add(Builders.Instruction(reference: "P-12346"));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// A Succeeded instruction can't be cancelled on our side alone: 202, CancelRequested, and the annuity stays held
    /// (the database refuses a second live instruction) until the Payment Service confirms.
    /// </summary>
    [Fact]
    public async Task Cancel_Succeeded_Returns202CancelRequestedAndTheAnnuityStaysHeld()
    {
        PaymentInstruction succeeded = TestInstruction();
        succeeded.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        succeeded.MarkSucceeded("PAY-889", Builders.Now, "test");
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(succeeded);

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(PaymentInstructionStatus.CancelRequested, await StatusAsync(instruction));
        await using PaymentInstructionsDbContext db = SqlServerFixture.CreateContext(_connectionString!);
        db.PaymentInstructions.Add(Builders.Instruction(reference: "P-12346"));
        await Assert.ThrowsAsync<DuplicateKeyException>(() => db.SaveChangesAsync());
    }

    /// <summary>
    /// Unknown may already have been paid: refused with 409, and nothing changes.
    /// </summary>
    [Fact]
    public async Task Cancel_Unknown_Returns409AndChangesNothing()
    {
        PaymentInstruction unknown = TestInstruction();
        unknown.ClaimForSubmission(Builders.Now, TimeSpan.FromSeconds(30), "test");
        unknown.MarkOutcomeUnknown("TIMEOUT", Builders.Now, Builders.Now, "test");
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(unknown);

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), Body());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(PaymentInstructionStatus.Unknown, await StatusAsync(instruction));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Cancel_WithoutAReason_Returns400(string reason)
    {
        (ManualReviewApiFactory api, PaymentInstruction instruction) = await WithInstructionAsync(TestInstruction());

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync(Path(instruction), new { reason });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(PaymentInstructionStatus.Pending, await StatusAsync(instruction));
    }

    [Fact]
    public async Task Cancel_UnknownInstruction_Returns404()
    {
        (ManualReviewApiFactory api, _) = await WithInstructionAsync(TestInstruction());

        HttpResponseMessage response = await Client(api, ReviewScope).PostAsJsonAsync($"/api/v1/payment-instructions/{Guid.NewGuid()}/cancel", Body());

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
    /// A Pending instruction for the test annuity.
    /// </summary>
    private static PaymentInstruction TestInstruction() => Builders.Instruction();

    /// <summary>
    /// Creates a database holding the given instruction, and starts the API on it.
    /// </summary>
    private async Task<(ManualReviewApiFactory Api, PaymentInstruction Instruction)> WithInstructionAsync(PaymentInstruction instruction)
    {
        _connectionString = await sql.CreateDatabaseAsync();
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
    /// The cancel URL for the instruction.
    /// </summary>
    private static string Path(PaymentInstruction instruction) => $"/api/v1/payment-instructions/{instruction.Id}/cancel";

    /// <summary>
    /// A cancel request body with a fixed reason.
    /// </summary>
    private static object Body() => new { reason = "Amount corrected by the annuity team" };
}
