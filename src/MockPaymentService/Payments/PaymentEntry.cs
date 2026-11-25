namespace MockPaymentService.Payments;

// Immutable snapshot of everything the mock knows about one idempotency key. The ledger replaces
// the whole entry under the key's lock, so readers never see a half-updated entry.
internal sealed record PaymentEntry
{
    public required string IdempotencyKey { get; init; }
    public required SubmitPaymentRequest Request { get; init; }
    public PaymentResult? Result { get; init; }
    public required int RequestsReceived { get; init; }
    public required int Executions { get; init; }

    public static PaymentEntry FirstReceipt(string idempotencyKey, SubmitPaymentRequest request) => new()
    {
        IdempotencyKey = idempotencyKey,
        Request = request,
        RequestsReceived = 1,
        Executions = 0,
    };

    public PaymentEntry Received(SubmitPaymentRequest request) => this with
    {
        Request = Result is null ? request : Request,
        RequestsReceived = RequestsReceived + 1,
    };

    public PaymentEntry Executed(PaymentResult result) => this with
    {
        Result = result,
        Executions = Executions + 1,
    };
}
