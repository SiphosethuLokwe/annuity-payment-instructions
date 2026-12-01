using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Gateway.Security;

// Logs why a request was turned away. Only the failure type, path and client id are written;
// the token itself and the validator's message text never reach the logs.
internal sealed class RejectionLoggingJwtBearerEvents(ILogger<RejectionLoggingJwtBearerEvents> logger) : JwtBearerEvents
{
    private const string MissingToken = "MissingToken";

    /// <summary>
    /// Called when a request is about to get 401: no token, or a token that failed a check (bad signature,
    /// wrong issuer or audience, expired). Logs the type of failure, for example
    /// <c>SecurityTokenExpiredException</c>, or <c>MissingToken</c> when there was none.
    /// </summary>
    public override Task Challenge(JwtBearerChallengeContext context)
    {
        string reason = context.AuthenticateFailure?.GetType().Name ?? MissingToken;
        logger.LogInformation(
            "Rejected {Method} {Path} with 401: {Reason}",
            context.Request.Method,
            context.Request.Path,
            reason);
        return base.Challenge(context);
    }

    /// <summary>
    /// Called when the token is valid but the route's policy refused it (403). With our policies that means the
    /// required scope is missing. Logs the client id, so you can see which client needs the scope in Keycloak.
    /// </summary>
    public override Task Forbidden(ForbiddenContext context)
    {
        string? clientId = context.HttpContext.User.FindFirst(ClientClaimTypes.AuthorizedParty)?.Value
            ?? context.HttpContext.User.FindFirst(ClientClaimTypes.ClientId)?.Value;
        logger.LogInformation(
            "Rejected {Method} {Path} with 403 for client {ClientId}: required scope missing",
            context.Request.Method,
            context.Request.Path,
            clientId);
        return base.Forbidden(context);
    }
}
