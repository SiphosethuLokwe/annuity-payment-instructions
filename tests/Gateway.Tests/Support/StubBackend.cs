using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Gateway.Tests.Support;

// A real Kestrel server on a random loopback port standing in for the core service, so the
// test exercises YARP's actual HTTP forwarding.
public sealed class StubBackend : IAsyncLifetime
{
    private WebApplication? _app;

    public string Address { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.MapFallback((HttpRequest request) => TypedResults.Ok(new EchoedRequest
        {
            Path = $"{request.Path}{request.QueryString}",
            Authorization = request.Headers[HeaderNames.Authorization].ToString(),
        }));

        await _app.StartAsync();
        IServerAddressesFeature addresses = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>();
        Address = addresses.Addresses.Single();
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}

public sealed record EchoedRequest
{
    public required string Path { get; init; }
    public required string Authorization { get; init; }
}
