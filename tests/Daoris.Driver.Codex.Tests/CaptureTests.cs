using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class CaptureTests
{
    [Fact]
    public void The_recorded_thread_resumes_with_its_door_usage_and_live_turn_after_a_stale_interrupt()
    {
        var runs = Captured.Play().ToArray();
        Assert.Equal([5, 3], runs.Select(r => r.Turns.Count));
        var reports = runs.SelectMany(r => r.Reports).ToArray();
        Assert.Equal(Enumerable.Range(1, 8), reports.OfType<Ran>().Select(r => r.Turn));
        Assert.Equal(Enumerable.Range(1, 8).Select(n => new TurnEnded(n, "yielded")), reports.OfType<TurnEnded>());
        Assert.Equal(Enumerable.Range(1, 5), runs[0].Accepted.Keys.Select(a => a.Turn));
        Assert.All(runs[0].Accepted.Keys, act => Assert.Contains(reports.OfType<ActDone>(), d => d.Act == act));
        var door = Assert.Single(runs[1].Reports.OfType<ActProposed>());
        Assert.Equal((ActClass.Door, Session.HandBack, "violet"), (door.Class, door.Door, door.Input));
        Assert.Equal(new SayTaken(8), Assert.Single(reports.OfType<SayTaken>()));
        // Resume usage is the change from the final cold snapshot, less the change in cached input.
        Assert.Equal(new Usage(6, 132787 - 109973 - (121309 - 98616), 449 - 392), runs[1].Reports.OfType<Usage>().First());
    }
}
