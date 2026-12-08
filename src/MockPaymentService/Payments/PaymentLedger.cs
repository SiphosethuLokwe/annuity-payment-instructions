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

    /// <summary>
    /// Waits for, then takes, the lock for one idempotency key. Dispose the result to release it.
    /// </summary>
    /// <remarks>
    /// Two requests with the same key are handled one after the other, so they can't both pay. Requests with
    /// different keys don't wait for each other.
    /// </remarks>
    public async Task<IDisposable> LockAsync(string idempotencyKey, CancellationToken cancellationToken)
    {
        SemaphoreSlim keyLock = _locks.GetOrAdd(idempotencyKey, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(cancellationToken);
        return new KeyLockRelease(keyLock);
    }

    /// <summary>
    /// Notes that a request arrived for this key (a new entry, or one more on an existing one) and returns the
    /// entry, so the caller can see whether it already has a result to replay.
    /// </summary>
    public PaymentEntry RecordReceipt(string idempotencyKey, SubmitPaymentRequest request) =>
        _entries.AddOrUpdate(
            idempotencyKey,
            key => PaymentEntry.FirstReceipt(key, request),
            (_, existing) => existing.Received(request));

    /// <summary>Carries out the payment successfully: makes a new payment id (PAY-1, PAY-2 and so on) and stores it.</summary>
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

    /// <summary>Carries out the payment as rejected with <paramref name="reasonCode"/> and stores that.</summary>
    public PaymentResult RecordRejection(string idempotencyKey, string reasonCode) =>
        RecordExecution(idempotencyKey, reference => new PaymentResult
        {
            Reference = reference,
            Status = PaymentStatus.Rejected,
            ReasonCode = reasonCode,
        });

    /// <summary>
    /// The result for a reference, for the status lookup. Null if no payment was ever carried out for it: a
    /// reference is only linked to its key when the payment is carried out, so requests that got 503 don't count.
    /// </summary>
    public PaymentResult? FindByReference(string reference) =>
        _keysByReference.TryGetValue(reference, out string? key) && _entries.TryGetValue(key, out PaymentEntry? entry)
            ? entry.Result
            : null;

    /// <summary>
    /// The idempotency key a reference was carried out under, so a cancel can take that key's lock. Null if no
    /// payment was ever carried out for the reference.
    /// </summary>
    public string? FindKeyByReference(string reference) =>
        _keysByReference.TryGetValue(reference, out string? key) ? key : null;

    /// <summary>
    /// Notes that a cancel request arrived for this key and returns the entry, or null if the ledger was cleared
    /// meanwhile. Call while holding the key's lock.
    /// </summary>
    public PaymentEntry? RecordCancelRequest(string idempotencyKey)
    {
        if (!_entries.TryGetValue(idempotencyKey, out PaymentEntry? entry))
        {
            return null;
        }

        PaymentEntry updated = entry.CancelRequested();
        _entries[idempotencyKey] = updated;
        return updated;
    }

    /// <summary>Cancels the payment stored under this key and returns the Cancelled result. Call while holding the key's lock.</summary>
    public PaymentResult RecordCancellation(string idempotencyKey)
    {
        PaymentEntry cancelled = _entries[idempotencyKey].Cancelled();
        _entries[idempotencyKey] = cancelled;
        return cancelled.Result!;
    }

    /// <summary>A copy of every entry, for <c>GET /admin/payments</c>.</summary>
    public IReadOnlyList<PaymentEntry> Snapshot() => [.. _entries.Values];

    /// <summary>
    /// Forgets every payment, for resetting between tests. The per-key locks and the payment id counter are kept.
    /// </summary>
    public void Clear()
    {
        _entries.Clear();
        _keysByReference.Clear();
    }

    /// <summary>
    /// Shared by success and rejection: stores the result on the entry and links the reference to the key so the
    /// status lookup can find it. Throws if <see cref="RecordReceipt"/> wasn't called first, which would be a bug.
    /// </summary>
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

    /// <summary>Releases a key's lock when disposed. Safe to dispose twice: only the first call releases.</summary>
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
