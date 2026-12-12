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
    [InlineData(null, "machine workspaces/w repositories/r")]
    [InlineData("""{ "version": 1, "defaults": { "doors": { "k": false } }, "roles": { "builder": { "doors": { "k": "ask" } } } }""", "workspaces/w repositories/r")]
    public async Task A_full_sessions_ask_reaches_the_window_with_the_act_its_door_and_each_scope_where_a_grant_would_allow_it(string? workspace, string offered)
    {
        await using var rig = await Running(workspace is null ? [] : [($"{Scope.Folder}/workspaces/w.json", workspace)]);
        await using var agent = await Session(rig);

        var sent = await agent.SendAsync(Act);

        var asked = (await rig.Asked()).Message;
        var body = JsonNode.Parse(asked.Message.Body)!;
        Assert.Equal((Verdict.Held, Ask, (long?)sent.Seq), (sent.Verdict, asked.Message.Kind, rig.Record().Single(m => m.Seq == asked.Message.Re).Message.Re));
        Assert.Equal(("door.ask@1", "work", "k"), (body["kind"]!.GetValue<string>(), body["subject"]!.GetValue<string>(), body["doors"]!.AsArray().Single()!.GetValue<string>()));
        Assert.Equal(offered, string.Join(" ", body["always"]!.AsObject().Select(s => s.Key)));
    }

    [Theory]
    [InlineData("once", null, null, Kinds.Released, nameof(Verdict.Held))]
    [InlineData("refuse", null, "not now", Kinds.Refused, nameof(Verdict.Held))]
    [InlineData("always", "machine", null, Kinds.Released, nameof(Verdict.Admitted))]
    [InlineData("always", "workspaces/w", null, Kinds.Released, nameof(Verdict.Admitted))]
    public async Task Once_allows_the_act_and_stores_nothing_no_refuses_it_with_the_persons_sentence_and_always_grants_its_door_at_the_scope_chosen_and_reloads(
        string answer, string? scope, string? said, string told, string next)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();

        await rig.Answer(asked, answer, scope, said);

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        var ask = asked.Message.Message.Re;
        Assert.Equal((told, (long?)sent.Seq), (notice.Kind, notice.Re));
        Assert.Equal(said, Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer && m.Message.Re == ask).Message.Text);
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
        Assert.Equal(scope ?? "", string.Join(" ", written));
        Assert.All(rig.Origins(), origin => Assert.StartsWith("profile/", origin));   // the kernel holds no rule of the answer's
        Assert.Equal(next, (await agent.SendAsync(Act)).Verdict.ToString());
    }

    [Fact]
    public async Task Always_at_a_scope_an_edit_overrode_while_the_person_thought_writes_no_grant_and_lets_the_act_go_ahead_once_saying_why()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();   // the machine offered
        await rig.Edit($"{Scope.Folder}/workspaces/w.json", """{ "version": 1, "roles": { "builder": { "doors": { "k": "ask" } } } }""");
        Assert.Equal(Changed, (await rig.Told()).Kind);

        await rig.Answer(asked, "always", "machine");

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.Released, (long?)sent.Seq), (notice.Kind, notice.Re));
        Assert.StartsWith(Overridden, Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer && m.From == rig.Config.Consumer).Message.Text);
        Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / $"{Scope.Folder}/machine.grants.json"));
        Assert.Equal(nameof(Verdict.Held), (await agent.SendAsync(Act)).Verdict.ToString());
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
        if (!window) Assert.StartsWith(NoWindow, Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer).Message.Text);
    }

    [Fact]
    public async Task While_an_ask_waits_for_the_window_a_prepare_is_answered()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var asked = await rig.Asked();   // the person thinks

        var reply = await rig.Served(Prepare, "session=t attempt=1 role=builder workspace=w");

        Assert.Equal(Prepared, reply.Kind);
        await rig.Answer(asked, "once");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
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
