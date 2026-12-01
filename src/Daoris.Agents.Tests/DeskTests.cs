using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The front desk over the stub agent: its one tool proposes a repository, which yes registers in a list of the test's own.</summary>
public sealed class DeskTests : IDisposable
{
    readonly Harness h = new();
    readonly CancellationTokenSource life = new();
    readonly List<string> registered = [];
    readonly List<Actor> performers = [];
    Machine machine = new([], [], [], false);
    readonly Desk desk;
    readonly IAsyncEnumerator<RowChange> rows;

    public DeskTests()
    {
        var owner = new Actors(h.Dir.Sub("actors"), h.Clock).Owner;
        var tool = new DeskTool("propose_repository", "Propose adding a repository by its name and folder.", ["name", "path"], fields => new DeskProposal(
            Text.Written($"Add the repository {fields["name"]}?"), Text.Written("Yes registers it; no changes nothing."), "studio",
            () => registered.Contains(fields["name"]) ? "registered" : "free",
            (by, _) => { performers.Add(by); registered.Add(fields["name"]); return Task.CompletedTask; }));
        desk = new Desk(h.Accounts, h.Fleet, h.Clock, new DeskOptions(h.Dir.Sub("desk"), owner, [tool], () => machine));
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
            if (rows.Current is Upserted { Row: var row } && match(row)) return row;
        throw new InvalidOperationException("the desk's watch ended");
    }

    Task<Answer> Say(string words) =>
        desk.PressAsync(new Press(Desk.Composer, "say", JsonSerializer.SerializeToElement(new { words })), CancellationToken.None);

    async Task<Row> ProposedAsync()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        Assert.Null((await Say("Add the orchard folder\nstub:tool propose_repository {\"name\":\"orchard\",\"path\":\"D:/orchard\"}")).Refusal);
        return await Seen(r => r.Shape == Shape.Card);
    }

    [Fact]
    public async Task A_proposal_is_a_card_that_waits_on_the_owner_and_performs_nothing_until_yes()
    {
        var card = await ProposedAsync();

        Assert.Equal((RowState.NeedsYou, "Add the repository orchard?"), (card.State, card.Title.Authored));
        Assert.Equal(["confirm", "decline"], card.Acts.Select(a => a.Verb));
        var heard = await Seen(r => r.Shape == Shape.SaidAgent && r.Title.Authored!.Contains("tools [propose_repository]"));
        Assert.Contains("proposed", heard.Title.Authored);   // the agent hears that it only proposed
        Assert.NotNull((await Seen(r => r.Id == heard.Id && r.Evidence.Tier is not null)).Evidence.Tier);   // and its turn says which tier ran, once the agent reports it
        Assert.Empty(registered);
        Assert.Empty(performers);
    }

    [Fact]
    public async Task Yes_performs_the_proposal_once_as_the_owner_and_settles_the_card()
    {
        var card = await ProposedAsync();

        var answer = await desk.PressAsync(new Press(card.Id, "confirm", null, card.Version), CancellationToken.None);

        Assert.Null(answer.Refusal);
        Assert.Equal(["orchard"], registered);
        Assert.Equal(ActorKind.Owner, Assert.Single(performers).Kind);
        var settled = await Seen(r => r.Id == card.Id && r.State != RowState.NeedsYou);
        Assert.Empty(settled.Acts);
        Assert.NotNull((await desk.PressAsync(new Press(card.Id, "confirm", null, settled.Version), CancellationToken.None)).Refusal);   // a second yes does nothing
        Assert.Single(registered);
    }

    [Fact]
    public async Task A_proposal_whose_target_moved_refuses_yes_and_says_it_is_stale()
    {
        var card = await ProposedAsync();
        registered.Add("orchard");   // a repository of that name came meanwhile, by another way

        var answer = await desk.PressAsync(new Press(card.Id, "confirm", null, card.Version), CancellationToken.None);

        Assert.Equal("agents.desk.refused.stale", answer.Refusal?.Key);
        Assert.Empty(performers);
        var stale = await Seen(r => r.Id == card.Id && r.State != RowState.NeedsYou);
        Assert.DoesNotContain(stale.Acts, a => a.Verb == "confirm");
        Assert.Equal("agents.desk.stale", stale.Detail?.Words?.Key);
    }

    [Fact]
    public async Task Get_started_steps_advance_as_the_machines_facts_change_and_with_no_agent_the_desk_points_at_the_form()
    {
        var first = await Seen(r => r.Id == "start/1");
        Assert.Equal((RowState.NeedsYou, "studio"), (first.State, first.Opens));   // the first account is added by its form: there is no agent to ask yet
        Assert.Equal("agents.desk.refused.none", (await Say("hello")).Refusal?.Key);

        await h.SignedIn(TestAgents.Stub, "a");
        desk.Refresh();
        Assert.Equal(RowState.Done, (await Seen(r => r.Id == "start/1" && r.State != RowState.NeedsYou)).State);
        Assert.Equal(RowState.NeedsYou, (await Seen(r => r.Id == "start/2")).State);

        machine = new(["orchard"], ["orchard"], ["orchard"], false);
        desk.Refresh();
        var setUp = await Seen(r => r.Id == "start/3");
        Assert.Equal((RowState.NeedsYou, "repository/orchard"), (setUp.State, setUp.Opens));

        machine = new(["orchard"], [], [], true);
        desk.Refresh();
        Assert.Equal(RowState.Done, (await Seen(r => r.Id == "start/5")).State);
    }
}
