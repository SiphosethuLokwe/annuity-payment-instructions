using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

internal sealed class PaymentInstructionStatusCheckConfiguration : IEntityTypeConfiguration<PaymentInstructionStatusCheck>
{
    public void Configure(EntityTypeBuilder<PaymentInstructionStatusCheck> builder)
    {
        builder.ToTable(TableNames.PaymentInstructionStatusCheck);
        builder.HasKey(c => c.Id).HasName("PK_PaymentInstructionStatusCheck");

        builder.Property(c => c.Id).HasColumnType(ColumnDataType.BigInt).UseIdentityColumn();
        builder.Property(c => c.PaymentInstructionId).HasColumnType(ColumnDataType.UniqueIdentifier);
        builder.Property(c => c.Attempt).HasColumnType(ColumnDataType.Int);
        builder.Property(c => c.OutcomeCode).HasColumnType(ColumnDataType.Varchar100).IsRequired();
        builder.Property(c => c.Actor).HasColumnType(ColumnDataType.Varchar100).IsRequired();
        builder.Property(c => c.TraceId).HasColumnType(ColumnDataType.Varchar32);
        builder.Property(c => c.CheckedAtUtc).HasColumnType(ColumnDataType.DateTime2);

        builder.HasOne<PaymentInstruction>()
            .WithMany()
            .HasForeignKey(c => c.PaymentInstructionId)
            .HasConstraintName("FK_PaymentInstructionStatusCheck_PaymentInstruction")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.PaymentInstructionId, c.CheckedAtUtc }).HasDatabaseName("IX_PaymentInstructionStatusCheck_PaymentInstructionId_CheckedAtUtc");
    }
}
