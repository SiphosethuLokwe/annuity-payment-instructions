namespace PaymentInstructions.Application.Service.Models;

/// <summary>How a review decision ended. The review endpoint turns each into an HTTP response.</summary>
public enum ManualReviewResult
{
    /// <summary>Applied and saved.</summary>
    Resolved = 1,

    /// <summary>No instruction with that id.</summary>
    NotFound = 2,

    /// <summary>The instruction isn't in ManualReview (already resolved, or never needed review).</summary>
    NotInManualReview = 3,

    /// <summary>Someone or something changed the row after it was loaded (RowVersion); nothing was saved.</summary>
    ChangedByAnotherProcess = 4,
}
