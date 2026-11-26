using PaymentInstructions.Application.BackgroundJobs;

namespace PaymentInstructions.UnitTests.Application.BackgroundJobs;

public sealed class ArchiveScheduleTests
{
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

    [Fact]
    public void IsDue_LaterInTheDayAfterARestart_IsTrue()
    {
        Assert.True(ArchiveSchedule.IsDue(TwoAm.AddHours(10), null, 2));
    }
}
