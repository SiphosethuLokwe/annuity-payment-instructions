using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>
/// How <c>RejectedInboxMessage</c> maps to its table: activations that were refused, kept with the original payload
/// and the reason, so the inbox only holds work in progress.
/// </summary>
internal sealed class RejectedInboxMessageConfiguration : IEntityTypeConfiguration<RejectedInboxMessage>
{
    /// <summary>Called by EF Core when it builds the model.</summary>
    public void Configure(EntityTypeBuilder<RejectedInboxMessage> builder)
    {
        builder.ToTable(TableNames.RejectedInboxMessage);
        builder.HasKey(m => m.Id).HasName("PK_RejectedInboxMessage");

        // Keeps the id the message had in the inbox, so it can be traced across both tables.
        builder.Property(m => m.Id).HasColumnType(ColumnDataType.BigInt).ValueGeneratedNever();
        builder.Property(m => m.EventId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(m => m.Topic).HasColumnType(ColumnDataType.Varchar200).IsRequired();
        builder.Property(m => m.Partition).HasColumnType(ColumnDataType.Int);
        builder.Property(m => m.Offset).HasColumnType(ColumnDataType.BigInt);
        builder.Property(m => m.Payload).HasColumnType(ColumnDataType.NvarcharMax).IsRequired();
        builder.Property(m => m.AnnuityId).HasColumnType(ColumnDataType.Varchar50);
        builder.Property(m => m.Reason).HasColumnName("RejectionReasonCode").HasColumnType(ColumnDataType.Varchar50).HasConversion<string>();
        builder.Property(m => m.Detail).HasColumnName("RejectionDetail").HasColumnType(ColumnDataType.Nvarchar500).IsRequired();
        builder.Property(m => m.ProcessingAttempts).HasColumnType(ColumnDataType.Int);
        builder.Property(m => m.ReceivedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.RejectedAtUtc).HasColumnType(ColumnDataType.DateTime2);

        // The same duplicate guards as the inbox: a redelivery of a rejected message is recognised here.
        builder.HasIndex(m => m.EventId).IsUnique().HasFilter("[EventId] IS NOT NULL").HasDatabaseName("UX_RejectedInboxMessage_EventId");
        builder.HasIndex(m => new { m.Topic, m.Partition, m.Offset }).IsUnique().HasDatabaseName("UX_RejectedInboxMessage_Topic_Partition_Offset");
        builder.HasIndex(m => m.RejectedAtUtc).HasDatabaseName("IX_RejectedInboxMessage_RejectedAtUtc");
    }
}
