using System.Net;
using System.Security.Claims;
using Gateway.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace Gateway.Tests.RateLimiting;

/// <summary>
/// Unit tests for <see cref="ClientPartitionKey"/>: how the gateway decides whose "bucket" a request counts against
/// for rate limiting.
/// </summary>
/// <remarks>
/// Order of preference: the <c>azp</c> claim (the Keycloak client that asked for the token), then <c>client_id</c>,
/// then the caller's IP address. Limiting per client means one noisy system can't use up the limit for everyone else.
/// </remarks>
public sealed class ClientPartitionKeyTests
{
    [Fact]
    public void Resolve_AuthorizedPartyClaimPresent_UsesAzp()
    {
        HttpContext context = ContextWith(new Claim("azp", "client-a"), new Claim("client_id", "client-b"));

        Assert.Equal("client:client-a", ClientPartitionKey.Resolve(context));
    }

    [Fact]
    public void Resolve_OnlyClientIdClaim_UsesClientId()
    {
        HttpContext context = ContextWith(new Claim("client_id", "client-b"));

        Assert.Equal("client:client-b", ClientPartitionKey.Resolve(context));
    }

    [Fact]
    public void Resolve_NoClientClaims_UsesRemoteIp()
    {
        HttpContext context = ContextWith();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");

        Assert.Equal("ip:10.1.2.3", ClientPartitionKey.Resolve(context));
    }

    /// <summary>
    /// Guards the edge case where there is no client and no IP: it must still return a key (all such requests share
    /// "ip:unknown") rather than throw.
    /// </summary>
    [Fact]
    public void Resolve_NoClaimsAndNoRemoteIp_UsesUnknownPartition()
    {
        HttpContext context = ContextWith();

        Assert.Equal("ip:unknown", ClientPartitionKey.Resolve(context));
    }

    /// <summary>
    /// Builds a fake HTTP request whose signed-in user carries the given claims, as if the token had already been
    /// validated.
    /// </summary>
    private static DefaultHttpContext ContextWith(params Claim[] claims) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
}
