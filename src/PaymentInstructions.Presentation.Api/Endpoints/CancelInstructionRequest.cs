namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>Body of POST /api/v1/payment-instructions/{id}/cancel. Nullable so a bad request gets a 400, not a binding error.</summary>
public sealed record CancelInstructionRequest
{
    /// <summary>Why. Stored on the audit row, so it must not contain client personal data.</summary>
    public string? Reason { get; init; }
}
