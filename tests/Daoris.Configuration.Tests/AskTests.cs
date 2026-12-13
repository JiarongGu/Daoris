using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class AskTests
{
    const string Machine = $"{Scope.Folder}/machine.json";

    /// <summary>The machine's settings: one door, `k`, whose cell is "ask".</summary>
    const string Asking = """{ "version": 1, "doors": { "k": { "kind": "door.ask@1", "is": "mcp" } }, "defaults": { "doors": { "k": "ask" } } }""";

    static Message Act => new("door.ask@1", "work");

    static async Task<Rig> Running((string Name, string Text)[]? files = null, bool window = true) =>
        await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(Asking)), .. (files ?? []).Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))]), window);

    /// <summary>A builder's session at workspace `w` and repository `r`, its consumer attached.</summary>
    static async Task<Handle> Session(Rig rig) =>
        rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w repository=r")).Body)!["consumer"]!.GetValue<long>());

    [Theory]
    [InlineData("once", null, null, Kinds.Released, nameof(Verdict.Held), false)]
    [InlineData("refuse", null, "not now", Kinds.Refused, nameof(Verdict.Held), false)]
    [InlineData("always", "workspaces/w", null, Kinds.Released, nameof(Verdict.Admitted), false)]
    [InlineData("always", "machine", null, Kinds.Released, nameof(Verdict.Held), true)]
    public async Task A_full_sessions_ask_reaches_the_window_with_its_act_door_and_scopes_a_prepare_is_served_meanwhile_once_allows_the_act_no_refuses_it_and_always_grants_its_door_at_the_scope_chosen_unless_an_edit_since_overrode_it(
        string answer, string? scope, string? said, string told, string next, bool edited)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        var body = JsonNode.Parse(asked.Message.Message.Body)!;
        Assert.Equal((Verdict.Held, Ask, (long?)sent.Seq), (sent.Verdict, asked.Message.Message.Kind, rig.Record().Single(m => m.Seq == asked.Message.Message.Re).Message.Re));
        Assert.Equal("door.ask@1 work k machine workspaces/w repositories/r", string.Join(" ", new[] { body["kind"]!, body["subject"]!, body["doors"]!.AsArray().Single()! }
            .Select(n => n.GetValue<string>()).Concat(body["always"]!.AsObject().Select(s => s.Key))));
        Assert.Equal(Prepared, (await rig.Served(Prepare, "session=t attempt=1 role=builder workspace=w")).Kind);   // while the person thinks
        if (edited)   // a narrower cell, set after a machine grant would be
        {
            await rig.Edit($"{Scope.Folder}/workspaces/w.json", """{ "version": 1, "roles": { "builder": { "doors": { "k": "ask" } } } }""");
            Assert.Equal(Changed, (await rig.Told()).Kind);
        }

        await rig.Answer(asked, answer, scope, said);

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        var ask = asked.Message.Message.Re;
        Assert.Equal((told, (long?)sent.Seq), (notice.Kind, notice.Re));
        var text = Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer && m.Message.Re == ask).Message.Text;
        Assert.True(edited ? text?.StartsWith(Plans.Overridden) == true : text == said, text);
        var written = new List<string>();
        foreach (var name in new[] { "machine", "workspaces/w", "repositories/r" })
            if (await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / $"{Scope.Folder}/{name}.grants.json") is { } bytes)
            {
                written.Add(name);
                Assert.Equal(Cell.Allow, SettingsFile.Read(bytes, Scope.Of($"{Scope.Folder}/{name}.grants.json")!.Value.Scope, grants: true).Roles["builder"].Doors["k"]);
                var changed = JsonNode.Parse((await rig.Told()).Body)!;
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""{ "is": "grant", "ask": {{ask}} }"""), changed["cause"]), changed.ToJsonString());
                Assert.Equal(Encoding.UTF8.GetString(bytes), changed["changed"]![$"{Scope.Folder}/{name}.grants.json"]!.GetValue<string>());
            }
        Assert.Equal(edited ? "" : scope ?? "", string.Join(" ", written));
        Assert.Equal(1, rig.Sets());   // the session's profile's: the kernel holds no rule of the answer's
        Assert.Equal(next, (await agent.SendAsync(Act)).Verdict.ToString());
    }

    [Theory]
    [InlineData(false, Kinds.Refused)]
    [InlineData(true, Kinds.Released)]
    public async Task An_ask_no_window_reads_is_refused_at_once_and_one_whose_window_went_holding_it_is_put_to_the_window_again(bool window, string told)
    {
        await using var rig = await Running(window: window);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        if (window)
        {
            var first = await rig.Asked();
            await rig.WindowComesBack();   // its take of the ask went with it: the window's request ends interrupted
            var again = await rig.Asked();
            Assert.Equal(first.Message.Message.Re, again.Message.Message.Re);
            await rig.Answer(again, "once");
        }

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((told, (long?)sent.Seq), (notice.Kind, notice.Re));
        if (window) return;
        var answer = Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer);   // the chain: the act, its ask, configuration's answer
        Assert.Equal(((long?)rig.Config.Consumer, "refuse", (long?)sent.Seq),
            (answer.From, (answer.Message.Attrs["answer"] as Value.Text)?.V, rig.Record().Single(m => m.Seq == answer.Message.Re).Message.Re));
        Assert.StartsWith(Plans.NoWindow, answer.Message.Text);
    }

    [Fact]
    public async Task A_providers_own_class_is_explained_after_a_grant_without_being_offered_to_the_run()
    {
        const string own = """{ "version": 1, "doors": { "run": { "kind": "act.own.run@1", "is": "own" } }, "defaults": { "doors": { "run": "ask" } } }""";
        await using var rig = await Running([(Scope.Workspace("w").File(false), own)]);
        const string session = "session=s attempt=1 role=builder workspace=w";
        var given = Given.FromBody((await rig.Served(Prepare, session)).Body);
        await using var agent = rig.Kernel.Attach(given.Consumer!.Value);
        var act = new Message("act.own.run@1", "work");

        Assert.Equal(Verdict.Held, (await agent.SendAsync(act)).Verdict);
        await rig.Answer(await rig.Asked(), "always", "workspaces/w");

        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        Assert.Equal(Verdict.Admitted, (await agent.SendAsync(act)).Verdict);
        Assert.Equal(["k"], given.Doors.Keys);
        Assert.Equal(given.Doors.Keys, Given.FromBody((await rig.Served(Prepare, session)).Body).Doors.Keys);
        var explained = Given.FromBody((await rig.Served(Explain, "role=builder workspace=w")).Body);
        Assert.Equal(new Door(act.Kind, DoorIs.Own, Cell.Allow), explained.Doors["run"]);
    }

    [Fact]
    public async Task An_act_withdrawn_while_the_window_holds_its_ask_withdraws_the_windows_ask()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        var withdrawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var told = asked.Ended.Register(withdrawn.SetResult);

        await agent.SendAdmittedAsync(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });   // the kernel's ask ends with its act

        await withdrawn.Task.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task An_ask_the_window_does_not_answer_by_its_deadline_times_out_its_take_renewed_until_then_and_the_windows_ask_withdrawn()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        var deadline = asked.Message.Message.Deadline!.Value;   // the kernel's ask's

        for (var at = rig.Clock.Now; at < deadline;)   // past the lease: configuration renews its take each half of it, and waits last for the deadline
        {
            at = at + FakeClock.Lease / 2 < deadline ? at + FakeClock.Lease / 2 : deadline;
            await rig.Clock.UntilWaiting(at, Patience.Token);   // set once the renewal before it was carried out
            rig.Clock.Now = at;
            await rig.Window.Renew(asked.Receipt);   // the person still thinks
        }

        var told = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.TimedOut, (long?)sent.Seq), (told.Kind, told.Re));
        Assert.True(asked.Ended.IsCancellationRequested);
    }
}
