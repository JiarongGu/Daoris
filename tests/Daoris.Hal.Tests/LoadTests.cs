using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The busy share from two readings: pure, the asker picks the period.</summary>
public sealed class LoadTests
{
    [Theory]
    [InlineData(0, 0, 250, 1000, 0.25)]     // a quarter of every processor's time
    [InlineData(100, 1000, 1100, 2000, 1.0)]
    [InlineData(100, 1000, 100, 2000, 0.0)]
    [InlineData(0, 1000, 0, 1000, 0.0)]     // no processor time between: no share
    [InlineData(500, 2000, 100, 1000, 0.0)] // readings out of order: no share
    public void The_machine_s_busy_share_between_two_readings_is_its_busy_time_over_all_its_processor_time(int earlierBusy, int earlierTime, int laterBusy, int laterTime, double expected)
    {
        MachineLoad Reading(int busy, int time) => new(1 << 30, 1 << 29, TimeSpan.FromMilliseconds(busy), TimeSpan.FromMilliseconds(time), 4);
        Assert.Equal(expected, MachineLoad.Busy(Reading(earlierBusy, earlierTime), Reading(laterBusy, laterTime)), 6);
    }
}
