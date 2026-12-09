using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>Rates from two readings: pure, the asker picks the period.</summary>
public sealed class LoadTests
{
    [Theory]
    [InlineData(0, 0, 1000, 1000, 1.0)]     // one processor all the while
    [InlineData(0, 0, 1000, 2500, 2.5)]     // two and a half
    [InlineData(0, 400, 2000, 400, 0.0)]    // idle
    [InlineData(500, 100, 500, 900, 0.0)]   // no time between: no rate
    [InlineData(1000, 0, 500, 100, 0.0)]    // readings out of order: no rate
    public void The_processors_used_between_two_readings_are_the_processor_time_over_the_time_between(int earlierAt, int earlierProcessor, int laterAt, int laterProcessor, double expected)
    {
        Usage Reading(int at, int processor) => new(TimeSpan.FromMilliseconds(at), 0, 0, TimeSpan.FromMilliseconds(processor), 0);
        Assert.Equal(expected, Usage.Processors(Reading(earlierAt, earlierProcessor), Reading(laterAt, laterProcessor)), 6);
    }

    [Theory]
    [InlineData(0, 0, 250, 1000, 0.25)]     // a quarter of every processor's time
    [InlineData(100, 1000, 1100, 2000, 1.0)]
    [InlineData(100, 1000, 100, 2000, 0.0)]
    [InlineData(0, 1000, 0, 1000, 0.0)]     // no processor time between: no share
    [InlineData(500, 2000, 100, 1000, 0.0)] // readings out of order: no share
    public void The_machine_s_busy_share_between_two_readings_is_its_busy_time_over_all_its_processor_time(int earlierBusy, int earlierTime, int laterBusy, int laterTime, double expected)
    {
        MachineLoad Reading(int busy, int time) => new(TimeSpan.Zero, 1 << 30, 1 << 29, TimeSpan.FromMilliseconds(busy), TimeSpan.FromMilliseconds(time), 4);
        Assert.Equal(expected, MachineLoad.Busy(Reading(earlierBusy, earlierTime), Reading(laterBusy, laterTime)), 6);
    }
}
