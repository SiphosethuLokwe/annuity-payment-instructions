using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.PaymentInstructions;
using PaymentInstructions.Infrastructure.Persistence.Entities;

namespace PaymentInstructions.Infrastructure.Persistence.Configurations;

internal sealed class PaymentInstructionStatusLookupConfiguration : IEntityTypeConfiguration<PaymentInstructionStatusLookup>
{
    public void Configure(EntityTypeBuilder<PaymentInstructionStatusLookup> builder)
    {
        builder.ToTable(TableNames.PaymentInstructionStatus);
        builder.HasKey(s => s.Id).HasName("PK_PaymentInstructionStatus");
        builder.Property(s => s.Id).HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>().ValueGeneratedNever();
        builder.Property(s => s.Name).HasColumnType(ColumnDataType.Varchar20).IsRequired();
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("UX_PaymentInstructionStatus_Name");
        builder.HasData(Enum.GetValues<PaymentInstructionStatus>().Select(s => new PaymentInstructionStatusLookup { Id = s, Name = s.ToString() }));
    }
}
