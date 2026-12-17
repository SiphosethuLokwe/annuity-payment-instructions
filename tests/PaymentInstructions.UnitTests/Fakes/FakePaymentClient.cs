using PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;
using PaymentInstructions.Domain.Models;

namespace PaymentInstructions.UnitTests.Fakes;

/// <summary>
/// Stands in for the Payment Service. Tests queue the outcome of each call and check what was sent.
/// </summary>
internal sealed class FakePaymentClient : IPaymentClient, IPaymentClientFactory
{
    /// <summary>The factory hands out this fake, so tests keep one object to queue answers on.</summary>
    public IPaymentClient Create() => this;

    /// <summary>
    /// The answers to the next submissions, in order. A submission with nothing queued fails the test.
    /// </summary>
    public Queue<SubmissionOutcome> SubmitOutcomes { get; } = new();

    /// <summary>
    /// The answers to the next status checks, in order.
    /// </summary>
    public Queue<StatusLookup> StatusOutcomes { get; } = new();

    /// <summary>
    /// The answers to the next cancel calls, in order.
    /// </summary>
    public Queue<CancelOutcome> CancelOutcomes { get; } = new();

    /// <summary>
    /// Every reference a cancel was sent for.
    /// </summary>
    public List<string> CancelRequests { get; } = [];

    /// <summary>
    /// Every submission sent, so a test can prove something was or wasn't sent.
    /// </summary>
    public List<PaymentSubmission> Submissions { get; } = [];

    /// <summary>
    /// Every reference whose status was asked for.
    /// </summary>
    public List<string> StatusQueries { get; } = [];

    /// <summary>Runs as each submission arrives, e.g. to let time pass or to look at the instruction's state.</summary>
    public Action<PaymentSubmission>? OnSubmit { get; set; }

    /// <summary>
    /// Records the submission, runs <see cref="OnSubmit"/>, and returns the next queued outcome.
    /// </summary>
    public Task<SubmissionOutcome> SubmitAsync(PaymentSubmission submission, CancellationToken cancellationToken)
    {
        Submissions.Add(submission);
        OnSubmit?.Invoke(submission);
        return Task.FromResult(SubmitOutcomes.Dequeue());
    }

    /// <summary>
    /// Records the query and returns the next queued status answer.
    /// </summary>
    public Task<StatusLookup> GetStatusAsync(string reference, CancellationToken cancellationToken)
    {
        StatusQueries.Add(reference);
        return Task.FromResult(StatusOutcomes.Dequeue());
    }

    /// <summary>
    /// Records the cancel and returns the next queued answer.
    /// </summary>
    public Task<CancelOutcome> CancelAsync(string reference, CancellationToken cancellationToken)
    {
        CancelRequests.Add(reference);
        return Task.FromResult(CancelOutcomes.Dequeue());
    }
}
