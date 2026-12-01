namespace MockPaymentService.Payments;

/// <summary>What the submission service decided; the endpoint turns it into an HTTP status.</summary>
internal enum SubmissionKind
{
    /// <summary>Carried out now (succeeded or rejected).</summary>
    Completed = 0,
    /// <summary>Already carried out earlier; the stored result is returned again.</summary>
    Replayed = 1,
    /// <summary>The key was used before with a different body.</summary>
    KeyReused = 2,
    /// <summary>Simulated outage: nothing carried out.</summary>
    Unavailable = 3,
}

/// <summary>The decision for one submission, plus the result when there is one.</summary>
internal sealed record SubmissionOutcome
{
    public static readonly SubmissionOutcome Unavailable = new() { Kind = SubmissionKind.Unavailable };
    public static readonly SubmissionOutcome KeyReused = new() { Kind = SubmissionKind.KeyReused };

    public required SubmissionKind Kind { get; init; }
    public PaymentResult? Result { get; init; }

    public static SubmissionOutcome Completed(PaymentResult result) =>
        new() { Kind = SubmissionKind.Completed, Result = result };

    public static SubmissionOutcome Replayed(PaymentResult result) =>
        new() { Kind = SubmissionKind.Replayed, Result = result };
}
