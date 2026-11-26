namespace PaymentInstructions.Application.BackgroundJobs;

internal static class ArchiveSchedule
{
    /// <summary>Due once per UTC day, at or after the configured hour.</summary>
    public static bool IsDue(DateTime nowUtc, DateOnly? lastRunDate, int runAtHourUtc) =>
        nowUtc.Hour >= runAtHourUtc && lastRunDate != DateOnly.FromDateTime(nowUtc);
}
