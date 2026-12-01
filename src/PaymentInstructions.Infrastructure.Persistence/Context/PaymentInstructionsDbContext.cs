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

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync.");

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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(TableNames.DefaultSchema);
        modelBuilder.HasSequence<long>(TableNames.PaymentReferenceSequence)
            .StartsAt(TableNames.FirstPaymentReference)
            .IncrementsBy(1);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentInstructionsDbContext).Assembly);
    }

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
