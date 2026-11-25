using System.Collections.Concurrent;
using System.Globalization;

namespace MockPaymentService.Payments;

// In-memory store of payments keyed by idempotency key. Mutating calls must be made while
// holding the key's lock from LockAsync, which serialises concurrent requests for one key.
internal sealed class PaymentLedger
{
    private const string PaymentIdPrefix = "PAY-";

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PaymentEntry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _keysByReference = new(StringComparer.Ordinal);
    private long _paymentSequence;

    public async Task<IDisposable> LockAsync(string idempotencyKey, CancellationToken cancellationToken)
    {
        SemaphoreSlim keyLock = _locks.GetOrAdd(idempotencyKey, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(cancellationToken);
        return new KeyLockRelease(keyLock);
    }

    public PaymentEntry RecordReceipt(string idempotencyKey, SubmitPaymentRequest request) =>
        _entries.AddOrUpdate(
            idempotencyKey,
            key => PaymentEntry.FirstReceipt(key, request),
            (_, existing) => existing.Received(request));

    public PaymentResult RecordSuccess(string idempotencyKey)
    {
        string paymentId = string.Create(
            CultureInfo.InvariantCulture,
            $"{PaymentIdPrefix}{Interlocked.Increment(ref _paymentSequence)}");
        return RecordExecution(idempotencyKey, reference => new PaymentResult
        {
            Reference = reference,
            Status = PaymentStatus.Succeeded,
            PaymentId = paymentId,
        });
    }

    public PaymentResult RecordRejection(string idempotencyKey, string reasonCode) =>
        RecordExecution(idempotencyKey, reference => new PaymentResult
        {
            Reference = reference,
            Status = PaymentStatus.Rejected,
            ReasonCode = reasonCode,
        });

    public PaymentResult? FindByReference(string reference) =>
        _keysByReference.TryGetValue(reference, out string? key) && _entries.TryGetValue(key, out PaymentEntry? entry)
            ? entry.Result
            : null;

    public IReadOnlyList<PaymentEntry> Snapshot() => [.. _entries.Values];

    public void Clear()
    {
        _entries.Clear();
        _keysByReference.Clear();
    }

    private PaymentResult RecordExecution(string idempotencyKey, Func<string, PaymentResult> createResult)
    {
        if (!_entries.TryGetValue(idempotencyKey, out PaymentEntry? entry))
        {
            throw new InvalidOperationException(
                $"Payment for idempotency key '{idempotencyKey}' was executed before it was received.");
        }

        PaymentResult result = createResult(entry.Request.Reference);
        _entries[idempotencyKey] = entry.Executed(result);
        _keysByReference[result.Reference] = idempotencyKey;
        return result;
    }

    private sealed class KeyLockRelease(SemaphoreSlim keyLock) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                keyLock.Release();
            }
        }
    }
}
