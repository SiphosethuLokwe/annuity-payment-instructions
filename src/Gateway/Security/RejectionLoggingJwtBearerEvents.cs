using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Gateway.Security;

// Logs why a request was turned away. Only the failure type, path and client id are written;
// the token itself and the validator's message text never reach the logs.
internal sealed class RejectionLoggingJwtBearerEvents(ILogger<RejectionLoggingJwtBearerEvents> logger) : JwtBearerEvents
{
    private const string MissingToken = "MissingToken";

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
