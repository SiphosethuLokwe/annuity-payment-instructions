namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Models;

internal sealed record SubmitPaymentRequest
{
    public required string Reference { get; init; }

    public required string AnnuityId { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public required string Frequency { get; init; }

    public required int PaymentDay { get; init; }

    public required string BankAccountId { get; init; }
}

internal sealed record PaymentResponse
{
    public string? PaymentId { get; init; }

    public string? Reference { get; init; }

    public string? Status { get; init; }

    public string? ReasonCode { get; init; }
}

internal static class PaymentResponseStatuses
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string Rejected = "Rejected";
}
