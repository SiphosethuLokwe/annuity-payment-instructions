namespace PaymentInstructions.Application.BackgroundJobs;

/// <summary>Decides whether today's archive run is due. Kept separate from the worker so it can be unit tested.</summary>
internal static class ArchiveSchedule
{
    /// <summary>Due once per UTC day, at or after the configured hour.</summary>
    /// <remarks>
    /// Called by <see cref="ArchiveWorker"/> every minute. True only if it is past <paramref name="runAtHourUtc"/>
    /// and the archive hasn't already run today (<paramref name="lastRunDate"/>).
    /// </remarks>
    public static bool IsDue(DateTime nowUtc, DateOnly? lastRunDate, int runAtHourUtc) =>
        nowUtc.Hour >= runAtHourUtc && lastRunDate != DateOnly.FromDateTime(nowUtc);
}
