using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The front desk over the stub agent: its one tool proposes a repository, which yes registers in a list of the test's own. A name of `refused` is
/// refused when performed, and `slow` is performed until its press is cancelled.</summary>
public sealed class DeskTests : IDisposable
{
    readonly Harness h = new();
    readonly CancellationTokenSource life = new();
    readonly List<string> registered = [], opened = [], recorded = [];
    readonly List<Actor> performers = [];
    readonly Dictionary<string, Row> latest = [];   // each row as last sent, of those read so far
    readonly Actors actors;
    Machine machine = new([], [], [], false);
    bool alone;   // a kind with no owner row: the judge lets the assistant do it
    DeskSeat? cast;   // the casting row of the `assistant` role: where none is cast, the first ready account answers
    readonly List<(PermissionAsk, Actor)> asked = [];
    readonly Desk desk;
    readonly IAsyncEnumerator<RowChange> rows;

    public DeskTests()
    {
        actors = new Actors(h.Dir.Sub("actors"), h.Clock);
        var tool = new DeskTool("add_repository", "Add a repository by its name.", ["name"], fields => new DeskProposal(
            Text.Written($"Add the repository {fields["name"]}?"), Text.Written("Yes registers it; no changes nothing."), "studio",
            () => registered.Contains(fields["name"]) ? "registered" : "free",
            async (by, ct) =>
            {
                performers.Add(by);
                if (fields["name"] == "refused") throw new InvalidOperationException("no room");
                if (fields["name"] == "slow") await new TaskCompletionSource().Task.WaitAsync(ct);
                registered.Add(fields["name"]);
            }, () => opened.Add(fields["name"]), "config.repository", "machine"));
        desk = new Desk(h.Accounts, h.Fleet, h.Clock, new DeskOptions(h.Dir.Sub("desk"), actors, [tool], () => machine, Record: recorded.Add, Alone: (kind, place, _) => alone && (kind, place) == ("config.repository", "machine"), Permit: (ask, by, _) => { asked.Add((ask, by)); return Task.FromResult(PermissionVerdict.AllowOnce); }, Cast: () => cast));
        rows = desk.Watch(life.Token).GetAsyncEnumerator();
    }

    public void Dispose()
    {
        life.Cancel();
        desk.Dispose();
        h.Dispose();
    }

    /// <summary>The first row sent from here on that matches; a watch that never sends one fails the test instead of hanging it.</summary>
    async Task<Row> Seen(Func<Row, bool> match)
    {
        while (await rows.MoveNextAsync().AsTask().WaitAsync(Harness.Guard))
            if (rows.Current is Upserted { Row: var row })
            {
                latest[row.Id] = row;
                if (match(row)) return row;
            }
        throw new InvalidOperationException("the desk's watch ended");
    }

    Task<Answer> Press(string row, string verb, long version, CancellationToken ct = default) => desk.PressAsync(new Press(row, verb, null, version, actors.Owner), ct);

    Task<Answer> Tell(string words) => desk.PressAsync(new Press(Desk.Composer, "say", JsonSerializer.SerializeToElement(new { words }), null, actors.Owner), CancellationToken.None);

    /// <summary>The agent's first words of the turn the owner's words start, and its row as the turn ends.</summary>
    async Task<(Row First, Row Last)> Say(string words)
    {
        Assert.Null((await Tell(words)).Refusal);
        var first = await Seen(r => r.Shape == Shape.SaidAgent);
        await Seen(r => r.Id == Desk.Composer && r.State == RowState.Idle);
        return (first, latest[first.Id]);
    }

    /// <summary>The card the agent's tool call made, as its turn ended.</summary>
    async Task<Row> ProposedAsync(string name = "orchard")
    {
        await h.SignedIn(TestAgents.Stub, "a");
        await Say($"Add the orchard folder\nstub:tool add_repository {{\"name\":\"{name}\"}}");
        return latest.Values.Single(r => r.Shape == Shape.Card);
    }

    [Fact]
    public async Task A_proposal_is_a_card_that_waits_on_the_owner_and_performs_nothing_until_yes()
    {
        var card = await ProposedAsync();

        Assert.Equal((RowState.NeedsYou, "Add the repository orchard?"), (card.State, card.Title.Authored));
        Assert.Equal(["confirm", "decline", "open-folder"], card.Acts.Select(a => a.Verb));
        var heard = latest.Values.Single(r => r.Shape == Shape.SaidAgent);
        Assert.Contains("tools [add_repository]", heard.Title.Authored);
        Assert.Contains("waits on the owner", heard.Title.Authored);   // the agent hears it waits on them
        Assert.NotNull(card.Evidence.Tier);   // the turn says which tier ran once the agent reports it, and the card's line names the agent and that tier
        Assert.Equal(("agents.desk.waits", "stub", card.Evidence.Tier), (card.WaitsOn?.Words?.Key, card.WaitsOn?.Words?.Args?["agent"], card.WaitsOn?.Words?.Args?["tier"]));
        Assert.Null((await Press(card.Id, "open-folder", card.Version)).Refusal);
        Assert.Equal(["orchard"], opened);   // the folder held on the proposal, opened for the owner: no row names it
        Assert.Empty(registered);
        Assert.Empty(performers);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "mode")));   // no mode is forced on the desk: its agent runs its own default
    }

    [Fact]
    public async Task Yes_performs_the_proposal_once_as_the_actor_the_press_came_with_and_records_who_proposed_and_who_confirmed()
    {
        var card = await ProposedAsync();
        Assert.Equal("agents.desk.refused.owner", (await desk.PressAsync(new Press(card.Id, "confirm", null, card.Version), CancellationToken.None)).Refusal?.Key);   // no channel stood behind it
        var seat = new Actors(h.Dir.Sub("seat"), h.Clock).Owner;   // the owner of the seat the press came through, not one the desk was built with

        var answer = await desk.PressAsync(new Press(card.Id, "confirm", null, card.Version, seat), CancellationToken.None);

        Assert.Null(answer.Refusal);
        Assert.Equal(["orchard"], registered);
        Assert.Equal(seat.Id, Assert.Single(performers).Id);
        var settled = await Seen(r => r.Id == card.Id && r.State is not (RowState.NeedsYou or RowState.Working));
        Assert.Equal((RowState.Done, "agents.desk.done"), (settled.State, settled.Detail?.Words?.Key));   // settled to what came of it, never an idle mark
        Assert.Empty(settled.Acts);
        Assert.NotNull((await Press(card.Id, "confirm", settled.Version)).Refusal);   // a second yes does nothing
        Assert.Single(registered);
        var record = Assert.Single(recorded);
        var proposer = actors.Get(Regex.Match(record, "proposed by (actor-[0-9a-f]+)").Groups[1].Value);
        Assert.Equal((ActorKind.Agent, "assistant"), (proposer?.Kind, proposer?.Role));   // the conversation is an agent of the role it is cast in
        Assert.Contains($"confirmed by the owner {seat.Id}", record);
    }

    [Fact]
    public async Task A_proposal_whose_target_moved_refuses_yes_and_says_it_is_stale()
    {
        var card = await ProposedAsync();
        registered.Add("orchard");   // a repository of that name came meanwhile, by another way

        var answer = await Press(card.Id, "confirm", card.Version);

        Assert.Equal("agents.desk.refused.stale", answer.Refusal?.Key);
        Assert.Empty(performers);
        var stale = await Seen(r => r.Id == card.Id && r.State != RowState.NeedsYou);
        Assert.DoesNotContain(stale.Acts, a => a.Verb == "confirm");
        Assert.Equal("agents.desk.stale", stale.Detail?.Words?.Key);
    }

    [Fact]
    public async Task A_refused_yes_puts_the_card_back_a_no_settles_it_and_the_agent_hears_both_with_the_owners_next_words()
    {
        var card = await ProposedAsync("refused");
        Assert.NotNull(card.Evidence.Tier);   // this turn's tier is reported

        Assert.Equal("agents.desk.refused", (await Press(card.Id, "confirm", card.Version)).Refusal?.Key);
        var back = await Seen(r => r.Id == card.Id && r.State == RowState.NeedsYou);
        Assert.Contains(back.Acts, a => a.Verb == "confirm");
        Assert.Null((await Press(card.Id, "decline", back.Version)).Refusal);
        var declined = await Seen(r => r.Id == card.Id && r.State != RowState.NeedsYou);
        Assert.Equal((RowState.Done, "agents.desk.declined"), (declined.State, declined.Detail?.Words?.Key));
        File.WriteAllText(Path.Combine(h.Home("a"), "no-usage"), "");   // the next turn names no model that ran

        var (first, said) = await Say("go on");

        Assert.Null(first.Evidence.Tier);   // a new turn's words never carry the last turn's tier
        Assert.Contains("declined", said.Title.Authored);
        Assert.Contains("no room", said.Title.Authored);
        Assert.Equal((null, "agents.desk.who.untold"), (said.Evidence.Tier, said.Detail?.Words?.Key));   // the turn ended naming no model that ran: none is said
        Assert.Equal("actor.holder", said.Detail!.Words!.Parts!["by"].Key);   // who spoke is the front desk through the one wording of an actor
        Assert.Contains($"declined by the owner {actors.Owner.Id}", Assert.Single(recorded));
    }

    [Fact]
    public async Task An_act_the_judge_lets_the_assistant_do_is_done_at_once_as_the_assistant_and_the_agent_hears_it()
    {
        alone = true;
        await h.SignedIn(TestAgents.Stub, "a");

        var (_, said) = await Say("Add the orchard folder\nstub:tool add_repository {\"name\":\"orchard\"}");

        Assert.Equal(["orchard"], registered);
        Assert.Equal("assistant", Assert.Single(performers).Role);   // done as the role, not as the owner
        Assert.Contains("done at once", said.Title.Authored);
        Assert.DoesNotContain(latest.Values, r => r.Shape == Shape.Card);
        Assert.Contains("done by the assistant", Assert.Single(recorded));
    }

    [Fact]
    public async Task The_assistants_asks_go_to_the_ruler_it_was_given_as_its_actor()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        await Say("stub:ask Bash {\"command\":\"ls\"}");

        var (ask, by) = Assert.Single(asked);   // the default mode asks, and the verdict the ruler gave is the agent's answer
        Assert.Equal(("Bash", "assistant"), (ask.Tool, by.Role));
        Assert.Equal("allow_once", File.ReadAllLines(Path.Combine(h.Home("a"), "answers"))[0]);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "mode")));

    }

    [Fact]
    public async Task The_mode_of_the_assistants_row_is_the_mode_its_harness_runs_in()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        cast = new DeskSeat(TestAgents.Stub, null, null, "full");

        await Say("hello");

        Assert.Equal("bypassPermissions", File.ReadAllText(Path.Combine(h.Home("a"), "mode")));
    }

    [Fact]
    public async Task A_yes_cut_short_puts_the_card_back_and_the_agent_hears_it_was_interrupted()
    {
        var card = await ProposedAsync("slow");
        using var cut = new CancellationTokenSource();

        var pressing = Press(card.Id, "confirm", card.Version, cut.Token);
        await Seen(r => r.Id == card.Id && r.State == RowState.Working);
        cut.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pressing);
        Assert.Contains((await Seen(r => r.Id == card.Id && r.State == RowState.NeedsYou)).Acts, a => a.Verb == "confirm");
        Assert.Contains("was interrupted", (await Say("go on")).Last.Title.Authored);
    }

    [Fact]
    public async Task Get_started_steps_advance_as_the_machines_facts_change_and_with_no_agent_the_desk_points_at_the_form()
    {
        var first = await Seen(r => r.Id == "start/1");
        Assert.Equal((RowState.NeedsYou, "studio"), (first.State, first.Opens));   // the first account is added by its form: there is no agent to ask yet
        Assert.Equal("agents.desk.refused.none", (await Tell("hello")).Refusal?.Key);

        h.Clock.Now += TimeSpan.FromMinutes(5);
        await h.SignedIn(TestAgents.Stub, "a");
        desk.Refresh();
        var signed = await Seen(r => r.Id == "start/1" && r.State != RowState.NeedsYou);
        Assert.Equal((RowState.Done, h.Clock.Now), (signed.State, signed.Evidence.AsOf));   // as of the reading that found it
        Assert.Equal(RowState.NeedsYou, (await Seen(r => r.Id == "start/2")).State);
        Assert.Equal(RowState.Todo, latest["start/3"].State);   // not done and not yet the owner's turn: to do, never idle

        machine = new(["orchard"], ["orchard"], ["orchard"], false);
        desk.Refresh();
        var setUp = await Seen(r => r.Id == "start/3");
        Assert.Equal((RowState.NeedsYou, "repository/orchard"), (setUp.State, setUp.Opens));

        machine = new(["orchard"], [], [], true);
        desk.Refresh();
        Assert.Equal(RowState.Done, (await Seen(r => r.Id == "start/5")).State);
    }
}
