using System.Text.Json;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>Daoris's own tools, served to every builder part beside ask, ask_part and say: typed, run on the session's copy alone, each call a row in the Decisions pane.</summary>
[Trait("Category", "Process")]
public class OwnToolsTests
{
    [Fact]
    public async Task A_builder_is_served_daoris_own_tools_each_call_a_row_with_its_arguments_and_outcome_showing_no_machine_path_and_a_path_beyond_the_copy_or_an_undeclared_check_is_refused()
    {
        using var world = new World();
        var session = await world.Start("Look", "just look");
        await world.Until(session, f => f.OfType<Settled>().Any(), "the first turn's end");
        var copy = world.Facts(session).OfType<Started>().Single().CopyPath;
        var tools = world.Spy.Started.First(r => r.WorkingDirectory == copy).Tools;
        Assert.Equal(["ask", "ask_part", "say", "done", "git_status", "git_diff", "git_log", "run_check", "commit", "run_script"], tools.Select(t => t.Name));
        Task<string> Call(string tool, Dictionary<string, string> given) => tools.Single(t => t.Name == tool).Handler(given, World.Bound);
        Task<Row> Row(string tool, RowState state) => World.RowWhere(world.SessionManager.Rows, r => r.Kind == "call" && r.Title.Words?.Args?["tool"] == tool && r.State == state);

        File.WriteAllText(Path.Combine(copy, "where.mjs"), "console.log(process.cwd());");
        Assert.Contains("?? where.mjs", await Call("git_status", []));
        Assert.Contains(copy, await Call("run_script", new() { ["path"] = "where.mjs" }));   // the builder reads its output whole
        Assert.StartsWith("Committed", await Call("commit", new() { ["message"] = "add where" }));
        var elsewhere = Path.Combine(Path.GetDirectoryName(copy)!, "elsewhere.txt");   // refusals are the agent's tool errors, in sentences it can act on
        Assert.StartsWith($"\"{elsewhere}\" is not a place inside this copy", (await Assert.ThrowsAsync<ArgumentException>(() => Call("git_diff", new() { ["staged"] = "true", ["paths"] = JsonSerializer.Serialize(new[] { elsewhere }) }))).Message);
        Assert.StartsWith("No check named \"deploy\".", (await Assert.ThrowsAsync<ArgumentException>(() => Call("run_check", new() { ["name"] = "deploy" }))).Message);

        var ran = await Row("run_script", RowState.Done);
        Assert.Equal(("lines.call.tool", "where.mjs", "lines.call.ran", "outcome.pass", "."), (ran.Title.Words!.Key, ran.Title.Words.Args!["words"], ran.Detail!.Words!.Key, ran.Detail.Words.Parts!["outcome"].Key, ran.Detail.Words.Args!["words"]));
        Assert.Equal("add where", (await Row("commit", RowState.Done)).Title.Words!.Args!["words"]);
        var beyond = await Row("git_diff", RowState.Failed);
        Assert.Equal(("staged: …/elsewhere.txt", "lines.call.refused.place"), (beyond.Title.Words!.Args!["words"], beyond.Detail!.Words!.Key));   // no machine path
        Assert.Equal(("deploy", "lines.call.refused.check"), ((await Row("run_check", RowState.Failed)).Title.Words!.Args!["words"], (await Row("run_check", RowState.Failed)).Detail!.Words!.Key));
    }

    // The served tools are fixed when the part opens, before its agent says the mode it runs in: a part that reports a mode that must not write may read with git
    // but neither commit, run a script nor run a check.
    [Fact]
    public async Task A_part_that_reports_a_read_only_mode_may_read_with_git_and_may_not_commit_run_a_script_or_run_a_check()
    {
        using var world = new World();
        var session = await world.Start("Look", "just look\nstub:mode read");
        await world.Until(session, f => f.OfType<PartMode>().Any(m => m.Access == "readonly") && f.OfType<Settled>().Any(), "the part reporting it only reads");
        var copy = world.Facts(session).OfType<Started>().Single().CopyPath;
        var tools = world.Spy.Started.First(r => r.WorkingDirectory == copy).Tools;
        Task<string> Call(string tool, Dictionary<string, string> given) => tools.Single(t => t.Name == tool).Handler(given, World.Bound);

        Assert.StartsWith("## ", await Call("git_status", []));
        foreach (var (tool, given) in new[] { ("commit", new Dictionary<string, string> { ["message"] = "m" }), ("run_script", new() { ["path"] = "a.mjs" }), ("run_check", new() { ["name"] = "checks" }) })
            Assert.StartsWith("This part runs read-only", (await Assert.ThrowsAsync<ArgumentException>(() => Call(tool, given))).Message);
        Assert.Equal(3, world.Facts(session).OfType<Called>().Count(c => c.Reason == "lines.call.refused.readonly"));
    }
}
