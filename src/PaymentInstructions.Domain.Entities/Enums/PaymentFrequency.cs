namespace PaymentInstructions.Domain.Entities.Enums;

/// <summary>How often the annuity is paid. Read from the activation event's <c>paymentFrequency</c> text.</summary>
public enum PaymentFrequency
{
    Monthly = 1,
    Quarterly = 2,
    Annually = 3,
}
