using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PaymentInstructions.Application.Authentication.Interfaces;
using PaymentInstructions.Application.HttpService.Interfaces;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Clients;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Constants;
using PaymentInstructions.Application.Thirdparty.PaymentApi.Interfaces;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.Application.Thirdparty.PaymentApi;

/// <summary>Builds the one <see cref="PaymentClient"/> and hands the same instance to every caller.</summary>
internal sealed class PaymentClientFactory(
    IResilientHttpClientFactory resilientHttpClientFactory,
    IAuthenticationClient authenticationClient,
    IPaymentInstructionMetrics metrics,
    ILoggerFactory loggerFactory) : IPaymentClientFactory
{
    private readonly ConcurrentDictionary<string, IPaymentClient> _clients = new();

    public IPaymentClient Create() =>
        _clients.GetOrAdd(
            PaymentClientConstants.HttpClientName,
            _ => new PaymentClient(resilientHttpClientFactory, authenticationClient, metrics, loggerFactory.CreateLogger<PaymentClient>()));
}
