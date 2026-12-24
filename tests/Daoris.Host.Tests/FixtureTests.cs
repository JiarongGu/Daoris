using Daoris.Configuration;
using Daoris.Testing;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>What a run leaves on the disk, and how long its tests wait, when it could not end by itself.</summary>
public sealed class FixtureTests : HostFixture
{
    [Fact]
    public void A_folder_goes_once_its_process_has_ended_and_no_other_goes_with_it()
    {
        using var outer = new Scratch();
        string Made(string name) => Directory.CreateDirectory(outer.Sub(name)).FullName;
        var left = Made($"host-{Guid.NewGuid():N}.scratch-{int.MaxValue}");
        File.WriteAllText(Path.Combine(left, "record.db"), "");
        string[] kept = [
            Made($"host-{Guid.NewGuid():N}.scratch-{Environment.ProcessId}"),
            Made($"host-{Guid.NewGuid():N}.scratch-9999999999"),
            Made($"notes-{Guid.NewGuid():N}.{int.MaxValue}"),
            Made($"host-{Guid.NewGuid():N}"), Made($"notes.{int.MaxValue}")
        ];
        using var mine = new Scratch(outer.Path + Path.DirectorySeparatorChar);
        Assert.False(Directory.Exists(left));
        Assert.All([.. kept, mine.Path], folder => Assert.True(Directory.Exists(folder), folder));
    }

    // Each of these waited out the test's own bound and then said only that it was cancelled.
    [Theory]
    [InlineData("window")]
    [InlineData("fact")]
    [InlineData("console")]
    public async Task A_wait_on_a_host_that_fell_ends_with_the_reason_it_fell(string wait)
    {
        var reason = new IOException("the disk is gone");
        host = new(home, [], policy, new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry) { OpenStore = _ => throw reason };
        var started = DateTime.UtcNow;
        var told = await Assert.ThrowsAnyAsync<Exception>(() => wait switch
        {
            "window" => Open(),
            "fact" => Started(),
            _ => Connect().Ask(new("open", "home")),
        });
        Assert.Contains(reason.Message, told.ToString());
        Assert.False(bound.IsCancellationRequested);
        Assert.InRange(DateTime.UtcNow - started, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        running = Task.CompletedTask;

        async Task Started()
        {
            running = host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token);
            await Written("any");
        }
    }
}
