namespace PaymentInstructions.Application.Service.Models;

/// <summary>An operator's request to cancel one instruction, usually to correct it. Built by the cancel endpoint.</summary>
public sealed record CancelInstructionCommand
{
    public required Guid InstructionId { get; init; }

    /// <summary>Why, in the operator's words. Goes on the audit row, so no client personal data.</summary>
    public required string Reason { get; init; }

    /// <summary>Who cancelled, taken from the caller's token. Becomes the audit actor.</summary>
    public required string Actor { get; init; }
}
