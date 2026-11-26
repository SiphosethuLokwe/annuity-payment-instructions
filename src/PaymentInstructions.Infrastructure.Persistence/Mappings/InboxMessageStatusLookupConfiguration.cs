using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentInstructions.Domain.Entities.Enums;
using PaymentInstructions.Domain.Entities.Lookups;
using PaymentInstructions.Infrastructure.Persistence.Constants;

namespace PaymentInstructions.Infrastructure.Persistence.Mappings;

internal sealed class InboxMessageStatusLookupConfiguration : IEntityTypeConfiguration<InboxMessageStatusLookup>
{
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
