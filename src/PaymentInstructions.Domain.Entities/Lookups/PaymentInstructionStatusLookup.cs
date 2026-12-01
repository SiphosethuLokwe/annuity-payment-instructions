using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities.Lookups;

/// <summary>
/// One row of the <c>PaymentInstructionStatus</c> lookup table: a status number and its name. The table is seeded
/// from <see cref="PaymentInstructionStatus"/> by the migrations.
/// </summary>
/// <remarks>
/// It exists so the status columns on <c>PaymentInstruction</c> and <c>PaymentInstructionAudit</c> have a foreign key
/// (the database refuses an unknown status number) and so SQL readers can see "Unknown" instead of 3. Code never
/// loads it.
/// </remarks>
public sealed class PaymentInstructionStatusLookup
{
    public required PaymentInstructionStatus Id { get; init; }

    public required string Name { get; init; }
}
