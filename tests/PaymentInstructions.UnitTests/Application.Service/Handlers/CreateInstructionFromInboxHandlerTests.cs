using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PaymentInstructions.Application.Events.V1.Consumed;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Application.Validators.V1;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Models;
using PaymentInstructions.Domain.Observability.Metrics;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.UnitTests.Fakes;

namespace PaymentInstructions.UnitTests.Application.Service.Handlers;

public sealed class CreateInstructionFromInboxHandlerTests
{
    private readonly FakeInboxRepository _inbox = new();
    private readonly FakePaymentInstructionRepository _instructions = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeEligibilityService _eligibility = new();
    private readonly FakeMetrics _metrics = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);

    public CreateInstructionFromInboxHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_instructions, _inbox);
    }

    [Fact]
    public async Task ProcessDueAsync_ActivationArrivedWithATraceParent_InstructionKeepsItForLaterSteps()
    {
        const string traceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
        await ReceiveRaw(TestData.Json(TestData.ValidActivation()), TestData.EventId, traceParent);

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        PaymentInstruction instruction = Assert.Single(_instructions.Instructions);
        Assert.Equal(traceParent, instruction.TraceParent);
    }

    [Fact]
    public async Task ProcessDueAsync_ValidEligibleActivation_CreatesPendingInstructionAndMarksInboxProcessed()
    {
        InboxMessage message = await Receive(TestData.ValidActivation());

        int processed = await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(1, processed);
        PaymentInstruction instruction = Assert.Single(_instructions.Instructions);
        Assert.Equal("P-12345", instruction.Reference);
        Assert.Equal(TestData.EventId, instruction.SourceEventId);
        Assert.Equal("ANN-100245", instruction.AnnuityId);
        Assert.Equal(18500.00m, instruction.Amount);
        Assert.Equal(PaymentFrequency.Monthly, instruction.Frequency);
        Assert.Equal(PaymentInstructionStatus.Pending, instruction.Status);
        Assert.Equal(InboxMessageStatus.Processed, message.Status);
        Assert.Equal(instruction.Id, message.PaymentInstructionId);
        Assert.Equal(2, _unitOfWork.SaveCount); // the claim, then the instruction + inbox row in one save
        Assert.Single(_unitOfWork.SavedTransitions);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Created}"));
    }

    [Fact]
    public async Task ProcessDueAsync_MalformedPayload_RejectsWithReason()
    {
        InboxMessage message = await ReceiveRaw("{broken", eventId: null);

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.DoesNotContain(message, _inbox.Messages);
        Assert.Equal(InboxRejectionReason.MalformedPayload, RejectedReason());
        Assert.Single(_unitOfWork.SavedRejections);
        Assert.Empty(_instructions.Instructions);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Rejected}"));
    }

    [Fact]
    public async Task CreateInstructionsFromInboxAsync_Claim_LocksAndSavesInsideOneUnitOfWorkTransaction()
    {
        InboxMessage message = await Receive(TestData.ValidActivation());
        _unitOfWork.FailNextSaveWith = new ConcurrencyConflictException("claim lost");

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => Handler().CreateInstructionsFromInboxAsync(CancellationToken.None));

        Assert.Equal(1, _unitOfWork.TransactionCount);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Equal(1, _metrics.Count($"worker_failure:{WorkerNames.InstructionCreator}"));
    }

    [Fact]
    public async Task CreateInstructionsFromInboxAsync_Rejected_MovesTheMessageOutOfTheInboxInTheSameSave()
    {
        InboxMessage message = await Receive(TestData.ValidActivation() with { AnnuityId = "ANN-200001" });
        _eligibility.Result = new EligibilityResult { Outcome = EligibilityOutcome.NotEligible, Reason = "Annuity is suspended." };

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.DoesNotContain(message, _inbox.Messages);
        RejectedInboxMessage rejected = Assert.Single(_inbox.Rejected);
        Assert.Equal(message.Id, rejected.Id);
        Assert.Equal(InboxRejectionReason.NotEligible, rejected.Reason);
        Assert.Equal("ANN-200001", rejected.AnnuityId);
        Assert.Single(_unitOfWork.SavedRejections);
        Assert.Equal(2, _unitOfWork.SaveCount); // the claim, then the move + rejection event in one save
    }

    [Fact]
    public async Task CreateInstructionsFromInboxAsync_EventAlreadyRejected_RemovesTheRedeliveredCopyWithoutANewRejection()
    {
        InboxMessage original = InboxMessage.Receive(TestData.EventId, "annuities.activated.v1", 0, 99, "{}", TestData.Now, null);
        _inbox.Rejected.Add(original.Reject(InboxRejectionReason.InvalidPayload, "bad", null, TestData.Now));
        InboxMessage redelivered = InboxMessage.Receive(TestData.EventId, "annuities.activated.v1", 0, 100, TestData.Json(TestData.ValidActivation()), TestData.Now, null);
        _inbox.Seed(redelivered);

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Empty(_inbox.Messages);
        Assert.Single(_inbox.Rejected);
        Assert.Empty(_instructions.Instructions);
        Assert.Empty(_unitOfWork.SavedRejections);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Duplicate}"));
    }

    [Fact]
    public async Task ProcessDueAsync_UnsupportedSchemaVersion_Rejects()
    {
        InboxMessage message = await Receive(TestData.ValidActivation() with { SchemaVersion = 2 });

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxRejectionReason.UnsupportedSchemaVersion, RejectedReason());
    }

    [Fact]
    public async Task ProcessDueAsync_InvalidPayload_RejectsNamingTheFields()
    {
        InboxMessage message = await Receive(TestData.ValidActivation() with { PaymentDay = 31 });

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxRejectionReason.InvalidPayload, RejectedReason());
        Assert.Contains(nameof(AnnuityActivatedV1.PaymentDay), _inbox.Rejected.Single().Detail, StringComparison.Ordinal);
        Assert.Equal("ANN-100245", _unitOfWork.SavedRejections.Single().AnnuityId);
    }

    [Fact]
    public async Task ProcessDueAsync_AnnuityNotEligible_Rejects()
    {
        _eligibility.Result = new EligibilityResult { Outcome = EligibilityOutcome.NotEligible, Reason = "Annuity is suspended." };
        InboxMessage message = await Receive(TestData.ValidActivation());

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxRejectionReason.NotEligible, RejectedReason());
        Assert.Empty(_instructions.Instructions);
    }

    [Fact]
    public async Task ProcessDueAsync_AnnuityUnknown_Rejects()
    {
        _eligibility.Result = new EligibilityResult { Outcome = EligibilityOutcome.NotFound };
        InboxMessage message = await Receive(TestData.ValidActivation());

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxRejectionReason.AnnuityNotFound, RejectedReason());
    }

    [Fact]
    public async Task ProcessDueAsync_AnnuityAlreadyHasAnActiveInstruction_RejectsTheSecond()
    {
        _instructions.Instructions.Add(TestData.Instruction(reference: "P-1"));
        InboxMessage message = await Receive(TestData.ValidActivation());

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxRejectionReason.ActiveInstructionExists, RejectedReason());
        Assert.Single(_instructions.Instructions);
    }

    [Fact]
    public async Task ProcessDueAsync_EligibilityUnavailable_KeepsTheMessageAndRetriesLater()
    {
        _eligibility.Unavailable = true;
        InboxMessage message = await Receive(TestData.ValidActivation());

        await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxMessageStatus.Received, message.Status);
        Assert.Equal(1, message.ProcessingAttempts);
        Assert.Equal(TestData.Now.AddSeconds(10), message.NextAttemptAtUtc);
        Assert.Empty(_instructions.Instructions);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Retry}"));
    }

    [Fact]
    public async Task ProcessDueAsync_EligibilityUnavailablePastTheLimit_MarksTheMessageFailed()
    {
        _eligibility.Unavailable = true;
        InboxMessage message = await Receive(TestData.ValidActivation());
        CreateInstructionFromInboxHandler handler = Handler(maxEligibilityAttempts: 2);

        await handler.CreateInstructionsFromInboxAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(1));
        await handler.CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(InboxMessageStatus.Failed, message.Status);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Failed}"));
    }

    [Fact]
    public async Task ProcessDueAsync_SaveFails_DiscardsChangesCountsTheErrorAndCarriesOn()
    {
        await Receive(TestData.ValidActivation());
        _unitOfWork.FailSaveNumber = 2; // the claim saves, the instruction save fails

        int processed = await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(0, processed);
        Assert.Equal(1, _unitOfWork.DiscardCount);
        Assert.Equal(1, _metrics.Count($"inbox_processed:{MetricOutcomes.Error}"));
    }

    [Fact]
    public async Task ProcessDueAsync_NothingDue_DoesNothing()
    {
        int processed = await Handler().CreateInstructionsFromInboxAsync(CancellationToken.None);

        Assert.Equal(0, processed);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    private CreateInstructionFromInboxHandler Handler(int maxEligibilityAttempts = 5) =>
        new(
            _inbox,
            _instructions,
            _unitOfWork,
            _eligibility,
            new SequenceReferenceGenerator(),
            new AnnuityActivatedV1Validator(Microsoft.Extensions.Options.Options.Create(new ActivationValidationOptions())),
            TestData.Backoff(),
            TestData.Processing(maxEligibilityAttempts: maxEligibilityAttempts),
            _time,
            _metrics,
            NullLogger<CreateInstructionFromInboxHandler>.Instance);

    private Task<InboxMessage> Receive(AnnuityActivatedV1 activation) => ReceiveRaw(TestData.Json(activation), activation.EventId);

    private async Task<InboxMessage> ReceiveRaw(string payload, Guid? eventId, string? traceParent = null)
    {
        InboxMessage message = InboxMessage.Receive(eventId, "annuities.activated.v1", 0, _inbox.Messages.Count, payload, TestData.Now, traceParent);
        _inbox.Seed(message);
        return await Task.FromResult(message);
    }

    private InboxRejectionReason RejectedReason() => Assert.Single(_inbox.Rejected).Reason;
}
