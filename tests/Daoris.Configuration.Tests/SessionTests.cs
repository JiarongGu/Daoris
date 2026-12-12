using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class SessionTests
{
    const string Builder = "session=s attempt=1 role=builder workspace=w repository=r";

    [Theory]
    [InlineData(null, "w", "r", null, """{ "harness": "full", "doors": {}, "env": {}, "cast": {} }""")]
    [InlineData("""{ "version": 1, "doors": { "d": { "kind": "tool.run@1", "is": "tool" } }, "roles": { "builder": { "env": { "A": "1" }, "cast": { "provider": "p", "model": "m" } } } }""",
        "w", null, "m", """{ "harness": "full", "doors": { "d": { "kind": "tool.run@1", "is": "tool", "cell": "allow" } }, "env": { "A": "1" }, "cast": { "provider": "p", "model": "m" } }""")]
    public async Task A_prepare_is_answered_with_its_consumer_what_is_given_the_two_hashes_and_the_revision_and_the_consumer_passes_by_its_profiles_set(
        string? machine, string workspace, string? repository, string? room, string given)
    {
        var files = machine is null ? [] : new[] { SettingsFile.Read(machine, Scope.Machine) };
        await using var rig = await Rig.Open(await Rig.Holding(machine is null ? [] : [(Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))]));

        var reply = await rig.Served(Prepare, $"session=s attempt=1 role=builder workspace={workspace} repository={repository} room={room}");

        var consumer = Assert.Single(rig.Opened());
        var profile = Profile.Resolve(files, new Place(workspace, repository, room), "builder");
        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        var expected = JsonNode.Parse(given)!.AsObject();
        (expected["consumer"], expected["profileHash"], expected["givenHash"], expected["revision"]) =
            (consumer.Id, profile.ProfileHash, profile.GivenHash, loaded["revision"]!.GetValue<string>());
        Assert.Equal(Prepared, reply.Kind);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(reply.Body)), reply.Body);
        var attrs = Attrs.None.With("kind", "agent").With("role", "builder").With("session", "s").With("profile", profile.ProfileHash)
            .With("place", Value.List([$"workspaces/{workspace}", repository is null ? $"rooms/{room}" : $"repositories/{repository}"]));
        Assert.Equal(profile.Cast.Provider is { } provider ? attrs.With("provider", provider) : attrs, consumer.Attrs);
        await using var agent = rig.Kernel.Attach(consumer.Id);
        Assert.Equal(Verdict.Admitted, (await agent.SendAsync(new Message("tool.run@1", "work"))).Verdict);
    }

    [Theory]
    [InlineData("read", "live")]
    [InlineData("unread", "live")]
    [InlineData("read withdrawn", "live")]
    [InlineData("withdrawn", "ended live")]
    public async Task A_resend_opens_no_second_consumer_and_a_reply_refused_late_ends_its_consumer_only_where_no_reply_of_its_attempt_was_accepted(
        string before, string consumers)
    {
        await using var rig = await Rig.Open();
        foreach (var step in before.Split(' '))
            if (step == "read") await rig.Served(Prepare, Builder);
            else if (step == "unread") await rig.Runtime.SendAdmittedAsync(rig.Request(Prepare, Builder));
            else Assert.Equal(Kinds.Ended, (await rig.Withdrawn(Prepare, Builder)).Word);

        var reply = await rig.Served(Prepare, Builder);

        var opened = rig.Opened();
        Assert.Equal((consumers, opened[^1].Id), (string.Join(" ", opened.Select(c => c.Ended is null ? "live" : "ended")),
            JsonNode.Parse(reply.Body)!["consumer"]!.GetValue<long>()));
    }

    [Theory]
    [InlineData("full", "1/1 2/1 1/1 0/0")]
    [InlineData("restricted", "1/0 2/0 1/0 0/0")]
    public async Task Sessions_on_one_profile_share_its_set_until_the_last_is_released_and_a_release_ends_its_consumer(string harness, string after)
    {
        var machine = $$"""{ "version": 1, "defaults": { "harness": "{{harness}}" } }""";
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))));
        var counts = new List<string>();
        foreach (var (kind, session) in new[] { (Prepare, "a"), (Prepare, "b"), (Release, "a"), (Release, "b") })
        {
            Assert.Equal(kind == Prepare ? Prepared : Released, (await rig.Served(kind, $"session={session} attempt=1 role=builder workspace=w")).Kind);
            counts.Add($"{rig.Opened().Count(c => c.Ended is null)}/{rig.Store.Load().Conditions.Count(c => c.SetBy == rig.Config.Consumer)}");
        }
        Assert.Equal(after, string.Join(" ", counts));
    }

    [Theory]
    [InlineData(Prepare, Builder + " room=m", "its place names both a repository and a room, where one or neither is expected")]
    [InlineData(Prepare, "session=s attempt=1 workspace=w", "it lacks its session, its attempt or its role")]
    [InlineData(Release, "session=s attempt=1", "it names no attempt that is prepared")]
    [InlineData("config.session.other@1", "session=s attempt=1", "configuration does not serve it")]
    [InlineData(Prepare, "session=refused attempt=1 role=builder workspace=w", "consumer 2's kernel.consumer.open was refused: denied by rule -4")]
    public async Task A_request_configuration_cannot_serve_is_refused_with_its_sentence_and_leaves_nothing(string kind, string attrs, string why)
    {
        await using var rig = await Rig.Open();

        var reply = await rig.Served(kind, attrs);

        Assert.Equal((Refused, $"{kind} is refused: {why}"), (reply.Kind, reply.Text));
        Assert.Empty(rig.Opened());
        Assert.DoesNotContain(rig.Store.Load().Conditions, c => c.SetBy == rig.Config.Consumer);
    }
}
