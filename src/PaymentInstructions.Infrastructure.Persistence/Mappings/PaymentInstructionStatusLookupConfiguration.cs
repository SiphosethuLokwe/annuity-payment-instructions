using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>
/// The <c>dbo.PaymentInstructionStatus</c> lookup table: one row per <c>PaymentInstructionStatus</c> value (id and name), seeded from the enum.
/// </summary>
/// <remarks>
/// The status columns store a tinyint; this table gives each number its name, so a foreign key stops an unknown
/// status being saved and the SSMS views can show "Pending" instead of 1. A new enum value becomes a new seed row
/// in the next migration.
/// </remarks>
internal sealed class PaymentInstructionStatusLookupConfiguration : IEntityTypeConfiguration<PaymentInstructionStatusLookup>
{
    /// <summary>Called by EF Core when it builds the model.</summary>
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
