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

    /// <summary>The machine's settings: one door and one queue, its builder's cell, environment and whether it serves the queue as given.</summary>
    static string Settings(string cell, string env = "1", string serves = "true") => $$"""
        { "version": 1, "doors": { "d": { "kind": "door.run@1", "is": "tool" } }, "queues": { "q": "{{Work}}" },
          "roles": { "builder": { "doors": { "d": {{cell}} }, "env": { "A": "{{env}}" }, "queues": { "q": {{serves}} } } } }
        """;

    const string Work = "work.run@1";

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
        Assert.Contains(broken ? Assert.Throws<FormatException>(() => SettingsFile.Read(text, Scope.Machine)).Message : Platform.Held, told.Text);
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
        Assert.Equal(profiles.Distinct().Count(), rig.Sets());
        foreach (var s in sessions) await s.Agent.DisposeAsync();
    }

    [Fact]
    public async Task A_change_to_what_is_given_only_tells_its_sessions_consumer_config_given_changed_changes_no_set_or_queue_it_joined_and_a_resend_is_answered_with_it()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        var (rules, attrs) = (Rules(rig), rig.Opened().Single().Attrs);

        await rig.Edit(Machine, Settings("\"allow\"", env: "2", serves: "false"));

        var told = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var given = JsonNode.Parse(told.Body)!;
        Assert.Equal((GivenChanged, (long?)consumer, "2", 0), (told.Kind, told.About, given["env"]!["A"]!.GetValue<string>(), given["queues"]!.AsObject().Count));
        Assert.Equal(rules, Rules(rig));
        Assert.Equal(attrs, rig.Opened().Single().Attrs);
        var reply = await rig.Served(Prepare, Builder);
        Assert.True(JsonNode.DeepEquals(given, JsonNode.Parse(reply.Body)), reply.Body);
        var work = await rig.Runtime.SendAdmittedAsync(new Message(Work, "work"));
        Assert.Equal(work.Seq, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Seq);   // a live session is never moved between groups
    }

    [Fact]
    public async Task A_switch_the_record_refuses_leaves_its_session_on_its_old_set_is_told_rejected_and_is_tried_again_at_the_next_reload()
    {
        await using var rig = await Running(Settings("\"allow\""));
        var consumer = JsonNode.Parse((await rig.Served(Prepare, Builder)).Body)!["consumer"]!.GetValue<long>();
        await using var agent = rig.Kernel.Attach(consumer);
        var profile = (rig.Opened().Single().Attrs["profile"] as Value.Text)!.V;
        rig.Store.Refuse(changes => changes.Consumers.Any(c => c.Id == consumer));

        await rig.Edit(Machine, Settings("false"));

        var (rejected, changed) = (await rig.Told(), await rig.Told());
        Assert.Equal((Rejected, "s", Changed), (rejected.Kind, rejected.Subject, changed.Kind));
        Assert.Contains("the disk is full", rejected.Text);
        Assert.Contains(profile, rejected.Text);
        Assert.Equal(nameof(Verdict.Admitted), await rig.Judged(agent, Act));

        await rig.Edit(Machine, Settings("false", env: "2"));   // the record's one refusal is spent, and the door's cell is as the last edit left it

        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal(nameof(Verdict.Denied), await rig.Judged(agent, Act));
    }

    static List<long> Rules(Rig rig) => [.. rig.Store.Load().Conditions.Where(c => c.SetBy == rig.Config.Consumer).Select(c => c.Id)];
}
