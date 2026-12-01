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
    /// <summary>The lock's name. Any copy of the service asking for the same name competes for the same lock.</summary>
    public const string PublisherLockResource = "PaymentInstructions.OutboxPublisher";

    /// <summary>
    /// Asks for the lock: <c>Exclusive</c> (only one holder), owned by the <c>Transaction</c> (released on commit or
    /// rollback), <c>LockTimeout = 0</c> (answer at once, don't wait). The result code comes back in <c>@result</c>.
    /// </summary>
    public const string TakePublisherLock =
        "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0";
}
