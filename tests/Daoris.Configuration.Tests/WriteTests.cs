using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class WriteTests
{
    const string Machine = $"{Scope.Folder}/machine.json";
    const string Before = """{ "version": 1, "roles": { "before": {} } }""", After = """{ "version": 1, "roles": { "after": {} } }""";

    static async Task<Rig> Running(params (string Name, string Text)[] files) =>
        await Rig.Open(await Rig.Holding(files.Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))));

    static async Task<string?> OnDisk(Rig rig, string name) =>
        await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / name) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    [Fact]
    public async Task A_write_replacing_the_hash_explain_gives_lands_reloads_with_its_cause_and_is_answered_with_the_revision_now_in_force()
    {
        await using var rig = await Running((Machine, Before));
        var files = JsonNode.Parse((await rig.Served(Explain, "role=builder")).Body)!["files"]!;

        var reply = await rig.Served(Write, $"scope=machine replaces={files[Machine]!.GetValue<string>()}", After);

        var changed = JsonNode.Parse((await rig.Told()).Body)!;
        Assert.Equal((Written, changed["revision"]!.GetValue<string>()), (reply.Kind, JsonNode.Parse(reply.Body)!["revision"]!.GetValue<string>()));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""{ "is": "write", "by": {{rig.Runtime.Consumer}} }"""), changed["cause"]), changed.ToJsonString());
        Assert.Equal((After, After), (changed["changed"]![Machine]!.GetValue<string>(), await OnDisk(rig, Machine)));
    }

    [Fact]
    public async Task A_write_whose_hash_is_the_files_in_force_but_not_its_bytes_on_disk_is_refused_naming_theirs_and_nothing_is_written()
    {
        const string Broken = """{ "version": 2 }""";
        await using var rig = await Running((Machine, Before));
        await rig.Edit(Machine, Broken);   // broken, so the file in force, whose hash the write names, stays as it was
        Assert.Equal(Rejected, (await rig.Told()).Kind);

        var reply = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(Before)}", After);

        Assert.Equal(Refused, reply.Kind);
        Assert.Contains(Rig.Sha(Broken), reply.Text);
        Assert.Equal(Broken, await OnDisk(rig, Machine));
    }

    [Fact]
    public async Task An_explain_is_answered_with_what_applies_at_its_role_and_place_from_the_files_in_force()
    {
        (string Name, string Text)[] files =
        [
            (Machine, """{ "version": 1, "doors": { "d": { "kind": "door.run@1", "is": "tool" } }, "defaults": { "env": { "A": "1" } } }"""),
            ($"{Scope.Folder}/repositories/r.json", """{ "version": 1, "roles": { "builder": { "env": { "A": "2" } }, "reviewer": { "harness": "restricted" } } }"""),
        ];
        await using var rig = await Running(files);

        var reply = await rig.Served(Explain, "role=builder workspace=w repository=r");

        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        var profile = Profile.Resolve([.. files.Select(f => SettingsFile.Read(f.Text, Scope.Of(f.Name)!.Value.Scope))], new Place("w", Repository: "r"), "builder");
        var hashes = loaded["files"].Deserialize<Dictionary<string, string>>()!.ToImmutableSortedDictionary(StringComparer.Ordinal);
        Assert.Equal(Explained, reply.Kind);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Explanation.Of(profile, hashes, loaded["revision"]!.GetValue<string>()).ToBody()), JsonNode.Parse(reply.Body)), reply.Body);
    }
}
