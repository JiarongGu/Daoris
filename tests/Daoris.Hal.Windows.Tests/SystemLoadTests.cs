using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's load, held to the load contract.</summary>
public sealed class SystemLoadTests : LoadChecks, IDisposable
{
    static readonly IPaths Paths = new WindowsPaths();
    readonly Scratch scratch = new();

    protected override (ILoad Load, FilePath Folder, ManualClock Clock) Open()
    {
        var clock = new ManualClock();
        return (new SystemLoad(clock), Paths.FromSystem(scratch.Path), clock);
    }

    public void Dispose() => scratch.Dispose();

    [Theory]
    [InlineData(30, 50, 20, 40, 70)]   // kernel time holds idle time: busy is kernel and user less idle
    [InlineData(0, 10, 5, 15, 15)]
    [InlineData(70, 70, 0, 0, 70)]     // all idle
    public void The_machine_s_busy_time_is_its_kernel_and_user_time_less_its_idle_time(long idle, long kernel, long user, long busy, long total) =>
        Assert.Equal((TimeSpan.FromTicks(busy), TimeSpan.FromTicks(total)), SystemLoad.Times(idle, kernel, user));

    [Fact]
    public void A_folder_whose_name_ends_in_a_dot_reads_its_own_volume()
    {
        var dotted = @"\\?\" + scratch.Sub("cache.");   // a name the files contract keeps as written
        Directory.CreateDirectory(dotted);
        try { Assert.InRange(new SystemLoad().Disk(Paths.FromSystem(scratch.Path) / "cache.").Total, 1, long.MaxValue); }
        finally { Directory.Delete(dotted); }
    }
}
