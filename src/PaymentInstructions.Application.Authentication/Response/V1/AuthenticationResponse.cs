using System.Text.Json.Serialization;

namespace PaymentInstructions.Application.Authentication.Response.V1;

/// <summary>The two fields we need from the token endpoint's JSON reply.</summary>
internal sealed record AuthenticationResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; init; } = string.Empty;

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; init; }
}
