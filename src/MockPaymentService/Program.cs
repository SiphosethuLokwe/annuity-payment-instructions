using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using MockPaymentService.Behaviour;
using MockPaymentService.Configuration;
using MockPaymentService.Http;
using MockPaymentService.Payments;
using MockPaymentService.Security;

namespace MockPaymentService;

// A named class (not top-level statements) so test projects that host both this mock and the
// core service can tell the two Program types apart in WebApplicationFactory<TEntryPoint>.
public sealed class Program
{
    /// <summary>Never created; only the static methods are used.</summary>
    private Program()
    {
    }

    /// <summary>Entry point: builds the mock and runs it until the process is stopped.</summary>
    public static void Main(string[] args)
    {
        WebApplication app = Build(args);
        app.Run();
    }

    /// <summary>
    /// Wires up the mock Payment Service: token checks, the payment endpoints, the test controls under /admin
    /// and a health check.
    /// </summary>
    private static WebApplication Build(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        builder.Services.AddOptions<MockBehaviourOptions>()
            .Bind(builder.Configuration.GetSection(MockBehaviourOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        // Like the real provider, every payment call needs a Keycloak token with the right scope.
        builder.Services.AddPaymentServiceSecurity(builder.Configuration);
        // Leave null fields out of responses (for example no paymentId on a rejection).
        builder.Services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
        builder.Services.AddProblemDetails();
        builder.Services.AddHealthChecks();
        // Injected so tests can control time for the delays.
        builder.Services.AddSingleton(TimeProvider.System);
        // Singletons: the ledger and the behaviour queue are the mock's in-memory state, shared by all requests
        // and lost on restart.
        builder.Services.AddSingleton<PaymentLedger>();
        builder.Services.AddSingleton<BehaviourQueue>();
        builder.Services.AddSingleton<PaymentSubmissionService>();
        // Stateless, so one instance serves every request.
        builder.Services.AddSingleton<IValidator<SubmitPaymentRequest>, SubmitPaymentRequestValidator>();

        WebApplication app = builder.Build();

        // No rate limiting here: the gateway only sits in front of our own API, not this mock.
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();

        // Liveness only, anonymous, so Docker can check it without a token.
        app.MapHealthChecks(Routes.HealthLive, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapPaymentEndpoints();
        app.MapAdminEndpoints();

        return app;
    }
}
