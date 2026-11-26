using PaymentInstructions.Domain.Interfaces;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Fakes;

internal sealed class FakePaymentServiceClient : IPaymentServiceClient
{
    public Queue<SubmissionOutcome> SubmitOutcomes { get; } = new();

    public Queue<StatusLookup> StatusOutcomes { get; } = new();

    public List<PaymentSubmission> Submissions { get; } = [];

    public List<string> StatusQueries { get; } = [];

    public Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken)
    {
        Submissions.Add(submission);
        return Task.FromResult(SubmitOutcomes.Dequeue());
    }

    public Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken)
    {
        StatusQueries.Add(reference);
        return Task.FromResult(StatusOutcomes.Dequeue());
    }
}
