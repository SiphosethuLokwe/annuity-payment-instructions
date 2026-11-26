using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Domain.PaymentInstructions;
using PaymentInstructions.Infrastructure.Persistence.Sql;

namespace PaymentInstructions.Infrastructure.Persistence.Repositories;

/// <summary>References come from a SQL sequence, so they are unique across every instance without coordination.</summary>
internal sealed class ReferenceGenerator(PaymentInstructionsDbContext db) : IReferenceGenerator
{
    public async Task<string> NextAsync(CancellationToken cancellationToken)
    {
        // ToListAsync rather than SingleAsync: EF must not wrap NEXT VALUE FOR in a subquery.
        List<long> values = await db.Database.SqlQueryRaw<long>(InstructionSql.NextPaymentReference).ToListAsync(cancellationToken);
        return $"{PaymentInstruction.ReferencePrefix}{values.Single()}";
    }
}
