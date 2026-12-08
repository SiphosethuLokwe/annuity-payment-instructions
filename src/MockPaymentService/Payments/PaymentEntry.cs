namespace MockPaymentService.Payments;

// Immutable snapshot of everything the mock knows about one idempotency key. The ledger replaces
// the whole entry under the key's lock, so readers never see a half-updated entry.
internal sealed record PaymentEntry
{
    public required string IdempotencyKey { get; init; }
    public required SubmitPaymentRequest Request { get; init; }
    public PaymentResult? Result { get; init; }
    /// <summary>How many requests arrived with this key, retries included.</summary>
    public required int RequestsReceived { get; init; }
    /// <summary>How many times the payment was carried out (0 or 1).</summary>
    public required int Executions { get; init; }
    /// <summary>How many cancel requests reached this payment, retries and refused ones included.</summary>
    public required int CancelRequests { get; init; }

    /// <summary>The entry for the first request with a new key: received once, not carried out yet.</summary>
    public static PaymentEntry FirstReceipt(string idempotencyKey, SubmitPaymentRequest request) => new()
    {
        IdempotencyKey = idempotencyKey,
        Request = request,
        RequestsReceived = 1,
        Executions = 0,
        CancelRequests = 0,
    };

    /// <summary>
    /// Another request with the same key arrived; counts it. The stored body is replaced only while nothing has
    /// been carried out yet (for example the earlier tries got 503). After that, the original body is kept,
    /// because later requests are compared with it to spot a reused key.
    /// </summary>
    public PaymentEntry Received(SubmitPaymentRequest request) => this with
    {
        Request = Result is null ? request : Request,
        RequestsReceived = RequestsReceived + 1,
    };

    /// <summary>The payment was carried out (succeeded or rejected): stores the result and counts it.</summary>
    public PaymentEntry Executed(PaymentResult result) => this with
    {
        Result = result,
        Executions = Executions + 1,
    };

    /// <summary>A cancel request arrived for this payment; counts it.</summary>
    public PaymentEntry CancelRequested() => this with { CancelRequests = CancelRequests + 1 };

    /// <summary>
    /// The payment was cancelled: the stored result becomes Cancelled, keeping its payment id. Throws if nothing was
    /// carried out, which would be a bug.
    /// </summary>
    public PaymentEntry Cancelled() => this with
    {
        Result = (Result ?? throw new InvalidOperationException(
            $"Payment for idempotency key '{IdempotencyKey}' was cancelled before it was carried out.")) with
        {
            Status = PaymentStatus.Cancelled,
        },
    };
}
