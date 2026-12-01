using PaymentInstructions.Application.BackgroundJobs;

namespace PaymentInstructions.UnitTests.Application.BackgroundJobs;

/// <summary>
/// Unit tests for <c>ArchiveSchedule.IsDue</c>: the archive job runs once a day, at or after the configured hour
/// (02:00 here).
/// </summary>
public sealed class ArchiveScheduleTests
{
    /// <summary>
    /// 30 Nov 2026 02:00 UTC, the configured run hour.
    /// </summary>
    private static readonly DateTime TwoAm = new(2026, 11, 30, 2, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void IsDue_BeforeTheHour_IsFalse()
    {
        Assert.False(ArchiveSchedule.IsDue(TwoAm.AddMinutes(-1), null, 2));
    }

    [Fact]
    public void IsDue_AtTheHourAndNotRunToday_IsTrue()
    {
        Assert.True(ArchiveSchedule.IsDue(TwoAm, DateOnly.FromDateTime(TwoAm.AddDays(-1)), 2));
    }

    [Fact]
    public void IsDue_AlreadyRunToday_IsFalse()
    {
        Assert.False(ArchiveSchedule.IsDue(TwoAm.AddHours(5), DateOnly.FromDateTime(TwoAm), 2));
    }

    /// <summary>
    /// If the service was down at 02:00 and restarts at noon without having run today, the job still runs: a missed
    /// night is caught up, not skipped.
    /// </summary>
    [Fact]
    public void IsDue_LaterInTheDayAfterARestart_IsTrue()
    {
        Assert.True(ArchiveSchedule.IsDue(TwoAm.AddHours(10), null, 2));
    }
}
