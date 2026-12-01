using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.UnitOfWork.Exceptions;
using PaymentInstructions.Infrastructure.Persistence.Constants;
using PaymentInstructions.Infrastructure.Persistence.Factories;

namespace PaymentInstructions.Infrastructure.Persistence.Context;

/// <summary>
/// Every save turns recorded status transitions into audit rows and outbox events, and every message newly
/// moved to RejectedInboxMessage into a rejection event, inside the same SaveChanges (one database transaction). A status change
/// can therefore never be saved without its audit row and its event, or the other way round.
/// </summary>
public sealed class PaymentInstructionsDbContext(DbContextOptions<PaymentInstructionsDbContext> options, IOptions<KafkaTopicOptions> topics)
    : DbContext(options)
{
    private readonly KafkaTopicOptions _topics = topics.Value;

    public DbSet<PaymentInstruction> PaymentInstructions => Set<PaymentInstruction>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public DbSet<RejectedInboxMessage> RejectedInboxMessages => Set<RejectedInboxMessage>();

    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    internal DbSet<PaymentInstructionAudit> Audit => Set<PaymentInstructionAudit>();

    internal DbSet<PaymentInstructionStatusCheck> StatusChecks => Set<PaymentInstructionStatusCheck>();

    /// <summary>Blocked on purpose: the synchronous save would skip the audit and outbox logic in <see cref="SaveChangesAsync(bool, CancellationToken)"/>.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync.");

    /// <summary>
    /// Saves everything in one transaction, adding an audit row and an outbox event for every status change,
    /// a status-check row for every inconclusive check, and a rejection event for every newly rejected message.
    /// </summary>
    /// <remarks>
    /// Every save in the service goes through here (via <c>PaymentInstructionsUnitOfWork.SaveChangesAsync</c>).
    /// Steps:
    /// <list type="number">
    /// <item>Find the instructions that have recorded transitions or checks, and the newly added rejected messages.</item>
    /// <item>Add the audit, status-check and outbox rows for them (<see cref="AddAuditAndOutboxRows"/>).</item>
    /// <item>Save. Two database errors are translated: a row-version mismatch becomes
    /// <c>ConcurrencyConflictException</c> ("someone else changed this row"), and a unique index violation becomes
    /// <c>DuplicateKeyException</c>, so the handlers can react without knowing about EF or SQL Server.</item>
    /// <item>Only after a successful save, empty each instruction's recorded lists, so a later save of the same
    /// object doesn't write them twice. If the save failed they are kept.</item>
    /// </list>
    /// </remarks>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        List<PaymentInstruction> changedInstructions = [.. ChangeTracker.Entries<PaymentInstruction>()
            .Select(e => e.Entity)
            .Where(i => i.RecordedTransitions.Count > 0 || i.RecordedChecks.Count > 0)];
        List<RejectedInboxMessage> newlyRejected = [.. ChangeTracker.Entries<RejectedInboxMessage>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)];

        AddAuditAndOutboxRows(changedInstructions, newlyRejected);

        int written;
        try
        {
            written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The row was changed by another worker (row version mismatch).", ex);
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            throw new DuplicateKeyException("A unique index refused the change.", ex);
        }

        changedInstructions.ForEach(i =>
        {
            i.ClearRecordedTransitions();
            i.ClearRecordedChecks();
        });
        return written;
    }

    /// <summary>
    /// Builds the database model: default schema <c>dbo</c>, the reference sequence (starts at 12345), and every
    /// <c>IEntityTypeConfiguration</c> class in the Mappings folder.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TableNames.DefaultSchema);
        modelBuilder.HasSequence<long>(TableNames.PaymentReferenceSequence)
            .StartsAt(TableNames.FirstPaymentReference)
            .IncrementsBy(1);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentInstructionsDbContext).Assembly);
    }

    /// <summary>
    /// Turns what the entities recorded in memory into rows: one <c>PaymentInstructionAudit</c> row and one
    /// status-changed outbox event per transition, one <c>PaymentInstructionStatusCheck</c> row per inconclusive
    /// check, and one rejection outbox event per newly rejected message.
    /// </summary>
    /// <remarks>
    /// The current trace id is stored on the audit and check rows, and the trace context on the outbox events, so a
    /// row in SSMS can be found in the traces, and consumers of the event join the same trace. Reason and outcome
    /// text is cut to the column length rather than failing the whole save.
    /// </remarks>
    private void AddAuditAndOutboxRows(List<PaymentInstruction> changedInstructions, List<RejectedInboxMessage> newlyRejected)
    {
        string? traceId = Activity.Current?.TraceId.ToHexString();
        string? traceParent = Activity.Current?.Id;

        foreach (PaymentInstruction instruction in changedInstructions)
        {
            foreach (StatusTransition transition in instruction.RecordedTransitions)
            {
                Audit.Add(new PaymentInstructionAudit
                {
                    PaymentInstructionId = instruction.Id,
                    FromStatus = transition.From,
                    ToStatus = transition.To,
                    StatusVersion = transition.StatusVersion,
                    Reason = transition.Reason.Length > 300 ? transition.Reason[..300] : transition.Reason,
                    Actor = transition.Actor,
                    TraceId = traceId,
                    OccurredAtUtc = transition.OccurredAtUtc,
                });
                OutboxMessages.Add(OutboxMessageFactory.StatusChanged(instruction, transition, _topics, traceParent));
            }

            foreach (StatusCheck check in instruction.RecordedChecks)
            {
                StatusChecks.Add(new PaymentInstructionStatusCheck
                {
                    PaymentInstructionId = instruction.Id,
                    Attempt = check.Attempt,
                    OutcomeCode = check.OutcomeCode.Length > 100 ? check.OutcomeCode[..100] : check.OutcomeCode,
                    Actor = check.Actor,
                    TraceId = traceId,
                    CheckedAtUtc = check.CheckedAtUtc,
                });
            }
        }

        foreach (RejectedInboxMessage rejected in newlyRejected)
        {
            OutboxMessages.Add(OutboxMessageFactory.Rejected(rejected, _topics, traceParent));
        }
    }
}
