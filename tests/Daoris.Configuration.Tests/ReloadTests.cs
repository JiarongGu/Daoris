using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class ReloadTests
{
    const string Builder = "session=s attempt=1 role=builder workspace=w", Machine = $"{Scope.Folder}/machine.json";

    /// <summary>The machine's settings: one door, its builder's cell and environment as given.</summary>
    static string Settings(string cell, string env = "1") => $$"""
        { "version": 1, "doors": { "d": { "kind": "door.run@1", "is": "tool" } },
          "roles": { "builder": { "doors": { "d": {{cell}} }, "env": { "A": "{{env}}" } } } }
        """;

    static async Task<Rig> Running(string machine) => await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine))));

    static Message Act => new("door.run@1", "work");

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
        Assert.Equal(files.ToDictionary(f => f.Key, f => Sha(f.Value)), body.GetProperty("files").Deserialize<Dictionary<string, string>>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "is": "edit" }"""), JsonNode.Parse(body.GetProperty("cause").GetRawText())));
        Assert.Equal(new Dictionary<string, string?> { [name] = text }, body.GetProperty("changed").Deserialize<Dictionary<string, string?>>());
    }

    [Fact]
    public async Task A_change_whose_tell_the_record_refuses_is_told_by_the_next_reload_with_all_that_changed_since()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Refuse(changes => changes.Messages.Any(m => m.Message.Kind == Changed) && refused.TrySetResult());
        var (workspace, text) = ($"{Scope.Folder}/workspaces/w.json", """{ "version": 1 }""");

        await rig.Edit(Machine, Settings("false"));
        await refused.Task.WaitAsync(Patience.Token);
        await rig.Edit(workspace, text);

        var told = JsonDocument.Parse((await rig.Told()).Body).RootElement;
        Assert.Equal(new Dictionary<string, string?> { [Machine] = Settings("false"), [workspace] = text },
            told.GetProperty("changed").Deserialize<Dictionary<string, string?>>());
    }

    [Fact]
    public async Task A_file_broken_while_running_keeps_its_last_good_in_force_and_each_broken_edit_is_told_rejected_with_the_revision_unchanged()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        const string broken = """{ "version": 1, "defaults": [] }""";

        foreach (var _ in new[] { "edited", "saved again" })
        {
            await rig.Edit(Machine, broken);
            var told = await rig.Told();
            Assert.Equal((Rejected, Machine, Assert.Throws<FormatException>(() => SettingsFile.Read(broken, Scope.Machine)).Message), (told.Kind, told.Subject, told.Text));
        }

        var given = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!;   // served after the reload: one loop reads both
        Assert.Equal((loaded["revision"]!.GetValue<string>(), "1"), (given["revision"]!.GetValue<string>(), given["env"]!["A"]!.GetValue<string>()));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Changed);
    }

    [Fact]
    public async Task A_read_of_the_folder_that_fails_is_told_rejected_with_its_sentence_and_the_next_edit_loads()
    {
        await using var rig = await Running(Settings("\"allow\""));
        rig.Platform.FailNextRead();

        await rig.Edit(Machine, Settings("false"));

        var failed = await rig.Told();
        Assert.Equal((Rejected, Scope.Folder), (failed.Kind, failed.Subject));
        Assert.Contains(Platform.Held, failed.Text);
        await rig.Edit(Machine, Settings("false"));   // saved again, once the editor let go
        var changed = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal(Settings("false"), changed["changed"]![Machine]!.GetValue<string>());
    }

    [Fact]
    public async Task A_watch_that_ends_is_opened_again_and_the_folder_read_again_so_an_edit_no_watch_heard_is_told()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var reopening = rig.Store.Hold(changes => changes.Messages.Any(m => m.Message.Kind == HalProtocol.OpenWatch));

        rig.Platform.EndWatch();

        await reopening;   // configuration's open again, held until the edit is made
        await rig.Edit(Machine, Settings("false"));
        rig.Store.Go();
        var changed = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal(Settings("false"), changed["changed"]![Machine]!.GetValue<string>());
    }

    [Fact]
    public async Task A_watch_not_given_again_is_told_rejected_with_its_sentence_and_configuration_serves_on_without_one()
    {
        await using var rig = await Running(Settings("\"allow\""));

        await rig.Files.DeleteAsync(FilePath.Parse(Rig.Home) / Scope.Folder, tree: true);   // the watch ends with its folder, which is not there to watch again

        var rejected = await rig.Told();
        var reply = await rig.Served(Prepare, Builder);
        Assert.Equal((Rejected, Scope.Folder, Prepared), (rejected.Kind, rejected.Subject, reply.Kind));
        Assert.Contains(nameof(Fault.NotFound), rejected.Text);
        Assert.Equal(2, rig.Record().Count(m => m.Message.Kind == HalProtocol.OpenWatch && m.From == rig.Config.Consumer));   // its start's and one again
    }

    [Theory]
    [InlineData("builder builder", "Denied Denied")]
    [InlineData("builder reviewer", "Denied Admitted")]
    public async Task A_session_whose_profile_changed_is_judged_by_its_new_set_at_its_next_message_sessions_on_one_profile_switch_together_and_a_set_is_retired_once_no_one_carries_it(
        string roles, string after)
    {
        await using var rig = await Running(Settings("\"allow\""));
        var sessions = new List<(string Role, Handle Agent, Attrs Attrs)>();
        foreach (var (role, i) in roles.Split(' ').Select((role, i) => (role, i)))
        {
            var id = JsonNode.Parse((await rig.Served(Prepare, $"session={i} attempt=1 role={role} workspace=w")).Body)!["consumer"]!.GetValue<long>();
            sessions.Add((role, rig.Kernel.Attach(id), rig.Opened().Single(c => c.Id == id).Attrs));
            Assert.Equal(nameof(Verdict.Admitted), await rig.Judged(sessions[^1].Agent, Act));
        }

        await rig.Edit(Machine, Settings("false"));

        Assert.Equal(Changed, (await rig.Told()).Kind);
        var profiles = sessions.Select(s => Profile.Resolve([SettingsFile.Read(Settings("false"), Scope.Machine)], new Place("w"), s.Role).ProfileHash).ToList();
        var judged = new List<string>();
        foreach (var s in sessions) judged.Add(await rig.Judged(s.Agent, Act));
        Assert.Equal(after, string.Join(" ", judged));
        Assert.Equal(sessions.Select((s, i) => s.Attrs.With("profile", profiles[i])), sessions.Select(s => rig.Opened().Single(c => c.Id == s.Agent.Consumer).Attrs));
        Assert.Equal(profiles.Distinct().Select(p => (string?)$"profile/{p}").Order(), rig.Origins().Order());
        foreach (var s in sessions) await s.Agent.DisposeAsync();
    }

    [Fact]
    public async Task A_change_to_what_is_given_only_tells_its_sessions_consumer_config_given_changed_and_changes_no_set()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        var (rules, attrs) = (Rules(rig), rig.Opened().Single().Attrs);

        await rig.Edit(Machine, Settings("\"allow\"", env: "2"));

        var told = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal((GivenChanged, (long?)consumer, "2"), (told.Kind, told.About, JsonNode.Parse(told.Body)!["env"]!["A"]!.GetValue<string>()));
        Assert.Equal(rules, Rules(rig));
        Assert.Equal(attrs, rig.Opened().Single().Attrs);
    }

    [Fact]
    public async Task A_resend_after_a_change_is_answered_with_what_is_in_force_now()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();

        await rig.Edit(Machine, Settings("false", env: "2"));

        var revision = JsonNode.Parse((await rig.Told()).Body)!["revision"]!.GetValue<string>();
        var reply = await rig.Served(Prepare, Builder);
        var p = Profile.Resolve([SettingsFile.Read(Settings("false", env: "2"), Scope.Machine)], new Place("w"), "builder");
        var now = new Given(consumer, p.Harness, p.Doors, p.Env, p.Cast, p.ProfileHash, p.GivenHash, revision);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(now.ToBody()), JsonNode.Parse(reply.Body)), reply.Body);
    }

    [Fact]
    public async Task A_session_whose_consumer_ended_is_forgotten_at_its_switch_its_sets_retired_and_nothing_told_of_it()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using (var agent = rig.Kernel.Attach(consumer))
            await agent.SendAdmittedAsync(new Message(Kinds.ConsumerEnd, "s") { Body = $$"""{"consumer":{{consumer}}}""" });   // a session may end itself

        await rig.Edit(Machine, Settings("false"));

        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal(0, rig.Sets());
        Assert.Equal(Refused, (await rig.Served(Release, Builder)).Kind);   // no attempt is prepared
    }

    [Fact]
    public async Task A_switch_the_record_refuses_leaves_its_session_on_its_old_set_retires_the_new_is_told_rejected_and_is_tried_again_at_the_next_reload()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        var (sets, profile) = (rig.Origins(), (rig.Opened().Single().Attrs["profile"] as Value.Text)!.V);
        rig.Store.Refuse(changes => changes.Consumers.Any(c => c.Id == consumer));

        await rig.Edit(Machine, Settings("false"));

        var (rejected, changed) = (await rig.Told(), await rig.Told());
        Assert.Equal((Rejected, "s", Changed), (rejected.Kind, rejected.Subject, changed.Kind));
        Assert.Contains("the disk is full", rejected.Text);
        Assert.Contains(profile, rejected.Text);
        Assert.Equal(nameof(Verdict.Admitted), await rig.Judged(agent, Act));
        Assert.Equal(sets, rig.Origins());

        await rig.Edit(Machine, Settings("false", env: "2"));   // the record's one refusal is spent, and the door's cell is as the last edit left it

        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal(nameof(Verdict.Denied), await rig.Judged(agent, Act));
    }

    static List<long> Rules(Rig rig) => [.. rig.Store.Load().Conditions.Where(c => c.SetBy == rig.Config.Consumer).Select(c => c.Id)];

    static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
