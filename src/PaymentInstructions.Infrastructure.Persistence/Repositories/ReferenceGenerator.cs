using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.Entities;
using PaymentInstructions.Domain.Repository;
using PaymentInstructions.Infrastructure.Persistence.Context;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>References come from a SQL sequence, so they are unique across every instance without coordination.</summary>
internal sealed class ReferenceGenerator(PaymentInstructionsDbContext db) : IReferenceGenerator
{
    /// <summary>The next reference, for example <c>P-12345</c>. Each call uses up one number, even if the save later fails (gaps are fine).</summary>
    /// <remarks>Called by <c>CreateInstructionFromInboxHandler</c> before it creates the instruction.</remarks>
    public async Task<string> NextAsync(CancellationToken cancellationToken)
    {
        // ToListAsync rather than SingleAsync: EF must not wrap NEXT VALUE FOR in a subquery.
        List<long> values = await db.Database.SqlQueryRaw<long>(InstructionSql.NextPaymentReference).ToListAsync(cancellationToken);
        return $"{PaymentInstruction.ReferencePrefix}{values.Single()}";
    }
}
