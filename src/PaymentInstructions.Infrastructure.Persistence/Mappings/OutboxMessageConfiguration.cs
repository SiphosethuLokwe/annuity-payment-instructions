using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>How <c>OutboxMessage</c> maps to the <c>dbo.OutboxMessage</c> table: the events waiting to be published to Kafka.</summary>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    /// <summary>Called by EF Core when it builds the model.</summary>
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        // The check constraint refuses a payload that isn't valid JSON, so a broken event can never reach consumers.
        builder.ToTable(TableNames.OutboxMessage, t => t.HasCheckConstraint("CK_OutboxMessage_PayloadIsJson", "ISJSON([Payload]) = 1"));
        // The identity Id is also the publishing order: the publisher always sends the lowest unpublished Id first.
        builder.HasKey(m => m.Id).HasName("PK_OutboxMessage");

        builder.Property(m => m.Id).HasColumnType(ColumnDataType.BigInt).UseIdentityColumn();
        builder.Property(m => m.EventId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(m => m.Topic).HasColumnType(ColumnDataType.Varchar200).IsRequired();
        builder.Property(m => m.MessageKey).HasColumnType(ColumnDataType.Varchar100).IsRequired();
        builder.Property(m => m.EventType).HasColumnType(ColumnDataType.Varchar100).IsRequired();
        builder.Property(m => m.Payload).HasColumnType(ColumnDataType.NvarcharMax).IsRequired();
        builder.Property(m => m.CreatedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.PublishedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(m => m.PublishAttempts).HasColumnType(ColumnDataType.Int);
        builder.Property(m => m.LastError).HasColumnType(ColumnDataType.Nvarchar500);
        builder.Property(m => m.TraceParent).HasColumnType(ColumnDataType.Varchar55);

        builder.HasIndex(m => m.EventId).IsUnique().HasDatabaseName("UX_OutboxMessage_EventId");
        // Publisher: only the unsent events, in Id order. Archive job: only the sent ones, by when they were sent.
        builder.HasIndex(m => m.Id).HasFilter("[PublishedAtUtc] IS NULL").HasDatabaseName("IX_OutboxMessage_Unpublished");
        builder.HasIndex(m => m.PublishedAtUtc).HasFilter("[PublishedAtUtc] IS NOT NULL").HasDatabaseName("IX_OutboxMessage_Archivable");
    }
}
