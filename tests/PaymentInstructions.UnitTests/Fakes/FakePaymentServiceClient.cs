using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FakePaymentServiceClient : IPaymentServiceClient
{
    public Queue<SubmissionOutcome> SubmitOutcomes { get; } = new();

    public Queue<StatusLookup> StatusOutcomes { get; } = new();

    public List<PaymentSubmission> Submissions { get; } = [];

    public List<string> StatusQueries { get; } = [];

    /// <summary>Runs as each submission arrives, e.g. to let time pass or to look at the instruction's state.</summary>
    public Action<PaymentSubmission>? OnSubmit { get; set; }

    public Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken)
    {
        Submissions.Add(submission);
        OnSubmit?.Invoke(submission);
        return Task.FromResult(SubmitOutcomes.Dequeue());
    }

    public Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken)
    {
        StatusQueries.Add(reference);
        return Task.FromResult(StatusOutcomes.Dequeue());
    }
}
