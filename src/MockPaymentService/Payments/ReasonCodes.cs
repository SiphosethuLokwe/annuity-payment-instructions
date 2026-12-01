namespace MockPaymentService.Payments;

/// <summary>Why a payment was refused, as sent in <c>reasonCode</c>.</summary>
public static class ReasonCodes
{
    /// <summary>The bank account can't be paid into. Final: retrying won't help.</summary>
    public const string InvalidBankAccount = "INVALID_BANK_ACCOUNT";
    /// <summary>The key was already used for a payment with a different body.</summary>
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
}
