using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>The doctrine as a stand-in: its plan names `AGENTS.md`, and its apply writes it.</summary>
sealed class FakeDoctrine : IDoctrine
{
    public Task<DoctrineSaid> PlanAsync(string main, CancellationToken ct) => Task.FromResult(new DoctrineSaid(true, ["AGENTS.md"], ""));

    public Task<DoctrineSaid> ApplyAsync(string main, CancellationToken ct)
    {
        File.WriteAllText(Path.Combine(main, "AGENTS.md"), "the block\n");
        return Task.FromResult(new DoctrineSaid(true, ["AGENTS.md"], "applied"));
    }
}

public class SetupTests
{
    const string Declared = """{ "paths": { "router": "docs/README.md" }, "gates": [ { "name": "checks", "run": "node t.ts" } ] }""";
    static readonly Dictionary<string, string?> Draft = new() { ["readers"] = "openai, anthropic", ["doctrine"] = "yes" };

    static Setup Make() => new(new FakeDoctrine(), (_, _, _) => throw new InvalidOperationException("nothing pushes here"));

    static Dictionary<string, string> Tree(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}"))
        .ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllText);

    [Fact]
    public async Task A_plan_is_computed_and_writes_nothing()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var (tree, head) = (Tree(repo.Folder), repo.Git("rev-parse", "HEAD"));

        var plan = await Make().PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        Assert.Empty(plan.Stops);
        Assert.Equal(["daoris.json", "AGENTS.md"], plan.Files.Select(f => f.Path));
        Assert.Equal(Declared, plan.Files[0].Before);
        Assert.Equal(["openai", "anthropic"], Declaration.Parse(plan.Files[0].After).Readers!.Families);
        Assert.Equal("docs/README.md", JsonNode.Parse(plan.Files[0].After!)!["paths"]!["router"]!.GetValue<string>());   // every key it had is kept
        Assert.Equal(tree, Tree(repo.Folder));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    [Fact]
    public async Task A_checkout_with_uncommitted_work_stops_the_plan_and_refuses_apply()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        File.WriteAllText(Path.Combine(repo.Folder, "mine.txt"), "not committed yet\n");
        var (tree, head) = (Tree(repo.Folder), repo.Git("rev-parse", "HEAD"));
        var setup = Make();

        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);
        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan, Rig.Bound);

        Assert.Equal("delivery.setup.stop.dirty", Assert.Single(plan.Stops).Key);
        Assert.Equal(StepOutcome.Refused, steps[0].Outcome);
        Assert.All(steps.Skip(1), s => Assert.Equal(StepOutcome.Skipped, s.Outcome));
        Assert.Equal(tree, Tree(repo.Folder));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    [Fact]
    public async Task Apply_writes_exactly_the_plan_and_commits_it_once_on_the_line()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var head = repo.Git("rev-parse", "HEAD").Trim();
        var setup = Make();
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan, Rig.Bound);

        // The check, the declaration, the doctrine and the commit are done; the push was not chosen.
        Assert.Equal([StepOutcome.Done, StepOutcome.Done, StepOutcome.Done, StepOutcome.Done, StepOutcome.Skipped], steps.Select(s => s.Outcome));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD~1").Trim());
        Assert.Equal("main", repo.Git("branch", "--show-current").Trim());
        Assert.Equal(["AGENTS.md", "daoris.json"], repo.Git("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(plan.Files[0].After, File.ReadAllText(Path.Combine(repo.Folder, "daoris.json")));
        Assert.Equal("", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_value_says_where_it_comes_from_and_clearing_it_sets_the_default_back()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var setup = Make();

        var chosen = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["push"] = "yes" }, Rig.Bound);
        var cleared = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["gates"] = null }, Rig.Bound);

        Assert.Equal(new Choice("gates", "checks: node t.ts", Source.Declared), chosen.Choices.Single(c => c.Key == "gates"));
        Assert.Equal(new Choice("line", "main", Source.Default), chosen.Choices.Single(c => c.Key == "line"));
        Assert.Equal(new Choice("push", "yes", Source.Chosen), chosen.Choices.Single(c => c.Key == "push"));
        Assert.Equal(new Choice("gates", "", Source.Default), cleared.Choices.Single(c => c.Key == "gates"));
        Assert.Empty(Declaration.Parse(cleared.Files.Single().After).Gates);
    }
}
