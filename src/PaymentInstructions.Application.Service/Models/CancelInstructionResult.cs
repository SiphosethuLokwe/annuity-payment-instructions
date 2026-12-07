namespace PaymentInstructions.Application.Service.Models;

/// <summary>How a cancel request ended. The cancel endpoint turns each into an HTTP response.</summary>
public enum CancelInstructionResult
{
    /// <summary>Cancelled and saved; the annuity is free for a corrected instruction.</summary>
    Cancelled = 1,

    /// <summary>No instruction with that id.</summary>
    NotFound = 2,

    /// <summary>Not Pending or ManualReview: it may have reached the Payment Service, or it is already final.</summary>
    NotCancellable = 3,

    /// <summary>Something changed the row after it was loaded (RowVersion), for example the submit job claimed it; nothing was saved.</summary>
    ChangedByAnotherProcess = 4,
}
