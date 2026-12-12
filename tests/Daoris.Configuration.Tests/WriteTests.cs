using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class WriteTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Workspace = $"{Scope.Folder}/workspaces/w.json";
    const string Before = """{ "version": 1, "roles": { "before": {} } }""", After = """{ "version": 1, "roles": { "after": {} } }""";

    static async Task<Rig> Running(params (string Name, string Text)[] files) =>
        await Rig.Open(await Rig.Holding(files.Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))));

    static async Task<string?> OnDisk(Rig rig, string name) =>
        await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / name) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    [Theory]
    [InlineData("machine", Machine)]
    [InlineData("workspaces/w", Workspace)]
    public async Task A_write_replacing_the_hash_explain_gives_lands_reloads_with_its_cause_and_is_answered_with_the_revision_now_in_force(string scope, string name)
    {
        await using var rig = await Running((Machine, Before));
        var files = JsonNode.Parse((await rig.Served(Explain, "role=builder", by: rig.Window)).Body)!["files"]!;

        var reply = await rig.Served(Write, $"scope={scope} replaces={files[name]?.GetValue<string>()}", After, rig.Window);

        var changed = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal((Written, changed["revision"]!.GetValue<string>()), (reply.Kind, JsonNode.Parse(reply.Body)!["revision"]!.GetValue<string>()));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""{ "is": "write", "by": {{rig.Window.Consumer}} }"""), changed["cause"]), changed.ToJsonString());
        Assert.Equal((After, After), (changed["changed"]![name]!.GetValue<string>(), await OnDisk(rig, name)));
    }

    [Theory]
    [InlineData("machine", After, true)]
    [InlineData("machine", """{ "version": 1, "roles": [] }""", false)]
    [InlineData("machine.grants", """{ "version": 1 }""", false)]
    public async Task A_write_whose_hash_is_not_the_files_on_disk_whose_text_does_not_read_or_that_names_a_grants_file_is_refused_with_its_sentence_and_nothing_is_written(
        string scope, string text, bool edited)
    {
        await using var rig = await Running((Machine, Before));
        var (replaces, disk) = (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Before))), edited ? """{ "version": 2 }""" : Before);
        if (edited)
        {
            await rig.Edit(Machine, disk);   // broken, so the file in force, whose hash the write names, stays as it was
            Assert.Equal(Rejected, (await rig.Told()).Kind);
        }

        var reply = await rig.Served(Write, $"scope={scope} replaces={replaces}", text, rig.Window);

        Assert.Equal(Refused, reply.Kind);
        Assert.EndsWith(Record.Exception(() => SettingsFile.Replacing(text, Scope.Named(scope), replaces, Encoding.UTF8.GetBytes(disk)))!.Message, reply.Text);
        Assert.Equal((disk, null), (await OnDisk(rig, Machine), await OnDisk(rig, $"{Scope.Folder}/machine.grants.json")));
    }

    [Fact]
    public async Task An_explain_is_answered_with_what_applies_at_its_role_and_place_from_the_files_in_force()
    {
        (string Name, string Text)[] files =
        [
            (Machine, """{ "version": 1, "doors": { "d": { "kind": "door.run@1", "is": "tool" } }, "defaults": { "env": { "A": "1" } } }"""),
            (Workspace, """{ "version": 1, "roles": { "builder": { "doors": { "d": "ask" } } } }"""),
            ($"{Scope.Folder}/workspaces/v.json", """{ "version": 1, "defaults": { "harness": "restricted" } }"""),
            ($"{Scope.Folder}/repositories/r.json", """{ "version": 1, "roles": { "builder": { "env": { "A": "2" } }, "reviewer": { "harness": "restricted" } } }"""),
        ];
        await using var rig = await Running(files);

        var reply = await rig.Served(Explain, "role=builder workspace=w repository=r", by: rig.Window);

        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        var profile = Profile.Resolve([.. files.Select(f => SettingsFile.Read(f.Text, Scope.Of(f.Name)!.Value.Scope))], new Place("w", Repository: "r"), "builder");
        var hashes = loaded["files"].Deserialize<Dictionary<string, string>>()!.ToImmutableSortedDictionary(StringComparer.Ordinal);
        Assert.Equal(Explained, reply.Kind);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Explanation.Of(profile, hashes, loaded["revision"]!.GetValue<string>()).ToBody()), JsonNode.Parse(reply.Body)), reply.Body);
    }

    [Theory]
    [InlineData("""{ "w": { "kind": "config.write@1", "is": "tool" } }""", Written)]
    [InlineData("{}", Kinds.Refused)]
    public async Task A_sessions_write_is_judged_by_the_gate_alone_served_where_its_profile_has_a_door_on_it_and_refused_where_not(string doors, string answered)
    {
        await using var rig = await Running((Machine, $$"""{ "version": 1, "defaults": { "harness": "restricted" }, "doors": {{doors}} }"""));
        await using var agent = rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w")).Body)!["consumer"]!.GetValue<long>());

        var answer = await agent.CallAsync(rig.Request(Write, "scope=workspaces/w", After)).WaitAsync(Patience.Token);

        Assert.Equal((answered, answered == Written ? After : null), (answer.Reply?.Message.Kind ?? answer.Word, await OnDisk(rig, Workspace)));
    }
}
