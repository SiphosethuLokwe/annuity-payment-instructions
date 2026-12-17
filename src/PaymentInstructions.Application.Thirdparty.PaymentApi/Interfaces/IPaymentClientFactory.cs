namespace PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;

/// <summary>Creates the Payment Service client (TFG client-factory pattern).</summary>
public interface IPaymentClientFactory
{
    IPaymentClient Create();
}
