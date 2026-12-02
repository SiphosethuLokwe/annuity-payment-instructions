namespace PaymentInstructions.Domain.Models;

/// <summary>The answer to "what happened to this payment?" from <c>IPaymentServiceClient.GetStatusAsync</c>.</summary>
/// <remarks>
/// <c>ReconcileInstructionsHandler</c> picks the next step from <see cref="Kind"/>: Succeeded, Failed, resend
/// (NotFound) or check again later (Inconclusive).
/// </remarks>
public sealed record StatusLookup
{
    public required StatusLookupKind Kind { get; init; }

    /// <summary>The Payment Service's payment id. Only set when it succeeded; if it is missing the result is treated as inconclusive.</summary>
    public string? ExternalPaymentId { get; init; }

    /// <summary>A short code saying what was seen (for example the failure reason or <c>HTTP_503</c>). Saved as the last error.</summary>
    public required string Code { get; init; }
}
