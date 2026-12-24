using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's load, held to the load contract.</summary>
public sealed class SystemLoadTests : LoadChecks
{
    protected override ILoad Open() => new SystemLoad();

    [Theory]
    [InlineData(30, 50, 20, 40, 70)]   // kernel time holds idle time: busy is kernel and user less idle
    [InlineData(0, 10, 5, 15, 15)]
    [InlineData(70, 70, 0, 0, 70)]     // all idle
    public void The_machine_s_busy_time_is_its_kernel_and_user_time_less_its_idle_time(long idle, long kernel, long user, long busy, long total) =>
        Assert.Equal((TimeSpan.FromTicks(busy), TimeSpan.FromTicks(total)), SystemLoad.Times(idle, kernel, user));
}
