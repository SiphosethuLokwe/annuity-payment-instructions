using Gateway.Security;

namespace Gateway.RateLimiting;

// Each OAuth client gets its own window: azp (Keycloak), else client_id, else the caller's IP.
// Prefixes keep a client id from ever colliding with an IP address.
internal static class ClientPartitionKey
{
    private const string ClientPrefix = "client:";
    private const string IpPrefix = "ip:";
    private const string UnknownAddress = "unknown";

    /// <summary>
    /// Returns the key the rate limiter counts this request against: <c>client:&lt;id&gt;</c> when the token names
    /// a client, otherwise <c>ip:&lt;address&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Called by <see cref="RateLimitingSetup"/> for every request, and again to name the client in the 429 log.
    /// Counting per client rather than per IP means two services behind the same proxy don't share one limit,
    /// and one busy client can't use up another's allowance.
    /// </remarks>
    public static string Resolve(HttpContext context)
    {
        string? clientId = context.User.FindFirst(ClientClaimTypes.AuthorizedParty)?.Value
            ?? context.User.FindFirst(ClientClaimTypes.ClientId)?.Value;
        if (!string.IsNullOrWhiteSpace(clientId))
        {
            return ClientPrefix + clientId;
        }

        return IpPrefix + (context.Connection.RemoteIpAddress?.ToString() ?? UnknownAddress);
    }
}
