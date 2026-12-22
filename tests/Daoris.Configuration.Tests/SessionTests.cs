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
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_the_runtime_can_reuse_a_consumer_and_only_the_new_attempt_can_release_it_even_after_withdrawal(bool withdraw)
    {
        await using var rig = await Rig.Open();
        await rig.Served(Prepare, Builder);
        var first = Assert.Single(rig.Opened());
        var move = new Message(Prepare, "s")
        {
            Request = true, Deadline = rig.Clock.Now.AddHours(1),
            Attrs = Attrs.None.With("session", "s").With("role", "builder").With("workspace", "w").With("repository", "r")
                .With("attempt", 2).With("reuse", first.Id).With("provider", "next"),
        };
        await using var agent = rig.Kernel.Attach(first.Id);
        Assert.Equal(Verdict.Denied, (await agent.SendAsync(move).WaitAsync(Patience.Token)).Verdict);
        if (withdraw) Assert.Equal(Kinds.Ended, (await rig.Withdrawn(move)).Word);
        foreach (var provider in new[] { "next", "ignored" })
        {
            var prepared = await rig.Runtime.CallAsync(move with { Attrs = move.Attrs.With("provider", provider) }).WaitAsync(Patience.Token);
            Assert.Null(Assert.Single(rig.Opened()).Ended);
            var given = Given.FromBody(prepared.Reply!.Message.Body);
            Assert.Equal((first.Id, "next"), (given.Consumer, given.Cast.Provider));
        }
        Assert.Equal(Refused, (await rig.Served(Release, Builder)).Kind);
        Assert.Equal(Value.Of("next"), Assert.Single(rig.Opened()).Attrs["provider"]);
        Assert.Equal(Released, (await rig.Served(Release, "session=s attempt=2")).Kind);
    }

    [Theory]
    [InlineData("p", null, false, "day", false)]
    [InlineData("p", null, true, "day", true)]
    [InlineData("p", "day", false, "day", true)]
    [InlineData("p", "other", false, null, false, "another account")]
    [InlineData("q", null, true, "first", false)]
    [InlineData("q", "night", false, "night", true)]
    [InlineData("q", "off", false, null, false, "no account ready")]
    [InlineData("bare", null, true, null, false)]
    public async Task ForRun_keeps_the_attempt_home_only_on_its_provider(string provider, string? pin, bool pinned,
        string? account, bool selectedPin, string? refusal = null)
    {
        var settings = SettingsFile.Read(Host.Wiring.Core, """
            { "version": 1, "defaults": { "env": { "MODE": "build" } }, "accounts": {
              "p": [{ "name":"day", "env":{"HOME":"day"} }],
              "q": [{ "name":"first", "env":{"HOME":"first"} }, { "name":"night", "env":{"HOME":"night"} }] } }
            """, Scope.Machine);
        Given Resolve(Cast cast) => Given.Of(null, Profile.Resolve([settings], new(), "builder", cast), "revision");
        var attempt = Resolve(new("p", Account: pinned ? "day" : null));
        var request = new Cast(provider, "model", "high", pin);
        var run = await attempt.ForRunAsync(request, cast =>
        {
            Assert.NotEqual(attempt.Cast.Provider, cast.Provider);
            var reply = new Message(Explained, "s") { Body = Resolve(cast).ToBody() };
            return Task.FromResult(new Answer(1, new Stored(2, null, default, reply), null, null, null));
        });
        if (refusal is not null) Assert.Contains(refusal, run.Refusal);
        else
        {
            Assert.Null(run.Refusal);
            Assert.Equal((request with { Account = account }, selectedPin), (run.Cast, run.Pinned));
            Assert.Equal(("build", account), (run.Env["MODE"], run.Env.GetValueOrDefault("HOME")));
            var expected = Profile.Resolve([settings], new(), "builder", request) with { Pinned = selectedPin };
            Assert.Equal(expected.GivenHash, run.GivenHash);
        }
    }

    [Theory]
    [InlineData(null, "", "z")]
    [InlineData(null, "z", "a")]
    [InlineData(null, "z a", null)]
    [InlineData("a", "a", null)]
    [InlineData("off", "", null)]
    [InlineData("a", "", "a", true)]
    public async Task Prepare_walks_enabled_accounts_in_order_and_never_substitutes_for_an_unavailable_pin(string? pin, string except, string? chosen, bool automatic = false)
    {
        const string machine = """
            { "version": 1, "roles": { "builder": {} }, "accounts": { "p": [
              { "name": "off", "env": {}, "enabled": false },
              { "name": "z", "env": { "HOME": "/z" } }, { "name": "a", "env": { "HOME": "/a" } }
            ] } }
            """;
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))));
        var attrs = Attrs.None.With("session", "s").With("attempt", 1).With("role", "builder").With("provider", "p")
            .With("except", Value.List(except.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        if (automatic) attrs = attrs.With("selection", "automatic");
        var request = new Message(Prepare, "s")
        {
            Request = true, Deadline = rig.Clock.Now.AddHours(1), Attrs = pin is null ? attrs : attrs.With("account", pin)
        };
        var explain = await rig.Runtime.CallAsync(request with { Kind = Explain }).WaitAsync(Patience.Token);
        var explained = Given.FromBody(explain.Reply!.Message.Body);
        Assert.Equal(chosen, explained.Refusal is null ? explained.Cast.Account : null);
        var answer = await rig.Runtime.CallAsync(request).WaitAsync(Patience.Token);
        var reply = answer.Reply!.Message;
        if (chosen is null)
        {
            Assert.Equal(Refused, reply.Kind);
            Assert.Contains("no account ready", reply.Text);
            Assert.Empty(rig.Opened());
            return;
        }
        var given = JsonNode.Parse(reply.Body)!;
        Assert.Equal(chosen, given["cast"]!["account"]?.GetValue<string>());
        Assert.Equal(explained.GivenHash, given["givenHash"]!.GetValue<string>());
        Assert.False(given["pinned"]!.GetValue<bool>());
        Assert.Equal("/" + chosen, given["env"]!["HOME"]!.GetValue<string>());
        Assert.Equal(Value.Of(chosen), Assert.Single(rig.Opened()).Attrs["account"]);
    }

    [Theory]
    [InlineData(Kinds.TakeResume)]
    [InlineData(Kinds.RequestRehome)]
    public async Task A_full_session_and_its_helper_can_each_continue_only_their_own_work(string kind)
    {
        await using var rig = await Rig.Open();
        await rig.Served(Prepare, Builder);
        var session = Assert.Single(rig.Opened());
        var helper = new Consumer(100, session.Id, Attrs.None.With("kind", "helper").With("session", "child"), rig.Clock.Now);
        var rules = new Authority(new(Host.Wiring.Core.Charter.Rules), new(rig.Store.Load().Conditions), _ => [new Consumer(rig.Config.Consumer, null,
            Attrs.None.With(Services.Attr, Services.Config), rig.Clock.Now)]);
        Judged Decide(string? previous, params Consumer[] chain) =>
            Gate.Decide(new([.. chain], kind, "work", previous is null ? Attrs.None : Attrs.None.With("previous.session", previous), rig.Clock.Now), rules).Judged;
        Assert.Equal(Judged.Allowed, Decide("s", session));
        Assert.Equal(Judged.Denied, Decide("child", session));
        Assert.Equal(Judged.Allowed, Decide("child", helper, session));
        Assert.Equal(Judged.Denied, Decide("s", helper, session));
        Assert.Equal(Judged.Denied, Decide(null, session));
        Assert.Equal(Judged.Denied, Decide("s", helper with { Attrs = Attrs.None.With("kind", "helper") }, session));
        var runtime = rig.Store.Load().Consumers.Single(c => c.Id == rig.Runtime.Consumer);
        Assert.Equal(Judged.Denied, Decide("s", runtime));
        Judged Claim(Consumer who, string service) =>
            Gate.Decide(new([who], kind, "work", Attrs.None.With("previous.service", service).With("previous.charter", "true"), rig.Clock.Now), rules).Judged;
        Assert.Equal(kind == Kinds.TakeResume ? Judged.Allowed : Judged.Denied, Claim(runtime, Services.Runtime));
        Assert.Equal(Judged.Denied, Claim(runtime, Services.Config));
        Assert.Equal(Judged.Denied, Claim(runtime, Services.Window));
        Assert.Equal(Judged.Denied, Claim(session, Services.Runtime));
        var window = rig.Store.Load().Consumers.Single(c => c.Id == rig.Window.Consumer);
        Assert.Equal(kind == Kinds.RequestRehome ? Judged.Allowed : Judged.Denied, Claim(window, Services.Window));
        Assert.Equal(Judged.Denied, Claim(window, Services.Runtime));
        Assert.Equal(Judged.Denied, Claim(session, Services.Window));
        Assert.Equal(Judged.Denied, Decide("s", window));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_the_chartered_window_can_reclaim_a_previous_chartered_windows_request(bool previousChild)
    {
        using var store = new Rig.Held();
        static async Task<Handle> Child(Rig rig)
        {
            await rig.Served(Prepare, Builder);
            await using var session = rig.Kernel.Attach(Assert.Single(rig.Opened()).Id);
            var attrs = Attrs.None.With("kind", "helper").With("service", "window").With("charter", "true");
            return rig.Kernel.Attach((await session.SendAdmittedAsync(OpenConsumer("child", attrs))).Made!.Value);
        }

        Message request;
        await using (var before = await Rig.Open(store: store))
        {
            await using var child = await Child(before);
            await before.Runtime.DeclareAndJoinAsync("work", ["work@1"], 1, TimeSpan.FromMinutes(1));
            request = new Message("work@1", "work") { Request = true, Deadline = before.Clock.Now.AddHours(1), Key = "window" };
            await (previousChild ? child : before.Window).SendAdmittedAsync(request);
        }

        await using var after = await Rig.Open(store: store);
        await using var impostor = await Child(after);
        Assert.Equal(Verdict.Denied, (await after.Runtime.SendAsync(request)).Verdict);
        Assert.Equal(Verdict.Denied, (await (previousChild ? after.Window : impostor).SendAsync(request)).Verdict);
        if (previousChild) return;
        await after.Window.SendAdmittedAsync(request);
        Assert.Equal(after.Window.Consumer, store.Load().Requests.Single(r => r.Seq == store.Find("window")!.Seq).Maker);
    }

    [Fact]
    public async Task Only_the_runtime_can_withdraw_for_a_session_without_its_handle_and_only_for_the_makers_session()
    {
        await using var rig = await Rig.Open();
        await rig.Served(Prepare, Builder);
        await using var maker = rig.Kernel.Attach(Assert.Single(rig.Opened()).Id);
        var request = new Message("work@1", "work") { About = rig.Window.Consumer, Request = true, Key = "q", Deadline = rig.Clock.Now.AddHours(1) };
        var sent = await maker.SendAdmittedAsync(request);
        async Task<Verdict> Withdraw(Handle who, string session)
        {
            using var unit = who.BeginUnit();
            var index = unit.Withdraw(request.Key, forSubject: session);
            return (await unit.CommitAsync().WaitAsync(Patience.Token))[index].Verdict;
        }

        Assert.Equal(Verdict.Denied, await Withdraw(rig.Config, "s"));
        Assert.Equal(Verdict.Denied, await Withdraw(rig.Runtime, "other"));
        Assert.Equal(Verdict.Admitted, await Withdraw(rig.Runtime, "s"));
        Assert.Equal(Kinds.Ended, rig.Store.Ending(sent.Seq)?.Word);
        Assert.Equal(maker.Consumer, Assert.Single(rig.Record(), m => m.Message.Kind == Kinds.Withdraw).From);
    }

    [Fact]
    public async Task Only_configuration_can_replace_a_sessions_attributes()
    {
        await using var rig = await Rig.Open();
        await rig.Served(Prepare, Builder);
        var consumer = Assert.Single(rig.Opened());
        await using var session = rig.Kernel.Attach(consumer.Id);
        var attrs = consumer.Attrs.With("session", "other");
        var replace = new Message(Kinds.ConsumerAttrs, "s") { Body = $$"""{"consumer":{{consumer.Id}},"attrs":{{attrs.ToJson()}} }""" };
        Assert.Equal(Verdict.Denied, (await session.SendAsync(replace)).Verdict);
        Assert.Equal(Verdict.Denied, (await rig.Runtime.SendAsync(replace)).Verdict);
        Assert.Equal(Verdict.Admitted, (await rig.Config.SendAsync(replace)).Verdict);
        var dropPlace = replace with { Body = $$"""{"consumer":{{consumer.Id}},"attrs":{"session":"other"} }""" };
        Assert.Equal(Verdict.Denied, (await rig.Config.SendAsync(dropPlace)).Verdict);
        Assert.Equal(attrs, Assert.Single(rig.Opened()).Attrs);
    }

    [Theory]
    [InlineData("full", "session", "act.n@1", nameof(Verdict.Denied))]
    [InlineData("full", "session", "other.act@1", nameof(Verdict.Admitted))]
    [InlineData("restricted", "session", "act.allow@1", nameof(Verdict.Admitted))]
    [InlineData("restricted", "helper", "act.allow@1", nameof(Verdict.Admitted))]
    [InlineData("restricted", "helper", "other.act@1", Plans.Never)]
    public async Task A_prepare_is_answered_with_what_is_given_opens_its_consumer_with_its_sessions_attributes_and_its_set_judges_it_and_its_helpers_a_restricted_ones_ask_refused_at_once(
        string harness, string by, string kind, string judged)
    {
        var machine = $$"""
            { "version": 1, "defaults": { "harness": "{{harness}}", "doors": { "k": "ask", "n": false }, "env": { "A": "1" }, "cast": { "provider": "p" }, "queues": { "q": true } },
              "doors": { "a": { "kind": "act.*", "is": "tool" }, "k": { "kind": "act.k@1", "is": "mcp" },
                         "n": { "kind": "act.n@1", "is": "plugin" }, "h": { "kind": "kernel.consumer.open", "is": "own" } }, "queues": { "q": "work.q@1" } }
            """;
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(false), Encoding.UTF8.GetBytes(machine))));

        var reply = await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w room=m");

        var consumer = Assert.Single(rig.Opened());
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, machine, Scope.Machine)], new Place("w", Room: "m"), "builder");
        var expected = JsonNode.Parse($$"""
            { "harness": "{{harness}}", "doors": { "a": { "kind": "act.*", "is": "tool", "cell": "allow" },
              "k": { "kind": "act.k@1", "is": "mcp", "cell": "ask" }, "n": { "kind": "act.n@1", "is": "plugin", "cell": "refused" } },
              "env": { "A": "1" }, "cast": { "provider": "p" }, "pinned": false, "onLimit": ["account", "agent", "wait"], "next": [],
              "queues": { "q": "work.q@1" }, "consumer": {{consumer.Id}}, "profileHash": "{{profile.ProfileHash}}", "askSeconds": {{profile.AskSeconds}},
              "givenHash": "{{profile.GivenHash}}", "revision": "{{JsonNode.Parse(rig.Record().Single(m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!["revision"]!.GetValue<string>()}}" }
            """);
        foreach (var (name, door) in JsonNode.Parse(Given.BuiltIn.ToBody())!["doors"]!.AsObject()) expected!["doors"]![name] = door!.DeepClone();
        Assert.Equal(Prepared, reply.Kind);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(reply.Body)), reply.Body);
        Assert.Equal(Attrs.None.With("kind", "agent").With("role", "builder").With("place", Value.List(["workspaces/w", "rooms/m"])).With("session", "s")
            .With("profile", profile.ProfileHash).With("provider", "p").With("revision", Given.FromBody(reply.Body).Revision), consumer.Attrs);
        await using var session = rig.Kernel.Attach(consumer.Id);
        await using var helper = by == "helper"
            ? rig.Kernel.Attach((await session.SendAdmittedAsync(new Message(Kinds.ConsumerOpen, "work") { Body = """{ "attrs": { "kind": "helper" } }""" })).Made!.Value)
            : null;
        Assert.Equal(judged, await rig.Judged(helper ?? session, new Message(kind, "work")));
    }

    [Theory]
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_release_ends_its_consumer_and_retires_its_set_finding_a_consumer_that_ended_itself_ended_and_one_whose_end_the_record_refuses_keeps_its_attempt(
        bool ended)
    {
        await using var rig = await Rig.Open();
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        if (ended) await agent.SendAdmittedAsync(new Message(Kinds.ConsumerEnd, "s") { Body = $$"""{"consumer":{{consumer}}}""" });
        else rig.Store.RefuseOnce(changes => changes.Consumers.Any(c => c.Id == consumer && c.Ended is not null));

        var (first, second) = (await rig.Served(Release, Builder), await rig.Served(Release, Builder));

        Assert.Equal(ended ? (Released, Refused) : (Refused, Released), (first.Kind, second.Kind));
        Assert.StartsWith($"{Release} is refused: ", (ended ? second : first).Text);
        Assert.Equal((false, 0), (Assert.Single(rig.Opened()).Ended is null, rig.Sets()));
    }

    [Theory]
    [InlineData(Prepare, Builder + " room=m", "its place names both a repository and a room, where one or neither is expected")]
    [InlineData(Prepare, "session=s attempt=1 workspace=w", "it lacks its role")]
    [InlineData(Release, "session=s attempt=1", "it names no attempt that is prepared")]
    [InlineData(Prepare, "session=s attempt=1 role=builder workspace=w.grants", "the name w.grants is refused")]
    public async Task A_request_configuration_cannot_serve_is_refused_with_its_sentence_and_leaves_nothing(string kind, string attrs, string why)
    {
        await using var rig = await Rig.Open();

        var reply = await rig.Served(kind, attrs);

        Assert.Equal(Refused, reply.Kind);
        Assert.StartsWith($"{kind} is refused: ", reply.Text);
        Assert.Contains(why, reply.Text);
        Assert.Empty(rig.Opened());
        Assert.Equal(0, rig.Sets());
    }
}
