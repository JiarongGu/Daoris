using System.Text.Json;
using Daoris.Agents;
using Daoris.Agents.Tests;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>Where a line goes when a part cannot go on (a limit, a hand-over, a restart), and M1 whole: an ask lands, the run survives a restart.</summary>
[Trait("Category", "Process")]
public class MovesTests
{
    static CancellationToken Bound => World.Bound;

    // A gate that passes; with a marker file named it hangs the first time it runs (the host ends meanwhile) and passes the next.
    const string GateScript = "import fs from 'node:fs'; const marker = process.argv[2]; if (!marker || fs.existsSync(marker)) process.exit(0); "
        + "fs.writeFileSync(marker, 'started'); setInterval(() => {}, 1000);";

    /// <summary>One gate and a reader of family `stub-quiet`, the builder's being `stub`.</summary>
    static string Declared(string gate) =>
        $$"""{ "gates": [ { "name": "checks", "run": {{JsonSerializer.Serialize(gate)}}, "minutes": 1 } ], "delivery": { "readers": { "families": ["stub-quiet"], "minutes": 1 } } }""";

    static readonly (string, string)[] Repository = [("gate.mjs", GateScript), ("AGENTS.md", "stub:say PASS")];

    static async Task Free(World world)
    {
        // Both copies the repository may hold are free again: the builder's, and the one Prove took.
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "n1", "main", "test"), Bound);
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "n2", "main", "test"), Bound);
    }

    [Fact]
    public async Task M1_an_ask_becomes_a_quest_the_stub_builds_the_gate_and_a_reader_of_another_family_pass_in_proves_copy_it_lands_and_both_copies_return()
    {
        using var world = new World(declaration: Declared("node gate.mjs"), files: Repository);
        var quest = await world.Quest("Add b", "stub:build b.txt feature");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        var run = world.RunOf(line);
        var started = world.Facts(line).OfType<Started>().Single();

        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");
        await world.Delivery.LookAsync(Bound);
        await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}" && r.State == RowState.Done);

        var answers = world.RunFacts(run).OfType<Answered>().Select(a => (a.Requirement, a.Outcome)).ToList();
        Assert.Equal([("checks", Outcome.Pass), ("reader", Outcome.Pass)], answers);
        var read = Assert.Single(world.Spy.Started, s => s.Mode == RunMode.Read);
        Assert.Equal("stub-quiet", read.Agent.Value);   // not the builder's family
        Assert.NotEqual(started.CopyPath, read.WorkingDirectory);   // in the copy Prove took, not the builder's
        Assert.Single(world.RunFacts(run).OfType<Landed>());
        var facts = world.Facts(line);
        Assert.Equal("main", Assert.Single(facts.OfType<LandedOn>()).Line);
        Assert.Single(facts.OfType<Closed>());
        Assert.Equal(Landing.Landed, (await world.Copies.IsOnAsync(World.Id, facts.OfType<Submitted>().Single().Commit, "main", Bound)).Answer);
        Assert.Equal("feature", File.ReadAllText(Path.Combine(world.Repo.Folder, "b.txt")));
        await Free(world);
    }

    [Fact]
    public async Task M1_a_host_that_ends_and_starts_again_in_the_middle_of_prove_still_lands_the_run_once_with_one_witness()
    {
        var scratchMarker = Path.Combine(AppContext.BaseDirectory, "marker-" + Guid.NewGuid().ToString("N")[..8]);
        var marker = scratchMarker.Replace('\\', '/');
        using var world = new World(declaration: Declared($"node gate.mjs \"{marker}\""), files: Repository);
        try
        {
            var quest = await world.Quest("Add b", "stub:build b.txt feature");
            var line = await world.Lines.StartAsync(quest, World.Id, Bound);
            var run = world.RunOf(line);
            await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");

            using var ending = new CancellationTokenSource();
            var looking = world.Delivery.LookAsync(ending.Token);
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!File.Exists(scratchMarker)) await Task.Delay(25, wait.Token);   // the gate is running in Prove's copy
            ending.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => looking);
            world.Reopen();

            await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the builder's part resumed");
            await world.Delivery.LookAsync(Bound);   // what was asked is closed as broken; it is asked again after the minute
            world.Clock.Now += TimeSpan.FromMinutes(1);
            await world.Delivery.LookAsync(Bound);
            await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}" && r.State == RowState.Done);

            var answers = world.RunFacts(run).OfType<Answered>().Select(a => (a.Requirement, a.Outcome)).ToList();
            Assert.Equal([("checks", Outcome.Broken), ("checks", Outcome.Pass), ("reader", Outcome.Pass)], answers);
            var landed = Assert.Single(world.RunFacts(run).OfType<Landed>());
            var facts = world.Facts(line);
            Assert.Equal(landed.Witness, Assert.Single(facts.OfType<LandedOn>()).Tip);
            Assert.Single(facts.OfType<Closed>());
            Assert.Equal("feature", File.ReadAllText(Path.Combine(world.Repo.Folder, "b.txt")));
            await Free(world);
        }
        finally { if (File.Exists(scratchMarker)) File.Delete(scratchMarker); }
    }

    [Fact]
    public async Task A_part_that_ends_limited_opens_the_next_on_another_account_of_the_same_agent_briefed_with_the_ask_the_last_message_and_the_red()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Agents.Used(world.Clock.Now, [new WindowUse("five_hour", 0.5, null)]));   // a has the room: the line starts there
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Asked>().Any(), "two commitless turns");
        world.Delivery.Inject(new Answered("checks", Outcome.Red, "b.txt is wrong."));
        await world.Until(line, f => f.OfType<TurnEnded>().Count() == 3, "the red's turn");
        await world.Lines.SayAsync(line, "stub:limit", Level.Ordinary, "owner", Bound);   // this turn ends limited
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the next part's first turn");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("start", "limit"), (parts[0].Why, parts[1].Why));
        Assert.Equal(parts[0].Agent, parts[1].Agent);
        Assert.NotEqual(parts[0].AccountId, parts[1].AccountId);
        Assert.Equal(("a", "b"), (parts[0].Account, parts[1].Account));
        Assert.Equal(["Limit"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.NotEqual(parts[0].Conversation, parts[1].Conversation);   // an account's conversation does not cross to another
        Assert.Equal([1, 2, 3], facts.OfType<Delivered>().Select(d => d.Word));   // the word the limit ended on is not said again

        var brief = facts.OfType<TurnEnded>().Single(t => t.Part == 2).Last;   // the stub echoes the first prompt
        foreach (var told in new[] { "not your memory", "Add a file.", "Only think about it.", "checks is red: b.txt is wrong.", "answer 3", World.Trailer })
            Assert.Contains(told, brief);
        Assert.True(Brief.Weight(brief) < 40_000);
        Assert.Equal(RowState.Working, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "part" && r.Id.EndsWith("/2", StringComparison.Ordinal))).State);
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_a_turn_resumes_the_same_conversation_on_its_account_with_a_restart_word_and_the_held_words_survive()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");   // the first turn is held; `release` never exists
        await world.Lines.SayAsync(line, "remember the second file", Level.Ordinary, "owner", Bound);
        Assert.Empty(world.Facts(line).OfType<Delivered>());

        world.Reopen();
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the resumed turn's end");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("start", "restart"), (parts[0].Why, parts[1].Why));
        Assert.Equal((parts[0].Conversation, parts[0].AccountId), (parts[1].Conversation, parts[1].AccountId));
        Assert.Equal(["Lost"], facts.OfType<PartEnded>().Select(e => e.How));   // the old part ended before the new opened
        Assert.Equal("2", world.Turns(line));   // the same conversation took a second turn
        var told = facts.OfType<TurnEnded>().Single().Last;
        Assert.Contains(Line.RestartWords, told);
        Assert.Contains("remember the second file", told);
        Assert.DoesNotContain("not your memory", told);   // resumed, not briefed
        Assert.Equal([1], facts.OfType<Delivered>().Select(d => d.Word));
    }

    [Fact]
    public async Task A_hand_over_opens_the_next_part_on_the_named_agent_in_the_same_copy_at_the_turns_end_and_is_refused_for_the_same_agent_and_account_and_a_stopped_line()
    {
        using var world = new World();
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        await Assert.ThrowsAsync<InvalidOperationException>(() => world.Lines.HandOverAsync(line, TestAgents.Stub, Bound));   // it already is on that agent and account

        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the next part's first turn");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal((("stub", "start"), ("stub-quiet", "agent")), ((parts[0].Agent, parts[0].Why), (parts[1].Agent, parts[1].Why)));
        Assert.Single(facts.OfType<PartEnded>());   // the old part ended first
        Assert.Contains("not your memory", facts.OfType<TurnEnded>().Single(t => t.Part == 2).Last);
        Assert.Equal(world.Spy.Started[0].WorkingDirectory, world.Spy.Started[1].WorkingDirectory);   // the same copy

        await world.Lines.StopAsync(line, "enough", Bound);
        await Assert.ThrowsAsync<InvalidOperationException>(() => world.Lines.HandOverAsync(line, TestAgents.Stub, Bound));
    }

    [Fact]
    public void A_limit_goes_to_another_ready_account_then_the_roles_next_agent_then_waits_for_the_earliest_reset_and_never_leaves_a_picked_account()
    {
        var now = DateTimeOffset.UnixEpoch;
        var started = new Started("q", "r", "run", "q", "T", "B", "A", "base", "c", "p", "stub");
        LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (now, f)).Prepend((now, (LineFact)started)));
        var limited = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new PartEnded(1, "Limit"));
        AccountReading Ready(string id) => new(new AccountId(id), true, null);
        AccountReading Cool(string id, int hours) => new(new AccountId(id), false, now.AddHours(hours));
        var current = new AccountId("a-id");
        Candidate Next(params AccountReading[] accounts) => new(new AgentId("other"), accounts);
        Decision Place(AccountId? picked, AccountReading[] same, params Candidate[] next) =>
            Decider.Decide(limited, Trigger.Place, new Reach(current, picked, same, next, []));

        Assert.Equal(new Decision.Move(new AgentId("stub"), new AccountId("b"), "limit"), Place(null, [Cool("a-id", 5), Ready("b")], Next(Ready("c"))));
        Assert.Equal(new Decision.Move(new AgentId("other"), new AccountId("c"), "agent"), Place(null, [Cool("a-id", 5), Cool("b", 3)], Next(Cool("x", 1), Ready("c"))));
        Assert.Equal(new Decision.Park(now.AddHours(1)), Place(null, [Cool("a-id", 5), Cool("b", 3)], Next(Cool("c", 1))));   // the earliest, computed
        Assert.Equal(new Decision.Park(now.AddHours(5)), Place(new AccountId("a-id"), [Cool("a-id", 5), Ready("b")], Next(Ready("c"))));   // the owner's pick: its own reset
        Assert.Equal(new Decision.Move(new AgentId("stub"), new AccountId("a-id"), "limit"), Place(new AccountId("a-id"), [Ready("a-id"), Ready("b")]));   // and back to it when it is ready
        Assert.IsType<Decision.Hold>(Place(null, []));

        var handing = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new Handing("other"), new TurnEnded(1, ""));
        Assert.Equal(new Decision.Move(new AgentId("other"), new AccountId("c"), "agent"),
            Decider.Decide(handing, Trigger.TurnEnded, new Reach(current, null, [], [], [Cool("x", 1), Ready("c")])));
        Assert.IsType<Decision.Wait>(Decider.Decide(handing with { Running = true }, Trigger.TurnEnded, new Reach(current, null, [], [], [Ready("c")])));   // a turn runs
    }

    [Fact]
    public void A_brief_whose_ask_and_quest_are_in_han_characters_still_fits_the_bound_by_weight_and_says_what_it_cut()
    {
        var started = new Started("q", "r", "run", "q", "T", new string('简', 8_000), new string('问', 8_000), "base", "c", "p", "stub");
        var state = LineState.Of([(DateTimeOffset.UnixEpoch, (LineFact)started)]);
        var brief = Brief.Of(state, 10_000);
        Assert.True(Brief.Weight(brief) <= 10_000);
        Assert.Contains("characters left out", brief);
    }
}
