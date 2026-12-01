namespace PaymentInstructions.Application.Service.Models;

public enum ManualReviewResult
{
    Resolved = 1,
    NotFound = 2,
    NotInManualReview = 3,
    ChangedByAnotherProcess = 4,
}
