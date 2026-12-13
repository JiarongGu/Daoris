using System.Collections.Immutable;
using System.Threading.Channels;
using Daoris.Configuration;
using Xunit;

namespace Daoris.Runtime.Tests;

/// <summary>The observations come from the provider side, independently of what the driver reports.</summary>
public abstract class DriverContract : IRunSink
{
    public const string HandBackResult = "built, and the checks pass";
    public enum Scene { Acts, Interrupt, Broken, RefusedMark, Restricted }
    protected sealed record Trial(IDriver Driver, IMachine Machine, Func<IEnumerable<string>> Doors, Func<IEnumerable<ActId>> Happened,
        Func<string?> Refusal, Func<int> Launches);
    protected abstract Trial Arrange(Scene scene, ActClass? act);

    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly CancellationToken ct = Patience.Token;
    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));

    public static IEnumerable<object?[]> Cases()
    {
        foreach (var of in Enum.GetValues<ActClass>()) yield return [Scene.Acts, of];
        yield return [Scene.Broken, null];
        yield return [Scene.RefusedMark, null];
        yield return [Scene.Interrupt, null];
        yield return [Scene.Restricted, ActClass.Run];
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task The_driver_keeps_the_order_of_a_run_and_the_promises_of_its_card(Scene scene, ActClass? of)
    {
        var trial = Arrange(scene, of);
        var card = trial.Driver.Describe();
        var restricted = scene == Scene.Restricted;
        var refuse = scene == Scene.RefusedMark;
        if (restricted && !card.Restrictable || refuse && !card.Resumes) return;
        var doors = ImmutableSortedDictionary<string, RunDoor>.Empty;
        if (of == ActClass.Door) doors = doors.Add(Session.HandBack, RunDoor.Of(Session.HandBack, new(RuntimeService.HandBack, DoorIs.Tool, Cell.Allow)));
        var start = new RunStart("s", 1, new Cast(card.Provider, card.Models[0].Name), restricted ? Harness.Restricted : Harness.Full, doors,
            [], card.Seeding == Seeding.Plain ? "" : null, refuse ? "missing" : null, "/work", ImmutableSortedDictionary<string, string>.Empty);
        Task<IRun> Open() => trial.Driver.Open(start, this, trial.Machine, ct).WaitAsync(ct);
        if (refuse) await Assert.ThrowsAsync<MarkRefusedException>(Open);
        else
        {
            var run = await Open();
            try
            {
                await Next<Report.Ready>();
                for (var n = 1; n <= (scene == Scene.Interrupt ? 2 : 1); n++)
                {
                    var turning = run.Turn(n, new Entry(n, Entry.Brief, "go"), ct);
                    await Next<Report.Ran>();
                    if (scene == Scene.Broken) Assert.Equal("{?", (await Next<Report.Malformed>()).Raw);
                    else if (scene == Scene.Interrupt)
                    {
                        await run.Interrupt(n, ct).WaitAsync(ct);
                        Assert.Equal("interrupted", (await Next<Report.TurnEnded>()).Reason);
                        if (card.MidTurn)
                        {
                            await run.Say(n, new Entry(3, Entry.Message, "late"), ct).WaitAsync(ct);
                            Assert.Equal(3, (await Next<Report.SayNotTaken>()).Entry);
                        }
                    }
                    else await Acts(run, trial, of!.Value, restricted);
                    await turning.WaitAsync(ct);
                }
                if (scene == Scene.Broken) await Next<Report.RunEnded>();
            }
            finally { await run.DisposeAsync().AsTask().WaitAsync(ct); }
            if (scene != Scene.Broken) await Next<Report.RunEnded>();
            Assert.Equal(1, trial.Launches());
            Assert.Equal(doors.Keys, trial.Doors());
        }
        Assert.False(reports.Reader.TryRead(out _));
    }

    async Task Acts(IRun run, Trial trial, ActClass of, bool restricted)
    {
        const string why = "declined for this turn";
        var card = trial.Driver.Describe();
        var caught = restricted ? Catch.Unseen : card.Caught(of);
        var door = of == ActClass.Door;
        if (door) Assert.Equal(Catch.Decided, caught);
        var ids = new List<ActId>();
        var done = new List<ActId>();
        while (await reports.Reader.ReadAsync(ct) is { } report && report is not Report.TurnEnded)
        {
            if (report is Report.Text or Report.Thought or Report.Partial or Report.Ran or Report.Usage or Report.Fill) continue;
            if (report is Report.ActDone end) { done.Add(end.Act); continue; }
            var act = Assert.IsType<Report.ActProposed>(report);
            if (door) Assert.Equal(HandBackResult, act.Input);
            Assert.Equal((of, 1, 1, door ? Session.HandBack : null), (act.Class, act.Act.Run, act.Act.Turn, act.Door));
            ids.Add(act.Act);
            if (caught == Catch.Seen) continue;
            Assert.Empty(trial.Happened());
            Assert.False(reports.Reader.TryPeek(out var pending) && pending is Report.TurnEnded);
            if (door) await run.Result(act.Act, ActEnd.Refused, why, ct).WaitAsync(ct);
            else await run.Decide(act.Act, false, why, ct).WaitAsync(ct);
        }
        Assert.Distinct(ids);
        Assert.Equal(caught == Catch.Unseen, ids.Count == 0);
        Assert.Equal<ActId>(caught == Catch.Seen ? ids : [], done);
        if (caught == Catch.Seen) Assert.Equal(done, trial.Happened());
        if (caught == Catch.Decided || restricted) Assert.Empty(trial.Happened());
        if (caught == Catch.Decided && (door || card.NativeRefusalReason)) Assert.Equal(why, trial.Refusal());
    }
}
