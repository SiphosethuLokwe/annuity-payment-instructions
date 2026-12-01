namespace PaymentInstructions.Presentation.Api.Endpoints;

/// <summary>Body of POST /api/v1/payment-instructions/{id}/review. Fields are nullable so a bad request gets a 400, not a binding error.</summary>
public sealed record ManualReviewRequest
{
    /// <summary>Resend, MarkSucceeded or Cancel.</summary>
    public string? Decision { get; init; }

    /// <summary>Why. Stored on the audit row, so it must not contain client personal data.</summary>
    public string? Reason { get; init; }

    /// <summary>The provider's payment id. Required for MarkSucceeded.</summary>
    public string? ExternalPaymentId { get; init; }
}
