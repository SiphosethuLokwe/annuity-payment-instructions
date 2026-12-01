using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>How <c>InboxMessage</c> maps to the <c>dbo.InboxMessage</c> table: columns, foreign key and indexes.</summary>
internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    /// <summary>Called by EF Core when it builds the model (<c>ApplyConfigurationsFromAssembly</c>).</summary>
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable(TableNames.InboxMessage);
        builder.HasKey(m => m.Id).HasName("PK_InboxMessage");

        builder.Property(m => m.Id).HasColumnType(ColumnDataType.BigInt).UseIdentityColumn();
        builder.Property(m => m.EventId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(m => m.Topic).HasColumnType(ColumnDataType.Varchar200).IsRequired();
        builder.Property(m => m.Partition).HasColumnType(ColumnDataType.Int);
        builder.Property(m => m.Offset).HasColumnType(ColumnDataType.BigInt);

        // No ISJSON check on purpose: a malformed message must still be stored so nothing is lost.
        builder.Property(m => m.Payload).HasColumnType(ColumnDataType.NvarcharMax).IsRequired();
        builder.Property(m => m.Status).HasColumnName("StatusId").HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>();
        builder.Property(m => m.LastErrorCode).HasColumnType(ColumnDataType.Varchar100);
        builder.Property(m => m.ProcessingAttempts).HasColumnType(ColumnDataType.Int);
        builder.Property(m => m.NextAttemptAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.ReceivedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.ProcessedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.PaymentInstructionId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(m => m.TraceParent).HasColumnType(ColumnDataType.Varchar55);

        builder.HasOne<InboxMessageStatusLookup>()
            .WithMany()
            .HasForeignKey(m => m.Status)
            .HasConstraintName("FK_InboxMessage_InboxMessageStatus")
            .OnDelete(DeleteBehavior.Restrict);

        // Duplicate guards: the same event published twice (EventId), or Kafka delivering the same message again
        // (topic + partition + offset). EventId is filtered because a malformed message may have none.
        builder.HasIndex(m => m.EventId).IsUnique().HasFilter("[EventId] IS NOT NULL").HasDatabaseName("UX_InboxMessage_EventId");
        builder.HasIndex(m => new { m.Topic, m.Partition, m.Offset }).IsUnique().HasDatabaseName("UX_InboxMessage_Topic_Partition_Offset");
        // Work queue for the inbox job: only Received (1) rows, sorted by when they are due.
        builder.HasIndex(m => m.NextAttemptAtUtc).HasFilter("[StatusId] = 1").HasDatabaseName("IX_InboxMessage_Due");
        // For the archive job: only Processed (2) rows, sorted by when they were processed.
        builder.HasIndex(m => m.ProcessedAtUtc).HasFilter("[StatusId] = 2").HasDatabaseName("IX_InboxMessage_Archivable");
    }
}
