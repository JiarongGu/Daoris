using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Runtime.Tests;

/// <summary>The observations come from the provider side, independently of what the driver reports.</summary>
public abstract class DriverContract : IRunSink
{
    public const string HandBackResult = "built, and the checks pass";
    public static RunDoor Status() => RunDoor.Of("status", new(RuntimeProtocol.Act("status"), DoorIs.Tool, Cell.Allow)
        { Input = JsonElement.Parse("""{"additionalProperties":false}""") });

    public const string SplitSchema = """
        {"type":"object","required":["brief","parts"],"additionalProperties":false,
         "properties":{"brief":{"type":"string"},"parts":{"type":"array","items":{"type":"integer","minimum":1}}}}
        """;
    public static readonly string SplitSettings = $$"""
        {"version":1,"defaults":{"cast":{"provider":"scripted"} }, "doors":{
          "split":{"kind":"act.*","is":"tool","description":"Split a task.","input":{{SplitSchema}}}
        } }
        """;

    public static RunDoor Split()
    {
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, SplitSettings, Scope.Machine)], new(), "builder");
        return RunDoor.Of("split", profile.Doors["split"]);
    }

    public static void CheckSplit(JsonElement tool)
    {
        Assert.Equal("split", tool.GetProperty("name").GetString());
        Assert.Equal("Split a task.", tool.GetProperty("description").GetString());
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(SplitSchema), tool.GetProperty("inputSchema")));
    }

    public enum Scene { Acts, Interrupt, Broken, RefusedMark, Restricted, Cancel }
    protected sealed record Trial(IDriver Driver, IMachine Machine, Func<IEnumerable<string>> Doors, Func<IEnumerable<ActId>> Happened,
        Func<string?> Refusal, Func<int> Launches, Task Launched, Func<bool> Live, string RefusedMark = "missing",
        ImmutableSortedDictionary<string, string>? Env = null);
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
        yield return [Scene.Cancel, null];
        yield return [Scene.Restricted, ActClass.Run];
    }

    [Theory, MemberData(nameof(Cases))]
    public async Task The_driver_keeps_the_order_of_a_run_and_the_promises_of_its_card(Scene scene, ActClass? of)
    {
        var trial = Arrange(scene, of);
        var card = trial.Driver.Describe();
        var restricted = scene == Scene.Restricted;
        var refuse = scene == Scene.RefusedMark;
        if (restricted && OwnRules.Classes.Any(c => card.Own.GetValueOrDefault(c) == Hold.Loose) || refuse && !card.Resumes) return;
        var doors = ImmutableSortedDictionary<string, RunDoor>.Empty;
        if (of == ActClass.Door) doors = doors.Add(Session.HandBack, RunDoor.Of(Session.HandBack, new(RuntimeProtocol.HandBack, DoorIs.Tool, Cell.Allow)));
        var start = new RunStart("s", 1, new Cast(card.Provider, card.Models[0].Name), restricted ? OwnRules.None : OwnRules.Free, doors,
            [], card.Seeding == Seeding.Plain ? "" : null, refuse ? trial.RefusedMark : null, "/work", trial.Env ?? ImmutableSortedDictionary<string, string>.Empty);
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var call = trial.Driver.Open(start, this, trial.Machine, opening.Token);
        if (scene == Scene.Cancel)
        {
            await trial.Launched.WaitAsync(ct);
            await opening.CancelAsync().WaitAsync(ct);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(ct));
            ct.ThrowIfCancellationRequested();
        }
        else if (refuse) await Assert.ThrowsAsync<MarkRefusedException>(() => call.WaitAsync(ct));
        else
        {
            var run = await call.WaitAsync(ct);
            try
            {
                await Next<Report.Ready>();
                for (var n = 1; n <= (scene == Scene.Interrupt ? 2 : 1); n++)
                {
                    var turning = run.Turn(n, new Entry(n, Entry.Brief, "go"), ct);
                    Assert.Equal(n, (await Next<Report.Ran>()).Turn);
                    if (scene == Scene.Broken) Assert.Equal("{?", (await Next<Report.Malformed>()).Raw);
                    else if (scene == Scene.Interrupt)
                    {
                        await run.Interrupt(n, ct).WaitAsync(ct);
                        var end = await Next<Report.TurnEnded>();
                        Assert.Equal((n, "interrupted"), (end.Turn, end.Reason));
                        if (card.MidTurn)
                        {
                            await run.Say(n, new Entry(3, Entry.Message, "late", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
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
        }
        // RefusedMark supplies a mark the driver can reject locally.
        // A refusal discovered after launch needs the provider's own exit test.
        Assert.Equal(refuse ? 0 : 1, trial.Launches());
        if (!refuse && scene != Scene.Cancel) Assert.Equal(doors.Keys, trial.Doors());
        Assert.False(trial.Live());
        Assert.False(reports.Reader.TryRead(out _));
    }

    async Task Acts(IRun run, Trial trial, ActClass of, bool restricted)
    {
        const string why = "declined for this turn";
        var card = trial.Driver.Describe();
        var door = of == ActClass.Door;
        var hold = card.Own.GetValueOrDefault(of);
        var absent = restricted || hold == Hold.Absent;
        var ids = new List<ActId>();
        var outstanding = new HashSet<ActId>();
        var done = new List<ActId>();
        while (await reports.Reader.ReadAsync(ct) is { } report)
        {
            if (report is Report.ForTurn turn)
            {
                Assert.Equal(1, turn.Turn);
                if (turn is Report.TurnEnded) break;
                continue;
            }
            if (report is Report.ActDone end)
            {
                Assert.True(outstanding.Remove(end.Act), $"done without an outstanding proposal for {end.Act}");
                done.Add(end.Act);
                continue;
            }
            var act = Assert.IsType<Report.ActProposed>(report);
            if (door) Assert.Equal(HandBackResult, act.Input);
            else Assert.NotNull(act.About);
            Assert.Equal((of, 1, 1, door ? Session.HandBack : null), (act.Class, act.Act.Run, act.Act.Turn, act.Door));
            ids.Add(act.Act);
            var allow = !door && ids.Count == 2;
            if (hold == Hold.Waits) Assert.True(act.NeedsDecision);
            var waits = door || act.NeedsDecision;
            if (!waits || allow) outstanding.Add(act.Act);
            if (!waits) continue;
            Assert.Empty(trial.Happened());
            Assert.False(reports.Reader.TryPeek(out var pending) && pending is Report.TurnEnded);
            if (door) await run.Result(act.Act, ActEnd.Refused, why, ct).WaitAsync(ct);
            else await run.Decide(act.Act, allow, allow ? null : why, ct).WaitAsync(ct);
        }
        Assert.Distinct(ids);
        Assert.Empty(outstanding);
        Assert.Equal(absent ? 0 : door ? 1 : 2, ids.Count);
        if (!absent || restricted) Assert.Equivalent(done, trial.Happened().ToList(), strict: true);
        if (!absent && (door || hold == Hold.Waits) && card.DeliversRefusalReason) Assert.Equal(why, trial.Refusal());
    }
}
