using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The Daoris assistant's place over the stub agent: its one tool registers a repository in a list of the test's own, and a name of `refused` is refused.</summary>
public sealed class DeskTests : IDisposable
{
    readonly Harness h = new();
    readonly CancellationTokenSource life = new();
    readonly List<string> registered = [];
    readonly List<Actor> performers = [];
    readonly List<(PermissionAsk Ask, Actor By)> asked = [];
    readonly Dictionary<string, Row> latest = [];   // each row as last sent, of those read so far
    readonly Actors actors;
    Machine machine = new([], [], [], false);
    DeskSeat? cast;   // the casting row of the `assistant` role: where none is cast, the first ready account answers
    readonly Desk desk;
    readonly IAsyncEnumerator<RowChange> rows;

    public DeskTests()
    {
        actors = new Actors(h.Dir.Sub("actors"), h.Clock);
        var tool = new Tool("add_repository", "Add a repository by its name.", ["name"], (fields, _) =>
        {
            if (fields["name"] == "refused") throw new InvalidOperationException("no room");
            registered.Add(fields["name"]);
            return Task.FromResult($"done: {fields["name"]} is registered");
        });
        desk = new Desk(h.Accounts, h.Fleet, h.Clock, new DeskOptions(h.Dir.Sub("desk"), actors, [tool], () => machine, () => cast,
            (ask, by, _, _) => { asked.Add((ask, by)); return Task.FromResult(PermissionVerdict.AllowOnce); }));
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

    Task<Answer> Tell(string words) => desk.PressAsync(new Press(Desk.Composer, "say", JsonSerializer.SerializeToElement(new { words }), null, actors.Owner), CancellationToken.None);

    /// <summary>The agent's first words of the turn the owner's words start, as the turn ends.</summary>
    async Task<Row> Say(string words)
    {
        if (latest.Count == 0) await h.SignedIn(TestAgents.Stub, "a");   // the first turn's account
        Assert.Null((await Tell(words)).Refusal);
        var first = await Seen(r => r.Shape == Shape.SaidAgent);
        await Seen(r => r.Id == Desk.Composer && r.State == RowState.Idle);
        return latest[first.Id];
    }

    [Fact]
    public async Task A_tool_call_does_its_work_at_once_and_the_agent_hears_what_came_of_it_whether_done_or_refused()
    {
        var said = await Say("Add the orchard folder\nstub:tool add_repository {\"name\":\"orchard\"}");

        Assert.Equal(["orchard"], registered);
        Assert.Contains("done: orchard is registered", said.Title.Authored);
        Assert.NotNull(said.Evidence.Tier);   // the turn says which tier ran once the agent reports it
        Assert.Equal(("actor.holder", "role.assistant"), (said.Detail!.Words!.Parts!["by"].Key, said.Detail.Words.Parts["by"].Parts!["role"].Key));   // the one wording of a role's actor

        Assert.Contains("no room", (await Say("go on\nstub:tool add_repository {\"name\":\"refused\"}")).Title.Authored);   // a writer's refusal is told as it is
        Assert.Equal(["orchard"], registered);
    }

    [Fact]
    public async Task The_assistants_asks_go_to_the_ruler_it_was_given_as_its_actor()
    {
        await Say("stub:ask Bash {\"command\":\"ls\"}");

        var (ask, by) = Assert.Single(asked);   // the default mode asks, and the verdict the ruler gave is the agent's answer
        Assert.Equal(("Bash", Desk.Role, ActorKind.Agent), (ask.Tool, by.Role, by.Kind));
        Assert.Equal("yes", File.ReadAllLines(Path.Combine(h.Home("a"), "answers"))[0]);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "mode")));   // no row, no mode: the agent runs its own default
    }

    [Fact]
    public async Task The_mode_of_the_assistants_row_is_the_mode_its_harness_starts_in()
    {
        cast = new DeskSeat(TestAgents.Stub, null, null, "full");

        await Say("hello");

        Assert.Equal("bypassPermissions", File.ReadAllText(Path.Combine(h.Home("a"), "mode")));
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
