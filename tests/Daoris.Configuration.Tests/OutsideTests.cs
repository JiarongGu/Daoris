using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class OutsideTests
{
    const string Repo = "settings/repositories/garden.json";
    const string Config = """{"version":1,"repositoryFolder":"/work"}""";
    const string Machine = """
        {"version":1,"doors":{"publish":{"kind":"act.publish@1","is":"tool"}},
         "roles":{"reader":{"doors":{"publish":false}}}}
        """;

    static async Task<MemoryFiles> Files(string declaration)
    {
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)), (Repo, Encoding.UTF8.GetBytes(Config)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), Encoding.UTF8.GetBytes(declaration));
        return files;
    }

    [Fact]
    public async Task Reload_reads_beside_the_reader_and_switches_the_live_gate_when_ready()
    {
        var files = await Files("""{"rules":{"act.edit@1":false}}""");
        await using var rig = await Rig.Open(files);
        var here = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden")).Body);
        await using var agent = rig.Kernel.Attach(here.Consumer!.Value);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Platform.BeforeStat = path =>
        {
            if (path.Text != "/work") return Task.CompletedTask;
            held.TrySetResult();
            return resume.Task.WaitAsync(Patience.Token);
        };
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        await rig.Edit(Repo, Config);
        try
        {
            await held.Task.WaitAsync(Patience.Token);
            var preview = await rig.Served(Explain, "role=writer repository=garden").WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(here.Revision, Given.FromBody(preview.Body).Revision);
        }
        finally { resume.TrySetResult(); }
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Equal("Denied", await rig.Judged(agent, new("act.publish@1", "s")));
    }

    [Fact]
    public async Task An_earlier_outside_ask_cannot_discard_a_later_repository_denial()
    {
        var files = await Rig.Holding(
            ("settings/machine.json", """{"version":1,"outsideRules":["/work/limits.json"]}"""u8.ToArray()),
            (Repo, Encoding.UTF8.GetBytes(Machine)));
        files.CreateFolder(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/limits.json"), """{"rules":{"act.publish@1":"ask"}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        Assert.Contains("loosen", Assert.Single(rig.Record(), m => m.Message.Kind == Rejected).Message.Text);
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=reader repository=garden")).Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    public async Task An_invalid_install_cannot_discard_a_personal_denial_or_replace_a_valid_install(string preamble)
    {
        const string bad = """
            {"version":1,"plugins":{"p":{"command":["pick"],"folder":"/work","tools":{"x":{"description":"Use","input":{}}},
            "rules":{"act.publish@1":"allow"}}},"defaults":{"doors":{"publish":false}}}
            """;
        var bytes = preamble + bad;
        await using var rig = await Rig.Open(await Rig.Holding((Repo, Encoding.UTF8.GetBytes(bytes))));
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=writer repository=garden")).Kind);
        Assert.Equal(Refused, (await rig.Served(Write, $"scope=repositories/garden replaces={Rig.Sha(bytes)}", bad)).Kind);
    }

    [Fact]
    public async Task Independent_repositories_can_use_the_same_tool_name_without_blocking_machine_edits()
    {
        const string plugin = """
            {"version":1,"plugins":{"p":{"command":["pick"],"folder":"/work","tools":{"x":{"description":"Use","input":{}}}}}}
            """;
        await using var rig = await Rig.Open(await Rig.Holding((Repo, Encoding.UTF8.GetBytes(plugin)),
            ("settings/repositories/studio.json", Encoding.UTF8.GetBytes(plugin))));
        var reply = await rig.Served(Write, "scope=machine", Machine);
        Assert.Equal(Written, reply.Kind);
        Assert.Contains("plugin.p.x", Given.FromBody((await rig.Served(Explain, "role=writer repository=garden")).Body).Doors.Keys);
    }

    [Fact]
    public async Task A_checkout_adds_a_typed_action_and_its_outside_file_binds_only_that_repository()
    {
        var files = await Files("""
            {"checks":[],"doors":{"pick":{"kind":"act.pick@1","is":"tool","description":"Pick fruit","input":{"required":["name"]}}},
             "outsideRules":["garden.rules.json"]}
            """);
        await files.WriteWholeAsync(FilePath.Parse("/work/garden.rules.json"), """{"rules":{"act.publish@1":false}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var here = Given.FromBody((await rig.Served(Prepare, "session=a attempt=1 role=writer repository=garden")).Body);
        var there = Given.FromBody((await rig.Served(Prepare, "session=b attempt=1 role=writer repository=other")).Body);
        Assert.Equal("Pick fruit", here.Doors["pick"].Description);
        Assert.Throws<JsonException>(() => here.Doors["pick"].ValidateInput(JsonElement.Parse("{}")));
        Assert.DoesNotContain("pick", there.Doors.Keys);
        await using var garden = rig.Kernel.Attach(here.Consumer!.Value);
        await using var other = rig.Kernel.Attach(there.Consumer!.Value);
        Assert.Equal("Denied", await rig.Judged(garden, new("act.publish@1", "work")));
        Assert.Equal("Admitted", await rig.Judged(other, new("act.publish@1", "work")));
    }

    [Fact]
    public async Task An_outside_ask_cannot_be_saved_as_an_always_or_disappear_on_an_unreadable_reload()
    {
        var files = await Rig.Holding(("settings/machine.json", Encoding.UTF8.GetBytes(Machine)),
            ("settings/workspaces/w.json", """{"version":1,"outsideRules":["/work/limits.json"]}"""u8.ToArray()));
        files.CreateFolder(FilePath.Parse("/work"));
        var path = FilePath.Parse("/work/limits.json");
        await files.WriteWholeAsync(path, """{"rules":{"act.edit@1":"ask"}}"""u8.ToArray());
        await using var rig = await Rig.Open(files);
        var given = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer workspace=w")).Body);
        await using var agent = rig.Kernel.Attach(given.Consumer!.Value);
        await files.DeleteAsync(path);
        await rig.Edit("settings/rooms/m.json", """{"version":1}""");
        var rejected = await rig.Told();
        Assert.Equal(Rejected, rejected.Kind);
        Assert.Contains("limits.json", rejected.Text);
        var permission = rig.Judged(agent, new("act.edit@1", "s"));
        var ask = await rig.Asked();
        Assert.Empty(WindowCard.Read(ask.Message.Message).Always ?? []);
        await rig.Answer(ask, "refuse", text: "blocked");
        Assert.Equal("blocked", await permission);
    }

    [Theory]
    [InlineData("""{"doors":{"publish":{"kind":"act.other@1","is":"own"}}}""", "publish")]
    [InlineData("""{"rules":{"act.publish@1":"allow"}}""", "allow")]
    [InlineData("""{"rules":{"act.publish@1":"ask"}}""", "publish")]
    [InlineData("""{"doors":{"all":{"is":"tool","kind":"*"}}}""", "all")]
    [InlineData("""{"plugins":{"p":{"command":["pick"],"tools":{"x":{"description":"Use","input":{}}},"rules":{"*":"allow"}}}}""", "allow")]
    [InlineData("""{"outsideRules":["missing.json"]}""", "missing.json")]
    public async Task Reject_a_bad_extension_with_its_reason_before_preparing_a_session(string declaration, string why)
    {
        await using var rig = await Rig.Open(await Files(declaration));
        var rejected = Assert.Single(rig.Record(), r => r.Message.Kind == Rejected);
        Assert.Contains(why, rejected.Message.Text);
        Assert.Equal(Refused, (await rig.Served(Prepare, "session=s attempt=1 role=reader repository=garden")).Kind);
        Assert.Empty(rig.Opened());
    }

    [Theory]
    [InlineData("""{"plugins":{"p":{"command":["pick"],"tools":{"x":{"input":{}}}}}}""", "description")]
    [InlineData("""{"plugins":{"p":{"command":["pick"],"tools":{"x":{"description":"Use","input":{"type":"array"}}}}}}""", "input")]
    [InlineData("""{"queues":{"steal":"act.plugin.p.x@1"}}""", "steal")]
    public void Refuse_an_incomplete_tool_or_competing_queue_on_read(string fields, string key)
    {
        var text = """{"version":1,"repositoryFolder":"/work",""" + fields[1..];
        Assert.Contains(key, Assert.Throws<FormatException>(() => SettingsFile.Read(Wiring.Core, text, Scope.Repository("garden"))).Message);
    }
}
