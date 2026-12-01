using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Plugins.Tests;

[Trait("Category", "Process")]
public class PluginsTests
{
    [Theory]
    [InlineData("cut", "plugin.json")]
    [InlineData("wire", "wire 9")]
    [InlineData("section", "panels")]
    [InlineData("speechless", "command")]
    public async Task A_manifest_that_does_not_read_is_refused_and_nothing_runs(string fault, string reason)
    {
        await using var rig = new Rig();
        var manifest = fault switch
        {
            "cut" => Rig.Manifest("ok")[..40],
            "wire" => Rig.Manifest("ok").Replace("\"wire\": 1", "\"wire\": 9"),
            "section" => Rig.Manifest("ok", extra: """, "panels": [ { "name": "board" } ]"""),
            _ => """{ "id": "stub", "version": "1.0.0", "wire": 1, "routes": [ { "name": "land" } ] }""",
        };
        var refused = Assert.Throws<PluginRefusedException>(() => rig.Plugins.Add(rig.Source(manifest), rig.Owner));

        Assert.Contains(reason, refused.Message);
        Assert.Empty(rig.Plugins.List());
        Assert.False(Directory.Exists(rig.Sub("plugins/stub")));
        Assert.Throws<PluginRefusedException>(() => rig.Perform());
    }

    [Fact]
    public async Task A_plugin_is_off_until_the_owner_switches_it_on_and_an_agent_cannot()
    {
        await using var rig = new Rig();
        var source = rig.Source(Rig.Manifest("ok"));
        Assert.Throws<PluginRefusedException>(() => rig.Plugins.Add(source, rig.Agent));

        Assert.False(rig.Plugins.Add(source, rig.Owner).On);
        Assert.Throws<PluginRefusedException>(() => rig.Perform());
        Assert.Throws<PluginRefusedException>(() => rig.Plugins.Switch("stub", true, rig.Agent));
        Assert.False(rig.Plugins.Get("stub")!.On);

        rig.Plugins.Switch("stub", true, rig.Owner);
        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);
    }

    [Fact]
    public async Task A_changed_surface_is_not_granted_until_the_owner_accepts_it()
    {
        await using var rig = new Rig();
        var source = rig.On(Rig.Manifest("ok"));
        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("ok", "2.0.0", """[ { "name": "land" }, { "name": "release" } ]"""));

        var offer = rig.Plugins.Update("stub", rig.Owner);
        Assert.False(offer.Applied);
        Assert.Contains("+ routes/release", offer.Changes);
        Assert.Equal("1.0.0", rig.Plugins.Get("stub")!.Version);
        Assert.Throws<PluginRefusedException>(() => rig.Perform("stub/release"));
        Assert.Throws<PluginRefusedException>(() => rig.Plugins.Accept("stub", offer.Digest, rig.Agent));

        rig.Plugins.Accept("stub", offer.Digest, rig.Owner);
        Assert.Equal("2.0.0", rig.Plugins.Get("stub")!.Version);
        Assert.Equal(Outcome.Pass, (await rig.Land("stub/release")).Outcome);
    }

    [Fact]
    public async Task The_stub_answers_a_route_request_as_an_actor_of_its_own_and_hears_a_public_kind()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("ok"));

        var end = await rig.Land();
        Assert.Equal((Outcome.Pass, "opened stub request 1 for work"), (end.Outcome, end.Words));
        var plugin = rig.Actors.Get(end.By)!;
        Assert.Equal(ActorKind.Plugin, plugin.Kind);
        Assert.False(rig.Actors.SameFamily(plugin, rig.Owner));

        var heard = rig.Heard("stub/heard", "s1");
        rig.Public("s1");
        Assert.Equal(ActorKind.Plugin, rig.Actors.Get((await heard).Actor)!.Kind);
    }

    [Fact]
    public async Task A_plugins_crash_ends_its_open_requests_broken()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("crash"));

        var end = await rig.Land();
        Assert.Equal(Outcome.Broken, end.Outcome);
        Assert.Contains("code 3", end.Words);
        Assert.Equal(ActorKind.Job, rig.Actors.Get(end.By)!.Kind);
    }

    [Fact]
    public async Task A_plugin_cannot_emit_a_core_kind_or_act_as_another_actor()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("impostor"));
        var other = rig.Bus.Open(new Request("role:supervisor", DateTimeOffset.UtcNow.AddMinutes(5), "s1"), rig.Owner);
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "forge.txt"), other);
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "owner.txt"), rig.Owner.Id);

        var end = await rig.Land();   // it answers its own request after the emit and the forged answer

        Assert.Equal(Outcome.Pass, end.Outcome);
        Assert.Null(rig.Bus.Request(other)!.End);
        var emitted = Assert.Single(rig.Bus.Journal(), p => p.Kind.EndsWith("delivery.wake@1", StringComparison.Ordinal));
        Assert.Equal(("stub/delivery.wake@1", end.By), (emitted.Kind, emitted.Actor));
    }

    [Fact]
    public async Task Its_data_folder_survives_an_update()
    {
        await using var rig = new Rig();
        var source = rig.Source(Rig.Manifest("ok"));
        File.WriteAllText(Path.Combine(source, "old.txt"), "gone after the update");
        rig.Plugins.Add(source, rig.Owner);
        var token = Path.Combine(rig.Plugins.DataOf("stub"), "token.json");
        File.WriteAllText(token, "the plugin's own sign-in");
        File.Delete(Path.Combine(source, "old.txt"));
        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("ok", "1.1.0"));

        Assert.True(rig.Plugins.Update("stub", rig.Owner).Applied);   // the same surface needs no new grant

        Assert.Equal("1.1.0", rig.Plugins.Get("stub")!.Version);
        Assert.Equal("the plugin's own sign-in", File.ReadAllText(token));
        Assert.False(File.Exists(rig.Sub("plugins/stub/app/old.txt")));
    }
}

/// <summary>A home's plugins over a scratch folder under the worktree's ignored `_fixtures/`, with the bus and the actors they need.</summary>
sealed class Rig : IAsyncDisposable
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;

    readonly string root;
    readonly FactLog<string> publicFacts;
    public readonly Actors Actors;
    public readonly Bus Bus;
    public readonly Plugins Plugins;
    public readonly Actor Agent;

    public Rig()
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        root = Path.Combine(at, "_fixtures", "plugins-tests", Guid.NewGuid().ToString("N")[..10]);
        var clock = new SystemClock();
        Actors = new Actors(Sub("actors"), clock);
        Bus = new Bus(Sub("bus"), clock, Actors.Mint(ActorKind.Job, null, false, new ActorScope("bus")));
        Plugins = new Plugins(new PluginOptions(Sub("plugins"), Bus, Actors, new HeldProcesses(Sub("held"), clock), clock));
        Agent = Actors.Mint(ActorKind.Agent, null, false, new ActorScope("build"));
        publicFacts = new FactLog<string>(Sub("unit"), "facts", clock);
        Bus.Attach("unit", publicFacts);
    }

    public Actor Owner => Actors.Owner;

    public string Sub(string name) => Path.Combine(root, name);

    /// <summary>The stub's manifest: its command runs this assembly as the stub plugin in <paramref name="mode"/>.</summary>
    public static string Manifest(string mode, string version = "1.0.0", string routes = """[ { "name": "land" } ]""", string extra = "")
    {
        var command = JsonSerializer.Serialize(new[] { "dotnet", Path.Combine(AppContext.BaseDirectory, "Daoris.Plugins.Tests.dll"), "stub", mode });
        return $$"""{ "id": "stub", "version": "{{version}}", "wire": 1, "command": {{command}}, "routes": {{routes}}, "subscribes": [ "test.public" ]{{extra}} }""";
    }

    /// <summary>A plugin's folder as its author keeps it, holding <paramref name="manifest"/>.</summary>
    public string Source(string manifest)
    {
        var folder = Directory.CreateDirectory(Sub("source-" + Guid.NewGuid().ToString("N")[..6])).FullName;
        File.WriteAllText(Path.Combine(folder, "plugin.json"), manifest);
        return folder;
    }

    /// <summary>Added and switched on by the owner; returns its source folder.</summary>
    public string On(string manifest)
    {
        var source = Source(manifest);
        Plugins.Add(source, Owner);
        Plugins.Switch("stub", true, Owner);
        return source;
    }

    public string Perform(string route = "stub/land") =>
        Plugins.Perform(new RouteCall(route, "r", "work", "main", "c0ffee"), "run-1", Owner, DateTimeOffset.UtcNow.AddMinutes(1));

    /// <summary>The route performed, and how its request ended.</summary>
    public async Task<RequestEnd> Land(string route = "stub/land")
    {
        var request = Perform(route);
        await Bus.WaitAsync(new Wait(Request: request), Bound);
        return Bus.Request(request)!.End!;
    }

    /// <summary>A public fact about the subject, journaled from a unit's log.</summary>
    public void Public(string subject) => publicFacts.Append("public", new Envelope("test.public@1", subject, Owner.Id));

    /// <summary>The first pointer of the kind (by name) about the subject, from a subscription made now.</summary>
    public async Task<Pointer> Heard(string kind, string subject)
    {
        var heard = new TaskCompletionSource<Pointer>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var _ = Bus.Subscribe(new Subscriber("heard-" + Guid.NewGuid().ToString("N")[..6], [kind], (p, _) =>
        {
            if (p.Subject == subject) heard.TrySetResult(p);
            return Task.CompletedTask;
        }));
        return await heard.Task.WaitAsync(Bound);
    }

    public async ValueTask DisposeAsync()
    {
        await Plugins.DisposeAsync();
        try { Directory.Delete(root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
