using PaymentInstructions.Domain.Entities.Enums;

namespace PaymentInstructions.Domain.Entities;

public sealed record StatusTransition
{
    public required PaymentInstructionStatus? From { get; init; }

    public required PaymentInstructionStatus To { get; init; }

    public required int StatusVersion { get; init; }

    public required string Reason { get; init; }

    public required string Actor { get; init; }

    public required DateTime OccurredAtUtc { get; init; }
}
