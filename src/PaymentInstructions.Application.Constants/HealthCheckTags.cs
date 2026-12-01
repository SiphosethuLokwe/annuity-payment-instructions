namespace PaymentInstructions.Application.Constants;

/// <summary>Tags for health checks.</summary>
public static class HealthCheckTags
{
    /// <summary>
    /// Checks with this tag (database, Kafka) decide <c>/health/ready</c>: the app only takes traffic when they pass.
    /// <c>/health/live</c> ignores them, so a database outage doesn't make the orchestrator restart the app.
    /// </summary>
    public const string Ready = "ready";
}
