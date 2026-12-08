using Xunit;

namespace Daoris.Hal.Tests;

// The machine's Windows reading (moved from the kernel's SchedulerTests with the reading itself).
public class WindowsMachineTests
{
    [Fact]
    public void The_windows_reading_gives_memory_and_disk_in_range()
    {
        if (!OperatingSystem.IsWindows()) return;
        var machine = new WindowsMachine();
        var reading = machine.Read();
        Assert.True(reading.MemoryFree > 0 && reading.Processors > 0, "memory and the processor count are read");
        Assert.True(machine.DiskFree(AppContext.BaseDirectory) > 0);
    }

    [Fact]
    public void The_windows_idle_share_is_read_between_two_samplings_of_the_system_times_and_never_closer_than_half_a_second()
    {
        if (!OperatingSystem.IsWindows()) return;
        ulong idle = 1000, total = 4000;
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var machine = new WindowsMachine(() => (idle, total / 2, total / 2), () => now);

        Assert.Null(machine.Read().ProcessorsIdle);   // the first sampling has nothing to compare with
        idle += 600; total += 1000;
        now += TimeSpan.FromMilliseconds(100);
        Assert.Null(machine.Read().ProcessorsIdle);   // too soon to sample again
        now += TimeSpan.FromSeconds(1);
        var reading = machine.Read();
        Assert.Equal(0.6 * Environment.ProcessorCount, reading.ProcessorsIdle!.Value, 6);
        Assert.Equal(now, reading.At);
    }
}
