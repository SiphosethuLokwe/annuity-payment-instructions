using System.Text.Json.Serialization;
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
    private Program()
    {
    }

    public static void Main(string[] args)
    {
        WebApplication app = Build(args);
        app.Run();
    }

    private static WebApplication Build(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        builder.Services.AddOptions<MockBehaviourOptions>()
            .Bind(builder.Configuration.GetSection(MockBehaviourOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddPaymentServiceSecurity(builder.Configuration);
        builder.Services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
        builder.Services.AddProblemDetails();
        builder.Services.AddHealthChecks();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<PaymentLedger>();
        builder.Services.AddSingleton<BehaviourQueue>();
        builder.Services.AddSingleton<PaymentSubmissionService>();

        WebApplication app = builder.Build();

        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks(Routes.HealthLive, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapPaymentEndpoints();
        app.MapAdminEndpoints();

        return app;
    }
}
