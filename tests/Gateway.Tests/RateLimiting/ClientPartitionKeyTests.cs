using System.Net;
using System.Security.Claims;
using Gateway.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace Gateway.Tests.RateLimiting;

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

    [Fact]
    public void Resolve_NoClaimsAndNoRemoteIp_UsesUnknownPartition()
    {
        HttpContext context = ContextWith();

        Assert.Equal("ip:unknown", ClientPartitionKey.Resolve(context));
    }

    private static DefaultHttpContext ContextWith(params Claim[] claims) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
}
