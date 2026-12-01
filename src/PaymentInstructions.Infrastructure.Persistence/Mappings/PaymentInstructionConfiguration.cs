using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Application.Constants;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

internal sealed class PaymentInstructionConfiguration : IEntityTypeConfiguration<PaymentInstruction>
{
    public void Configure(EntityTypeBuilder<PaymentInstruction> builder)
    {
        builder.ToTable(TableNames.PaymentInstruction);
        builder.HasKey(p => p.Id).HasName("PK_PaymentInstruction");
        builder.Ignore(p => p.RecordedTransitions);
        builder.Ignore(p => p.RecordedChecks);
        builder.Ignore(p => p.IsFinal);

        ConfigureColumns(builder);
        ConfigureStatus(builder);
        ConfigureIndexes(builder);
    }

    private static void ConfigureColumns(EntityTypeBuilder<PaymentInstruction> builder)
    {
        builder.Property(p => p.Id).HasColumnType(ColumnDataType.UniqueIdentifier).ValueGeneratedNever();
        builder.Property(p => p.Reference).HasColumnType(ColumnDataType.Varchar20).IsRequired();
        builder.Property(p => p.SourceEventId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(p => p.AnnuityId).HasColumnType(ColumnDataType.Varchar50).IsRequired();
        builder.Property(p => p.ClientId).HasColumnType(ColumnDataType.Varchar50).IsRequired();
        builder.Property(p => p.Amount).HasColumnType(ColumnDataType.Decimal18Scale2);
        builder.Property(p => p.Currency).HasColumnType(ColumnDataType.Char3).IsRequired();
        builder.Property(p => p.Frequency)
            .HasColumnType(ColumnDataType.Varchar10)
            .HasConversion(f => PaymentFrequencyCodes.ToCode(f), code => PaymentFrequencyCodes.FromCode(code))
            .IsRequired();
        builder.Property(p => p.PaymentDay).HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>();
        builder.Property(p => p.BankAccountId).HasColumnType(ColumnDataType.Varchar50).IsRequired();
        builder.Property(p => p.StatusVersion).HasColumnType(ColumnDataType.Int);
        builder.Property(p => p.SubmissionAttempts).HasColumnType(ColumnDataType.Int);
        builder.Property(p => p.ReconciliationAttempts).HasColumnType(ColumnDataType.Int);
        builder.Property(p => p.NextAttemptAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(p => p.LeaseExpiresAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(p => p.ExternalPaymentId).HasColumnType(ColumnDataType.Varchar100);
        builder.Property(p => p.TraceParent).HasColumnType(ColumnDataType.Varchar55);
        builder.Property(p => p.LastErrorCode).HasColumnType(ColumnDataType.Varchar100);
        builder.Property(p => p.CreatedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(p => p.UpdatedAtUtc).HasColumnType(ColumnDataType.DateTime2);
        builder.Property(p => p.RowVersion).HasColumnType(ColumnDataType.RowVersion).IsRowVersion();
    }

    private static void ConfigureStatus(EntityTypeBuilder<PaymentInstruction> builder)
    {
        builder.Property(p => p.Status).HasColumnName("StatusId").HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>();
        builder.HasOne<PaymentInstructionStatusLookup>()
            .WithMany()
            .HasForeignKey(p => p.Status)
            .HasConstraintName("FK_PaymentInstruction_PaymentInstructionStatus")
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureIndexes(EntityTypeBuilder<PaymentInstruction> builder)
    {
        builder.HasIndex(p => p.Reference).IsUnique().HasDatabaseName("UX_PaymentInstruction_Reference");
        builder.HasIndex(p => p.SourceEventId).IsUnique().HasDatabaseName("UX_PaymentInstruction_SourceEventId");

        // One active instruction per annuity: Failed (5) and Cancelled (7) do not count.
        builder.HasIndex(p => p.AnnuityId)
            .IsUnique()
            .HasFilter("[StatusId] <> 5 AND [StatusId] <> 7")
            .HasDatabaseName("UX_PaymentInstruction_ActivePerAnnuity");

        // Workers only ever search unfinished rows (Pending 1, Submitting 2, Unknown 3).
        builder.HasIndex(p => new { p.Status, p.NextAttemptAtUtc })
            .HasFilter("[StatusId] IN (1, 2, 3)")
            .IncludeProperties(p => p.LeaseExpiresAtUtc)
            .HasDatabaseName("IX_PaymentInstruction_Due");
    }
}
