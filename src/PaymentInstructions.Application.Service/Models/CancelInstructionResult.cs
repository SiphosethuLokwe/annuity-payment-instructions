namespace PaymentInstructions.Application.Service.Models;

/// <summary>How a cancel request ended. The cancel endpoint turns each into an HTTP response.</summary>
public enum CancelInstructionResult
{
    /// <summary>Cancelled and saved; the annuity is free for a corrected instruction.</summary>
    Cancelled = 1,

    /// <summary>It was Succeeded, so it is now CancelRequested: reconciliation asks the Payment Service to cancel it.</summary>
    CancelRequested = 5,

    /// <summary>No instruction with that id.</summary>
    NotFound = 2,

    /// <summary>Submitting or Unknown (may have been paid, we don't know yet), already being cancelled, or final.</summary>
    NotCancellable = 3,

    /// <summary>Something changed the row after it was loaded (RowVersion), for example the submit job claimed it; nothing was saved.</summary>
    ChangedByAnotherProcess = 4,
}
