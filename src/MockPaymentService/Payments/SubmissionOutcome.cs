namespace MockPaymentService.Payments;

internal enum SubmissionKind
{
    Completed = 0,
    Replayed = 1,
    KeyReused = 2,
    Unavailable = 3,
}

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
