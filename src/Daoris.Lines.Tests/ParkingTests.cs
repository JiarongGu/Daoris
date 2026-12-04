using Daoris.Agents;
using Daoris.Agents.Tests;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A session whose builder has nothing to do ends its agent process and gives its place back; the next word resumes the same conversation (docs/rebuild/31-parking.md).</summary>
[Trait("Category", "Process")]
public class ParkingTests
{
    static CancellationToken Bound => World.Bound;

    static bool Parked(IReadOnlyList<LineFact> facts, int count = 1) => facts.OfType<PartEnded>().Count(e => e.How == "Parked") >= count;

    /// <summary>A line whose builder said its ask needs no commit, so the end of its turn tells nothing: it parks, with its process and place gone.</summary>
    static async Task<SessionId> AtRest(World world)
    {
        var line = await world.Start("Look", "Say what main holds and change nothing. stub:hold");
        var done = world.Spy.Started.Last(r => r.Prompt.Contains("stub:hold")).Tools.Single(t => t.Name == "done");
        Assert.StartsWith("Noted", await done.Handler(new Dictionary<string, string> { ["why"] = "it asks for a report only" }, Bound));
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => Parked(f), "the part parked");
        return line;
    }

    /// <summary>A line that committed and waits for its landing, which another landing on the line holds off: it parks. Disposing the place lets its landing go.</summary>
    static async Task<(SessionId Line, Place Landing)> AtLanding(World world)
    {
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.Ask.Key("land.r.main", "someone else"), Bound);
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => Parked(f), "the part parked");
        return (line, landing);
    }

    /// <summary>A session of Daoris's held and the memory read short: the next session asked waits on the machine.</summary>
    static async Task<Place> Busy(World world)
    {
        var held = await world.Scheduler.TakeAsync(new Daoris.Kernel.Ask(Daoris.Kernel.Ask.Session, "someone else", "builder/stub", TimeSpan.FromMinutes(30)) { Repo = "r" }, Bound);
        world.Machine.Memory = 1;
        return held;
    }

    static Task Waiting(World world, SessionId line) =>
        World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.WaitsOn?.Words?.Key == MachineWords.WaitsMemory);

    static Task Say(World world, SessionId line, string words) => world.Lines.SayAsync(line, words, Level.Ordinary, world.Actors.Root, Bound);

    [Fact]
    public async Task A_turn_that_ends_with_nothing_to_tell_ends_its_part_parked_gives_its_place_to_a_session_waiting_for_memory_and_its_row_says_what_it_waits_for()
    {
        using var world = new World();
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.Ask.Key("land.r.main", "someone else"), Bound);
        var first = await world.Start("Add b", "stub:hold\nstub:build b.txt feature");
        world.Machine.Memory = 1;
        var second = await world.Start("Add c", "stub:say done");
        await Waiting(world, second);   // the first holds the place the memory has no room beside
        Assert.Empty(world.Facts(second).OfType<PartOpened>());

        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(second, f => f.OfType<TurnEnded>().Any(), "the second session admitted once the first parked");

        var facts = world.Facts(first);
        Assert.Equal(["Parked"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.Single(facts.OfType<PartOpened>());
        var row = await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{first.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.landing");
        Assert.Equal(RowState.Waiting, row.State);
        var part = await World.RowWhere(world.Lines.Rows, r => r.Id == $"part/{first.Value}/1" && r.State == RowState.Done);
        Assert.Equal("lines.end.parked", part.Detail!.Words!.Parts!["kind"].Key);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_word_held_when_the_turn_ends_is_told_in_the_same_part_and_the_part_parks_after_it()
    {
        using var world = new World();
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.Ask.Key("land.r.main", "someone else"), Bound);
        var line = await world.Start("Add b", "stub:hold\nstub:build b.txt feature");
        await Say(world, line, "and remember this");
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => Parked(f) && f.OfType<TurnEnded>().Count() == 2, "the word's turn and the park after it");

        var facts = world.Facts(line);
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Single(facts.OfType<Delivered>(), d => d.Word == 1);
        Assert.Contains("remember this", facts.OfType<TurnEnded>().Last().Last);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_word_to_a_parked_session_opens_one_part_in_the_same_conversation_on_the_same_account_told_that_word_alone_and_two_words_while_its_ticket_waits_open_one_part()
    {
        using var world = new World();
        var (line, landing) = await AtLanding(world);
        var before = world.Facts(line).OfType<PartOpened>().Single();
        var busy = await Busy(world);
        await Say(world, line, "first word");
        await Waiting(world, line);   // the wake asks for a place like any part, and holds nothing while it waits
        Assert.Single(world.Facts(line).OfType<PartOpened>());
        await Say(world, line, "second word");   // its wake keeps the one ask

        await busy.DisposeAsync();
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the woken part's turn");

        var parts = world.Facts(line).OfType<PartOpened>().ToList();
        Assert.Equal(["start", "wake"], parts.Select(p => p.Why));
        Assert.Equal((before.Conversation, before.AccountId), (parts[1].Conversation, parts[1].AccountId));
        var told = world.Spy.Started.Last();
        Assert.Equal(before.Conversation, told.ResumeConversation);
        Assert.Contains("first word", told.Prompt);
        Assert.Contains("second word", told.Prompt);
        Assert.DoesNotContain("not your memory", told.Prompt);   // resumed, never briefed
        Assert.DoesNotContain(Line.RestartWords, told.Prompt);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_restart_while_a_session_is_parked_opens_nothing_and_tells_nothing_and_the_next_word_wakes_it()
    {
        using var world = new World();
        var line = await AtRest(world);

        world.Reopen();
        await Say(world, line, "go on");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the woken part's turn");

        var facts = world.Facts(line);
        Assert.Equal(["start", "wake"], facts.OfType<PartOpened>().Select(p => p.Why));   // no restart part in between
        Assert.DoesNotContain(facts.OfType<PartEnded>(), e => e.How == "Lost");
        Assert.DoesNotContain(world.Spy.Started, r => r.Prompt.Contains(Line.RestartWords));
        Assert.Single(world.Spy.Started);   // this host started one agent: the woken part's
    }

    [Fact]
    public async Task A_wake_whose_account_is_at_its_limit_waits_with_the_limits_row_and_goes_on_in_the_conversation_at_the_reset()
    {
        using var world = new World();
        var line = await AtRest(world);
        var before = world.Facts(line).OfType<PartOpened>().Single();
        world.Accounts.Record(world.A, new Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));
        await Say(world, line, "go on");

        var row = await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.limit");
        Assert.Equal((RowState.Waiting, "a"), (row.State, row.WaitsOn!.Words!.Args!["account"]));
        Assert.Single(world.Facts(line).OfType<PartOpened>());
        var reset = world.Accounts.Of(TestAgents.Stub).Single().LimitedUntil!.Value;
        await world.UntilDue(line, reset);
        world.Clock.Now = reset;
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the part at the reset");

        var woken = world.Facts(line).OfType<PartOpened>().Last();
        Assert.Equal(("wake", before.Conversation), (woken.Why, woken.Conversation));
    }

    [Fact]
    public async Task A_wake_whose_resume_is_refused_opens_the_briefed_part_told_the_word()
    {
        using var world = new World();
        var line = await AtRest(world);
        var first = world.Facts(line).OfType<PartOpened>().Single();
        File.Delete(Path.Combine(world.StubHome, "conversations", first.Conversation));   // a conversation the agent no longer has: its resume is refused
        await Say(world, line, "remember the second file");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 3), "the briefed part's turn");

        var facts = world.Facts(line);
        Assert.Equal(["start", "wake", "retry"], facts.OfType<PartOpened>().Select(p => p.Why));
        var told = facts.OfType<TurnEnded>().Single(t => t.Part == 3).Last;   // the stub echoes the first prompt
        Assert.Contains("not your memory", told);
        Assert.Contains("remember the second file", told);
    }

    [Fact]
    public async Task A_landing_seen_while_a_session_is_parked_closes_it_and_opens_no_part()
    {
        using var world = new World();
        var (line, landing) = await AtLanding(world);

        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);
        await world.Until(line, f => f.OfType<Closed>().Any(), "the session closed");

        var facts = world.Facts(line);
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Equal(["Parked"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.Empty(world.Spy.Started.Skip(1));
    }
}
