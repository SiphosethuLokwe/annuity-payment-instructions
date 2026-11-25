namespace PaymentInstructions.Application.Abstractions;

public interface IReferenceGenerator
{
    /// <summary>Returns the next unique payment reference, for example P-10001.</summary>
    Task<string> NextAsync(CancellationToken cancellationToken);
}
