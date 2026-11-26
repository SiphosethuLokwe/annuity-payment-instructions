using Gateway.Security;

namespace Gateway.RateLimiting;

// Each OAuth client gets its own window: azp (Keycloak), else client_id, else the caller's IP.
// Prefixes keep a client id from ever colliding with an IP address.
internal static class ClientPartitionKey
{
    private const string ClientPrefix = "client:";
    private const string IpPrefix = "ip:";
    private const string UnknownAddress = "unknown";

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
