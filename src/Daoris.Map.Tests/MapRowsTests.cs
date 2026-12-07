using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Map.Tests;

public class MapRowsTests
{
    sealed class Permits(string holder) : IPermits
    {
        public bool Holds(Actor by, string act, string place = "machine") => by.Kind == ActorKind.Root || (by.Id == holder && act == Acts.Configure);
    }

    static Press Add(Actor by) => new("map/web/add", "add", JsonSerializer.SerializeToElement(new
    {
        reason = "the web app reads the gateway's route table at start", repo = "repository/infra", kind = "map-kind/config", key = "gateway-routes",
    }), By: by);

    [Fact]
    public async Task Root_and_whoever_the_policy_lets_configure_correct_the_map_and_anyone_else_is_refused_with_nothing_kept()
    {
        using var space = new Workspace();
        Cases.WebStack(space);
        var actors = new Actors(space.Sub("actors"), space.Clock);
        var agent = actors.Mint(ActorKind.Agent, actors.Root, new ActorScope("developer"));
        var other = actors.Mint(ActorKind.Agent, actors.Root, new ActorScope("developer"));
        var map = space.Open();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await map.RefreshAllAsync(cancel.Token);
        using var rows = new MapRows(map, space.Clock, _ => Task.CompletedTask, new Permits(agent.Id), actors);

        Assert.NotNull((await rows.PressAsync(Add(other), cancel.Token)).Refusal);
        Assert.Empty(map.Viewed().History.SelectMany(g => g));
        Assert.NotNull((await rows.PressAsync(Add(agent), cancel.Token)).Row);
        Assert.Equal(agent.Id, Assert.Single(map.Viewed().History.SelectMany(g => g)).By);
        Assert.NotNull((await rows.PressAsync(Add(actors.Root), cancel.Token)).Row);
    }
}
