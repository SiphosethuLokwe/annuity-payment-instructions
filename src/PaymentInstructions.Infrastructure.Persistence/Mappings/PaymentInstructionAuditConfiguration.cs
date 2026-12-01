using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>
/// How <c>PaymentInstructionAudit</c> maps to the <c>dbo.PaymentInstructionAudit</c> table: one row per status change,
/// never updated or deleted.
/// </summary>
internal sealed class PaymentInstructionAuditConfiguration : IEntityTypeConfiguration<PaymentInstructionAudit>
{
    /// <summary>Called by EF Core when it builds the model.</summary>
    public void Configure(EntityTypeBuilder<PaymentInstructionAudit> builder)
    {
        builder.ToTable(TableNames.PaymentInstructionAudit);
        builder.HasKey(a => a.Id).HasName("PK_PaymentInstructionAudit");

        builder.Property(a => a.Id).HasColumnType(ColumnDataType.BigInt).UseIdentityColumn();
        builder.Property(a => a.PaymentInstructionId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(a => a.FromStatus).HasColumnName("FromStatusId").HasColumnType(ColumnDataType.TinyInt).HasConversion<byte?>();
        builder.Property(a => a.ToStatus).HasColumnName("ToStatusId").HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>();
        builder.Property(a => a.StatusVersion).HasColumnType(ColumnDataType.Int);
        builder.Property(a => a.Reason).HasColumnType(ColumnDataType.Nvarchar300).IsRequired();
        builder.Property(a => a.Actor).HasColumnType(ColumnDataType.Varchar100).IsRequired();
        builder.Property(a => a.TraceId).HasColumnType(ColumnDataType.Varchar32);
        builder.Property(a => a.OccurredAtUtc).HasColumnType(ColumnDataType.DateTime2);

        builder.HasOne<PaymentInstruction>()
            .WithMany()
            .HasForeignKey(a => a.PaymentInstructionId)
            .HasConstraintName("FK_PaymentInstructionAudit_PaymentInstruction")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentInstructionStatusLookup>()
            .WithMany()
            .HasForeignKey(a => a.ToStatus)
            .HasConstraintName("FK_PaymentInstructionAudit_ToStatus")
            .OnDelete(DeleteBehavior.Restrict);

        // One audit row per status version: a change can't be recorded twice, and the history API reads them in order.
        builder.HasIndex(a => new { a.PaymentInstructionId, a.StatusVersion }).IsUnique().HasDatabaseName("UX_PaymentInstructionAudit_PaymentInstructionId_StatusVersion");
    }
}
