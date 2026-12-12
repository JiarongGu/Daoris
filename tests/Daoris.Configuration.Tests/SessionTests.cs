using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class SessionTests
{
    const string Builder = "session=s attempt=1 role=builder workspace=w repository=r";
    const string Never = "a restricted session is never asked: it works only through its doors";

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
    [InlineData("accepted", "live")]
    [InlineData("accepted withdrawn", "live")]
    [InlineData("withdrawn", "ended live")]
    public async Task A_resend_opens_no_second_consumer_and_a_reply_refused_late_ends_its_consumer_only_where_no_reply_of_its_attempt_was_accepted(
        string before, string consumers)
    {
        await using var rig = await Rig.Open();
        foreach (var step in before.Split(' '))
            if (step == "accepted") await rig.Served(Prepare, Builder);
            else Assert.Equal(Kinds.Ended, (await rig.Withdrawn(Prepare, Builder)).Word);

        var reply = await rig.Served(Prepare, Builder);

        var opened = rig.Opened();
        Assert.Equal((consumers, opened[^1].Id), (string.Join(" ", opened.Select(c => c.Ended is null ? "live" : "ended")),
            JsonNode.Parse(reply.Body)!["consumer"]!.GetValue<long>()));
    }

    [Theory]
    [InlineData("full", "prepare a, prepare b, release a, release b", "a/1 ab/1 b/1 -/0")]
    [InlineData("restricted", "prepare a, prepare b, release a, release b", "a/0 ab/0 b/0 -/0")]
    [InlineData("full", "prepare a, end a, release a", "a/1 -/1 -/0")]
    public async Task Sessions_on_one_profile_share_its_set_until_the_last_is_released_and_a_release_ends_its_consumer_or_finds_it_ended(
        string harness, string steps, string after)
    {
        var machine = $$"""{ "version": 1, "defaults": { "harness": "{{harness}}" } }""";
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))));
        var (sessions, counts) = (new Dictionary<long, string>(), new List<string>());
        foreach (var (verb, session) in steps.Split(", ").Select(step => (step.Split(' ')[0], step.Split(' ')[1])))
        {
            if (verb == "end")
            {
                await using var agent = rig.Kernel.Attach(sessions.Single(s => s.Value == session).Key);
                await agent.SendAdmittedAsync(new Message(Kinds.ConsumerEnd, session) { Body = $$"""{"consumer":{{agent.Consumer}}}""" });
            }
            else
            {
                var reply = await rig.Served(verb == "prepare" ? Prepare : Release, $"session={session} attempt=1 role=builder workspace=w");
                Assert.Equal(verb == "prepare" ? Prepared : Released, reply.Kind);
                if (verb == "prepare") sessions[JsonNode.Parse(reply.Body)!["consumer"]!.GetValue<long>()] = session;
            }
            var living = string.Concat(rig.Opened().Where(c => c.Ended is null).Select(c => sessions[c.Id]));
            var sets = rig.Store.Load().Conditions.Where(c => c.SetBy == rig.Config.Consumer).Select(c => c.Origin).Distinct().Count();
            counts.Add($"{(living.Length > 0 ? living : "-")}/{sets}");
        }
        Assert.Equal(after, string.Join(" ", counts));
    }

    [Fact]
    public async Task A_release_whose_end_the_record_refuses_is_answered_refused_and_keeps_its_attempt_for_the_next_release()
    {
        await using var rig = await Rig.Open();
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        rig.Store.Refuse(changes => changes.Consumers.Any(c => c.Id == consumer && c.Ended is not null));

        var (refused, released) = (await rig.Served(Release, Builder), await rig.Served(Release, Builder));

        Assert.Equal((Refused, Released), (refused.Kind, released.Kind));
        Assert.StartsWith($"{Release} is refused: ", refused.Text);
        Assert.NotNull(Assert.Single(rig.Opened()).Ended);
    }

    [Theory]
    [InlineData("full", "session", "door.allow@1", nameof(Verdict.Admitted))]
    [InlineData("full", "session", "door.ask@1", Later)]
    [InlineData("full", "session", "door.refused@1", nameof(Verdict.Denied))]
    [InlineData("full", "session", "other.act@1", nameof(Verdict.Admitted))]
    [InlineData("restricted", "session", "door.allow@1", nameof(Verdict.Admitted))]
    [InlineData("restricted", "session", "door.ask@1", Never)]
    [InlineData("restricted", "session", "door.refused@1", nameof(Verdict.Denied))]
    [InlineData("restricted", "session", "other.act@1", Never)]
    [InlineData("restricted", "helper", "other.act@1", Never)]
    public async Task A_door_allows_asks_or_refuses_as_its_cell_says_full_allows_what_no_door_names_and_a_restricted_sessions_ask_is_refused_at_once(
        string harness, string by, string kind, string judged)
    {
        var machine = $$"""
            { "version": 1, "defaults": { "harness": "{{harness}}", "doors": { "k": "ask", "n": false } },
              "doors": { "a": { "kind": "door.allow@1", "is": "tool" }, "k": { "kind": "door.ask@1", "is": "mcp" },
                         "n": { "kind": "door.refused@1", "is": "plugin" }, "h": { "kind": "kernel.consumer.open", "is": "tool" } } }
            """;
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))));
        await using var session = rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>());
        await using var helper = by == "helper"
            ? rig.Kernel.Attach((await session.SendAdmittedAsync(new Message(Kinds.ConsumerOpen, "work") { Body = """{ "attrs": {} }""" })).Made!.Value)
            : null;

        Assert.Equal(judged, await rig.Judged(helper ?? session, new Message(kind, "work")));
    }

    [Theory]
    [InlineData(Prepare, Builder + " room=m", "its place names both a repository and a room, where one or neither is expected")]
    [InlineData(Prepare, "session=s attempt=1 workspace=w", "it lacks its session, its attempt or its role")]
    [InlineData(Release, "session=s attempt=1", "it names no attempt that is prepared")]
    [InlineData("config.session.other@1", "session=s attempt=1", "configuration does not serve it")]
    [InlineData(Prepare, "session=s attempt=1 role=builder workspace=w.grants", "the name w.grants is refused")]
    [InlineData(Prepare, "session=refused attempt=1 role=builder workspace=w", Kinds.ConsumerOpen)]
    public async Task A_request_configuration_cannot_serve_is_refused_with_its_sentence_and_leaves_nothing(string kind, string attrs, string why)
    {
        await using var rig = await Rig.Open();

        var reply = await rig.Served(kind, attrs);

        Assert.Equal(Refused, reply.Kind);
        Assert.StartsWith($"{kind} is refused: ", reply.Text);
        Assert.Contains(why, reply.Text);
        Assert.Empty(rig.Opened());
        Assert.DoesNotContain(rig.Store.Load().Conditions, c => c.SetBy == rig.Config.Consumer);
    }
}
