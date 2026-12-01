namespace PaymentInstructions.Infrastructure.Persistence.Sql;

/// <summary>
/// One outbox publisher at a time, across every replica. Row-level claims (READPAST) would let a second
/// replica skip a locked event and publish the next one for the same instruction first, so the whole
/// publisher takes one application lock instead. It is owned by the transaction, so a crashed replica's
/// lock is released with its connection. LockTimeout 0: a replica that cannot have it skips this tick.
/// sp_getapplock returns 0 or 1 when the lock is granted and a negative number when it is not.
/// </summary>
internal static class OutboxSql
{
    public const string PublisherLockResource = "PaymentInstructions.OutboxPublisher";

    public const string TakePublisherLock =
        "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0";
}
