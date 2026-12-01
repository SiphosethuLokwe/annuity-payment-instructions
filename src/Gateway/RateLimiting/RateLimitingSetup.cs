using System.Globalization;
using System.Threading.RateLimiting;
using Gateway.Configuration;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Gateway.RateLimiting;

/// <summary>Registers the per-client rate limit used by the gateway routes.</summary>
internal static class RateLimitingSetup
{
    private const string LogCategory = "Gateway.RateLimiting";

    /// <summary>
    /// Reads the <c>RateLimiting</c> settings (checked at startup) and registers the <c>PerClient</c> policy.
    /// A client over its limit gets 429 Too Many Requests with a <c>Retry-After</c> header.
    /// </summary>
    /// <remarks>
    /// Called from <c>Program.Build</c>. A route only uses the limit if it names the policy in appsettings
    /// (<c>"RateLimiterPolicy": "PerClient"</c>); both API routes do.
    /// </remarks>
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

    /// <summary>
    /// Picks the counter for this request (one per client, see <see cref="ClientPartitionKey"/>) and its limit:
    /// a fixed window of <c>PermitLimit</c> requests per <c>Window</c>.
    /// </summary>
    /// <remarks>
    /// Called by ASP.NET Core's rate limiter for each request on a route with the policy. The limiter for a
    /// given key is created the first time that key is seen and reused after that.
    /// </remarks>
    private static RateLimitPartition<string> PartitionPerClient(HttpContext context)
    {
        RateLimitingOptions options = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            ClientPartitionKey.Resolve(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                Window = options.Window,
                // No queue: a request over the limit is refused at once instead of being held until the next window.
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    /// <summary>
    /// Runs when a request is refused with 429: adds a <c>Retry-After</c> header (whole seconds until the window
    /// resets) and logs which client hit the limit.
    /// </summary>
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
