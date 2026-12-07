namespace MockPaymentService.Payments;

/// <summary>Why a payment or a cancel was refused, as sent in <c>reasonCode</c>.</summary>
public static class ReasonCodes
{
    /// <summary>The bank account can't be paid into. Final: retrying won't help.</summary>
    public const string InvalidBankAccount = "INVALID_BANK_ACCOUNT";
    /// <summary>The key was already used for a payment with a different body.</summary>
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    /// <summary>Cancel refused: the payment was rejected, so there is nothing to cancel.</summary>
    public const string PaymentNotActive = "PAYMENT_NOT_ACTIVE";
    /// <summary>Cancel refused: too late, the payment run has started. The payment stays Succeeded.</summary>
    public const string CancelNotAllowed = "CANCEL_NOT_ALLOWED";
}
