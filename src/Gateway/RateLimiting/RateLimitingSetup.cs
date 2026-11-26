using System.Globalization;
using System.Threading.RateLimiting;
using Gateway.Configuration;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Gateway.RateLimiting;

internal static class RateLimitingSetup
{
    private const string LogCategory = "Gateway.RateLimiting";

    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = OnRejectedAsync;
            limiter.AddPolicy(RateLimitPolicies.PerClient, PartitionPerClient);
        });

        return services;
    }

    private static RateLimitPartition<string> PartitionPerClient(HttpContext context)
    {
        RateLimitingOptions options = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            ClientPartitionKey.Resolve(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                Window = options.Window,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    private static ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        HttpContext httpContext = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            httpContext.Response.Headers[HeaderNames.RetryAfter] =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        ILogger logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        logger.LogInformation(
            "Rejected {Method} {Path} with 429 for partition {Partition}: rate limit exceeded",
            httpContext.Request.Method,
            httpContext.Request.Path,
            ClientPartitionKey.Resolve(httpContext));
        return ValueTask.CompletedTask;
    }
}
