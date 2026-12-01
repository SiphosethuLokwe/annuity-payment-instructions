using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

/// <summary>
/// The <c>dbo.InboxMessageStatus</c> lookup table: one row per <c>InboxMessageStatus</c> value (id and name), seeded from the enum.
/// </summary>
/// <remarks>
/// The status columns store a tinyint; this table gives each number its name, so a foreign key stops an unknown
/// status being saved and the SSMS views can show "Pending" instead of 1. A new enum value becomes a new seed row
/// in the next migration.
/// </remarks>
internal sealed class InboxMessageStatusLookupConfiguration : IEntityTypeConfiguration<InboxMessageStatusLookup>
{
    /// <summary>Called by EF Core when it builds the model.</summary>
    public void Configure(EntityTypeBuilder<InboxMessageStatusLookup> builder)
    {
        builder.ToTable(TableNames.InboxMessageStatus);
        builder.HasKey(s => s.Id).HasName("PK_InboxMessageStatus");
        builder.Property(s => s.Id).HasColumnType(ColumnDataType.TinyInt).HasConversion<byte>().ValueGeneratedNever();
        builder.Property(s => s.Name).HasColumnType(ColumnDataType.Varchar20).IsRequired();
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("UX_InboxMessageStatus_Name");
        builder.HasData(Enum.GetValues<InboxMessageStatus>().Select(s => new InboxMessageStatusLookup { Id = s, Name = s.ToString() }));
    }
}
