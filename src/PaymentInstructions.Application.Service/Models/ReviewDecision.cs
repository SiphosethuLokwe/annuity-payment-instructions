namespace PaymentInstructions.Application.Service.Models;

/// <summary>What an operator decided about an instruction in ManualReview.</summary>
public enum ReviewDecision
{
    /// <summary>The provider confirmed it was not paid: send it again with the same reference.</summary>
    Resend = 1,

    /// <summary>The provider confirmed it was paid (for example on its settlement report).</summary>
    MarkSucceeded = 2,

    /// <summary>It will not be paid.</summary>
    Cancel = 3,
}
