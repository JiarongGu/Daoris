using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class ReloadTests
{
    const string Builder = "session=s attempt=1 role=builder workspace=w", Machine = $"{Scope.Folder}/machine.json";

    /// <summary>The machine's settings: one door, and its builder's cell and environment as given.</summary>
    static string Settings(string cell, string env = "1") => $$"""
        { "version": 1, "doors": { "d": { "kind": "act.d@1", "is": "tool" } }, "roles": { "builder": { "doors": { "d": {{cell}} }, "env": { "A": "{{env}}" } } } }
        """;

    static async Task<Rig> Running(string machine) => await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine))));

    static Message Act => new("act.d@1", "work");

    [Fact]
    public async Task A_shared_set_precedes_its_first_consumer_and_retires_after_the_last_switch_or_release()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var other = Builder.Replace("session=s", "session=t");
        var first = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        await rig.Served(Prepare, other);
        Assert.Equal(1, rig.Sets());
        var opened = rig.Record().Where(m => m.Message.Kind == Kinds.ConsumerOpen && m.From == rig.Config.Consumer).ToArray();
        Assert.Equal(["s", "t"], opened.Select(m => m.Message.Subject));
        Assert.True(rig.Record().Last(m => m.Message.Kind == Kinds.ConditionRegister).Seq < opened[0].Seq);

        var before = rig.Store.Load().LastSeq;
        await rig.Edit(Machine, Settings("false"));
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var switches = rig.Record().Where(m => m.Seq > before && m.Message.Kind is
            Kinds.ConditionRegister or Kinds.ConsumerAttrs or Kinds.ConditionRetire);
        Assert.Equal([Kinds.ConditionRegister, Kinds.ConsumerAttrs, Kinds.ConsumerAttrs, Kinds.ConditionRetire],
            switches.Select(m => m.Message.Kind));
        var changed = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.NotEqual(first.ProfileHash, changed.ProfileHash);

        before = rig.Store.Load().LastSeq;
        await rig.Edit(Machine, Settings("false", env: "2"));
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var updated = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal((first.Consumer, "2", changed.ProfileHash), (updated.Consumer, updated.Env["A"], updated.ProfileHash));
        Assert.All(rig.Opened(), c => Assert.Equal(Value.Of(updated.Revision), c.Attrs["revision"]));
        Assert.DoesNotContain(rig.Record(), m => m.Seq > before && m.Message.Kind is Kinds.ConditionRegister or Kinds.ConditionRetire);

        await rig.Served(Release, Builder);
        Assert.Equal(1, rig.Sets());
        await rig.Served(Release, other);
        Assert.Equal(0, rig.Sets());
        var record = rig.Record();
        Assert.True(record.Last(m => m.Message.Kind == Kinds.ConsumerEnd).Seq < record.Last(m => m.Message.Kind == Kinds.ConditionRetire).Seq);
    }

    const string Day = """{"name":"day","env":{"HOME":"/day"}}""", Night = """{"name":"night","env":{"HOME":"/night"}}""";

    [Theory]
    [InlineData(Night + "," + Day, "night", "/night")]
    [InlineData("""{"name":"day","enabled":false,"env":{}},""" + Night, "night", "/night")]
    [InlineData(Night, "night", "/night")]
    [InlineData(null, null, null)]
    [InlineData("""{"name":"day","env":{"HOME":"/new"}},""" + Night, "day", "/new")]
    public async Task Only_the_next_attempt_walks_the_edited_accounts(string? accounts, string? nextAccount, string? nextHome)
    {
        static string MachineWith(string? list, string mode) => $$$"""
            { "version": 1, "roles": { "builder": {} }, "defaults": { "cast": { "provider": "p" }, "env": { "MODE": "{{{mode}}}" } },
              "accounts": { {{{(list is null ? "" : $"\"p\": [{list}]")}}} } }
            """;
        await using var rig = await Running(MachineWith(Day + "," + Night, "before"));
        var first = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        await rig.Edit(Machine, MachineWith(accounts, "after"));
        Assert.Equal(Changed, (await rig.Told()).Kind);

        var again = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal((first.Consumer, first.Cast, false, "/day", "after"), (again.Consumer, again.Cast, again.Pinned, again.Env["HOME"], again.Env["MODE"]));
        Assert.Equal(Value.Of(again.Cast.Account!), Assert.Single(rig.Opened()).Attrs["account"]);
        var next = Given.FromBody((await rig.Served(Prepare, Builder.Replace("attempt=1", "attempt=2"))).Body);
        Assert.Equal((nextAccount, nextHome), (next.Cast.Account, next.Env.GetValueOrDefault("HOME")));
    }

    [Theory]
    [InlineData("p")]
    [InlineData("q")]
    public async Task Only_the_next_attempt_takes_an_edited_role_cast(string provider)
    {
        static string MachineWith(string name, string model, string effort) => $$"""
            { "version": 1, "roles": { "builder": { "cast": { "provider": "{{name}}", "model": "{{model}}", "effort": "{{effort}}" } } } }
            """;
        await using var rig = await Running(MachineWith("p", "small", "low"));
        var first = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        await rig.Edit(Machine, MachineWith(provider, "large", "high"));
        Assert.Equal(Changed, (await rig.Told()).Kind);

        var again = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal(first.Cast, again.Cast);
        Assert.Equal(first.GivenHash, again.GivenHash);
        var next = Given.FromBody((await rig.Served(Prepare, Builder.Replace("attempt=1", "attempt=2"))).Body);
        Assert.Equal(new Cast(provider, "large", "high"), next.Cast);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reload_keeps_the_requested_cast_when_rebuilding_the_reply_and_switching_the_rules(bool disable)
    {
        const string settings = """
            { "version": 1, "roles": { "builder": {} }, "defaults": { "cast": { "provider": "p", "model": "large" }, "harness": "full" },
              "accounts": { "q": [{"name":"mine","env":{"HOME":"/mine"}}] } }
            """;
        await using var rig = await Running(settings);
        var first = Given.FromBody((await rig.Served(Prepare, Builder + " provider=q account=mine")).Body);
        var edited = settings.Replace("full", "restricted");
        await rig.Edit(Machine, disable ? edited.Replace("\"env\":", "\"enabled\":false,\"env\":") : edited);
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var again = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.NotEqual(first.ProfileHash, again.ProfileHash);
        Assert.Equal(first.GivenHash, again.GivenHash);
        Assert.Equal(("q", null, "/mine"), (again.Cast.Provider, again.Cast.Model, again.Env["HOME"]));
        Assert.Equal(Value.Of("mine"), Assert.Single(rig.Opened()).Attrs["account"]);
        if (disable) Assert.Equal(Refused, (await rig.Served(Prepare, "session=t attempt=1 role=builder provider=q account=mine")).Kind);
    }

    [Theory]
    [InlineData("machine.json workspaces/w.json", "machine.json", true)]
    [InlineData("machine.json", "workspaces/w.json", true)]
    [InlineData("machine.json workspaces/w.json", "workspaces/w.json", false)]
    public async Task An_edit_on_disk_tells_config_changed_with_its_cause_each_changed_file_whole_and_the_files_in_force(
        string there, string edited, bool written)
    {
        var files = there.Split(' ').ToDictionary(path => $"{Scope.Folder}/{path}", path => $$"""{ "version": 1, "roles": { "{{path}}": {} } }""");
        await using var rig = await Rig.Open(await Rig.Holding(files.Select(f => (f.Key, Encoding.UTF8.GetBytes(f.Value)))));
        var (name, text) = ($"{Scope.Folder}/{edited}", written ? """{ "version": 1, "roles": { "edited": {} } }""" : null);

        await rig.Edit(name, text);

        var told = await rig.Told();
        if (text is null) files.Remove(name);
        else files[name] = text;
        var body = JsonDocument.Parse(told.Body).RootElement;
        Assert.Equal((Changed, Scope.Folder), (told.Kind, told.Subject));
        Assert.Equal(files.ToDictionary(f => f.Key, f => Rig.Sha(f.Value)), body.GetProperty("files").Deserialize<Dictionary<string, string>>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "is": "edit" }"""), JsonNode.Parse(body.GetProperty("cause").GetRawText())));
        Assert.Equal(new Dictionary<string, string?> { [name] = text }, body.GetProperty("changed").Deserialize<Dictionary<string, string?>>());
    }

    [Theory]
    [InlineData(true, Rejected)]
    [InlineData(false, Changed)]
    public async Task An_edit_that_cannot_be_read_is_told_rejected_with_its_sentence_keeps_the_files_in_force_and_its_next_save_is_read_again(
        bool broken, string again)
    {
        await using var rig = await Running(Settings("\"allow\""));
        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        var text = broken ? """{ "version": 1, "defaults": [] }""" : Settings("false");
        if (!broken) rig.Platform.FailNextRead();   // as an editor holds the file while it saves

        await rig.Edit(Machine, text);

        var told = await rig.Told();
        Assert.Equal((Rejected, broken ? Machine : Scope.Folder), (told.Kind, told.Subject));
        Assert.Contains(broken ? Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine)).Message : Platform.Held, told.Text);
        var given = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!;   // served after the reload: one loop reads both
        Assert.Equal(loaded["revision"]!.GetValue<string>(), given["revision"]!.GetValue<string>());
        await rig.Edit(Machine, text);   // saved again
        Assert.Equal(again, (await rig.Told()).Kind);
    }

    [Fact]
    public async Task A_watch_that_ends_is_told_rejected_and_configuration_serves_on_without_one()
    {
        await using var rig = await Running(Settings("\"allow\""));

        await rig.Files.DeleteAsync(FilePath.Parse(Rig.Home) / Scope.Folder, tree: true);   // the watch ends with its folder

        var rejected = await rig.Told();
        var reply = await rig.Served(Prepare, Builder);
        Assert.Equal((Rejected, Scope.Folder, Prepared), (rejected.Kind, rejected.Subject, reply.Kind));
    }

    [Fact]
    public async Task A_switch_the_record_refuses_leaves_its_session_on_its_old_set_is_told_rejected_and_is_tried_again_at_the_next_reload()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        var profile = (rig.Opened().Single().Attrs["profile"] as Value.Text)!.V;
        rig.Store.RefuseOnce(changes => changes.Consumers.Any(c => c.Id == consumer));

        await rig.Edit(Machine, Settings("false"));

        var (rejected, changed) = (await rig.Told(), await rig.Told());
        Assert.Equal((Rejected, "s", Changed), (rejected.Kind, rejected.Subject, changed.Kind));
        Assert.Contains("the disk is full", rejected.Text);
        Assert.Contains(profile, rejected.Text);
        Assert.Equal(nameof(Verdict.Admitted), await rig.Judged(agent, Act));

        await rig.Edit(Machine, Settings("false", env: "2"));   // the record's one refusal is spent, and the door's cell is as the last edit left it

        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal(nameof(Verdict.Denied), await rig.Judged(agent, Act));
        var kept = Given.FromBody((await rig.Served(Prepare, Builder)).Body);
        Assert.Equal((consumer, "2"), (kept.Consumer!.Value, kept.Env["A"]));
    }

    // Whom a session may hand work to is judged on its consumer, so an edit to `delegates` reaches the consumer Work reads at the reload
    // that brings it into force: a revoked target is gone from it, a narrowed list replaces it whole, and the session's next attempt,
    // reusing the consumer, opens with the list then in force. Delegates are not in the profile's hash, so this is the revision's switch.
    [Fact]
    public async Task A_reload_that_narrows_or_revokes_a_role_s_delegates_reaches_its_consumer_and_its_next_attempt()
    {
        static string Team(string delegates) => $$"""
            { "version": 1, "roles": { "writer": { "delegates": [ {{delegates}} ] } } }
            """;
        const string writer = "session=s attempt=1 role=writer workspace=w";
        static string[] Allowed(Rig rig) => rig.Opened().Single(c => c.Ended is null).Attrs["delegates"] is Value.Texts texts ? [.. texts.V] : [];
        await using var rig = await Running(Team("""{ "role": "events", "workspace": "camp" }, { "role": "helper" }"""));
        var first = Given.FromBody((await rig.Served(Prepare, writer)).Body);
        Assert.Equal(["camp/events", "w/helper"], Allowed(rig));

        await rig.Edit(Machine, Team("""{ "role": "helper" }"""));
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal(["w/helper"], Allowed(rig));

        await rig.Edit(Machine, Team(""));
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Empty(Allowed(rig));
        var profile = rig.Opened().Single().Attrs["profile"];

        var reopened = await rig.Runtime.CallAsync(new Message(Prepare, "s")
        {
            Request = true, Deadline = rig.Clock.Now.AddHours(1),
            Attrs = Attrs.None.With("session", "s").With("role", "writer").With("workspace", "w").With("attempt", 2).With("reuse", first.Consumer!.Value),
        }).WaitAsync(Patience.Token);
        Assert.Equal(first.Consumer, Given.FromBody(reopened.Reply!.Message.Body).Consumer);
        Assert.Equal(profile, rig.Opened().Single().Attrs["profile"]);
        Assert.Empty(Allowed(rig));
    }
}
