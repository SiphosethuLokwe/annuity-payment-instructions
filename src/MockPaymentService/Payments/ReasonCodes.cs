namespace MockPaymentService.Payments;

public static class ReasonCodes
{
    public const string InvalidBankAccount = "INVALID_BANK_ACCOUNT";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
}
