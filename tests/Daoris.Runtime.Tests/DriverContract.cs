using System.Collections.Immutable;
using System.Threading.Channels;
using Daoris.Configuration;
using Xunit;

namespace Daoris.Runtime.Tests;

/// <summary>One fixture per driver. The observations come from the provider side, independently of what the driver reports.</summary>
public abstract class DriverContract : IRunSink
{
    protected enum Scene { Acts, Interrupt, Broken, RefusedMark }
    protected sealed record Trial(IDriver Driver, IMachine Machine, Func<IEnumerable<string>> Doors, Func<IEnumerable<ActId>> Happened,
        Func<string?> Refusal, Func<int> Launches);
    protected abstract Trial Arrange(Scene scene, ActClass? act = null);

    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly CancellationToken ct = Patience.Token;
    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);

    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));

    async Task<IRun> Open(Trial trial, Harness harness = Harness.Full, string? mark = null, bool door = false)
    {
        var card = trial.Driver.Describe();
        var doors = ImmutableSortedDictionary<string, RunDoor>.Empty;
        if (door) doors = doors.Add(Session.HandBack, RunDoor.Of(Session.HandBack, RuntimeService.HandBack));
        var start = new RunStart("s", 1, new Cast(card.Provider, card.Models[0].Name), harness, doors, [], card.Seeding == Seeding.Plain ? "" : null,
            mark, "/work", ImmutableSortedDictionary<string, string>.Empty);
        return await trial.Driver.Open(start, this, trial.Machine, ct).WaitAsync(ct);
    }

    Task Turn(IRun run, int number) => run.Turn(number, new Entry(number, Entry.Brief, "go"), ct).WaitAsync(ct);

    public static TheoryData<ActClass> Classes => new(Enum.GetValues<ActClass>());

    [Theory]
    [MemberData(nameof(Classes))]
    public async Task A_decided_class_waits_and_a_refused_act_never_happens_a_seen_act_needs_no_reply(ActClass of)
    {
        var trial = Arrange(Scene.Acts, of);
        var card = trial.Driver.Describe();
        var caught = card.Caught(of);
        var door = of == ActClass.Door;
        if (door) Assert.Equal(Catch.Decided, caught);
        const string why = "declined for this turn";
        await using (var run = await Open(trial, door: door))
        {
            await Next<Report.Ready>();
            var turning = Turn(run, 1);
            await Next<Report.Ran>();
            var ids = new HashSet<ActId>();
            var done = new List<ActId>();
            while (await reports.Reader.ReadAsync(ct) is { } report && report is not Report.TurnEnded)
            {
                if (report is Report.Text or Report.Thought or Report.Partial or Report.Ran or Report.Usage or Report.Fill) continue;
                if (report is Report.ActDone end) { done.Add(end.Act); continue; }
                var act = Assert.IsType<Report.ActProposed>(report);
                Assert.Equal((of, 1, 1, door ? Session.HandBack : null), (act.Class, act.Act.Run, act.Act.Turn, act.Door));
                Assert.True(ids.Add(act.Act));
                if (caught == Catch.Seen) continue;
                Assert.Empty(trial.Happened());
                Assert.False(reports.Reader.TryPeek(out var pending) && pending is Report.TurnEnded);
                if (door) await run.Result(act.Act, ActEnd.Refused, why, ct).WaitAsync(ct);
                else await run.Decide(act.Act, false, why, ct).WaitAsync(ct);
            }
            Assert.Equal(caught == Catch.Unseen, ids.Count == 0);
            Assert.Equal<ActId>(caught == Catch.Seen ? ids : [], done);
            await turning;
        }
        await Next<Report.RunEnded>();
        Assert.False(reports.Reader.TryRead(out _));
        Assert.Equal<string>(door ? [Session.HandBack] : [], trial.Doors());
        if (caught == Catch.Decided)
        {
            Assert.Empty(trial.Happened());
            if (door || card.NativeRefusalReason) Assert.Equal(why, trial.Refusal());
        }
    }

    [Fact]
    public async Task Interrupt_keeps_the_run_and_a_say_to_the_ended_turn_is_not_taken()
    {
        var trial = Arrange(Scene.Interrupt);
        await using (var run = await Open(trial))
        {
            await Next<Report.Ready>();
            for (var n = 1; n <= 2; n++)
            {
                var turning = Turn(run, n);
                await Next<Report.Ran>();
                await run.Interrupt(n, ct).WaitAsync(ct);
                Assert.Equal("interrupted", (await Next<Report.TurnEnded>()).Reason);
                await turning;
                if (!trial.Driver.Describe().MidTurn) continue;
                await run.Say(n, new Entry(3, Entry.Message, "late"), ct).WaitAsync(ct);
                Assert.Equal(3, (await Next<Report.SayNotTaken>()).Entry);
            }
        }
        await Next<Report.RunEnded>();
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Undecodable_input_is_kept_raw_and_death_ends_the_run_once_without_retry_or_invented_turn_end()
    {
        var trial = Arrange(Scene.Broken);
        await using (var run = await Open(trial))
        {
            await Next<Report.Ready>();
            await Turn(run, 1);
            await Next<Report.Ran>();
            Assert.Equal("{?", (await Next<Report.Malformed>()).Raw);
            await Next<Report.RunEnded>();
        }
        Assert.Equal(1, trial.Launches());
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task A_refused_mark_opens_no_run_and_makes_no_report()
    {
        var trial = Arrange(Scene.RefusedMark);
        if (!trial.Driver.Describe().Resumes) return;
        await Assert.ThrowsAsync<MarkRefusedException>(() => Open(trial, mark: "missing"));
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task Restricted_switches_off_own_tools_and_shows_no_door_when_none_was_given()
    {
        var trial = Arrange(Scene.Acts, ActClass.Run);
        if (!trial.Driver.Describe().Restrictable) return;
        await using (var run = await Open(trial, Harness.Restricted))
        {
            await Next<Report.Ready>();
            await Turn(run, 1);
            await Next<Report.Ran>();
            while (await reports.Reader.ReadAsync(ct) is { } part && part is not Report.TurnEnded)
                Assert.True(part is Report.Text or Report.Partial or Report.Usage or Report.Fill or Report.Thought or Report.Ran);
        }
        Assert.Empty(trial.Happened());
        Assert.Empty(trial.Doors());
    }
}
