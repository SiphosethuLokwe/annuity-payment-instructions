namespace PaymentInstructions.Application.HttpService.Interfaces;

/// <summary>Hands out the resilient client registered under a name with <c>AddResilientHttpClient</c>.</summary>
public interface IResilientHttpClientFactory
{
    IResilientHttpClient Create(string name);
}
