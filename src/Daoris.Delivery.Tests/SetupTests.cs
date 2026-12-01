using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>The doctrine as a stand-in: its plan names its files (`AGENTS.md` unless the case says), and its apply writes each and names it, then does what
/// the case asks meanwhile (the owner saving a file, a fault), and fails where the case says.</summary>
sealed class FakeDoctrine(string[]? names = null, Action<string>? meanwhile = null, bool fails = false) : IDoctrine
{
    readonly string[] files = names ?? ["AGENTS.md"];

    public Task<DoctrineSaid> PlanAsync(string main, CancellationToken ct) => Task.FromResult(new DoctrineSaid(DoctrineEnd.Done, Named(), ""));

    List<DoctrineFile> Named() => [.. files.Select(f => new DoctrineFile(f, "the block"))];

    public Task<DoctrineSaid> ApplyAsync(string main, CancellationToken ct)
    {
        foreach (var file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(main, file))!);
            File.WriteAllText(Path.Combine(main, file), "the block\n");
        }
        meanwhile?.Invoke(main);
        return Task.FromResult(new DoctrineSaid(fails ? DoctrineEnd.Refused : DoctrineEnd.Done, Named(), fails ? "it broke" : "applied"));
    }
}

public class SetupTests
{
    const string Declared = """{ "paths": { "router": "docs/README.md" }, "gates": [ { "name": "checks", "run": "node t.ts" } ] }""";
    static readonly Dictionary<string, string?> Draft = new() { ["readers"] = "openai, anthropic", ["doctrine"] = "yes" };

    static Setup Make(IDoctrine? doctrine = null) => new(doctrine ?? new FakeDoctrine(), (_, _, _) => throw new InvalidOperationException("nothing pushes here"));

    static Dictionary<string, string> Tree(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}"))
        .ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllText);

    static void Save(string main, string file) => File.WriteAllText(Path.Combine(main, file), "mine\n");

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
        Save(repo.Folder, "mine.txt");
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
        Assert.Equal("t <t@example.invalid>", repo.Git("log", "-1", "--format=%an <%ae>").Trim());   // the repository's own identity
    }

    [Fact]
    public async Task A_file_the_owner_saves_during_apply_is_left_alone_and_named_and_nothing_is_committed()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var head = repo.Git("rev-parse", "HEAD");
        var setup = Make(new FakeDoctrine(meanwhile: main => Save(main, "notes.txt")));
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan, Rig.Bound);

        var commit = steps.Single(s => s.Name == "commit");
        Assert.Equal(StepOutcome.Refused, commit.Outcome);
        Assert.Contains("notes.txt", commit.Why!.Args!["files"]);
        Assert.Equal("mine\n", File.ReadAllText(Path.Combine(repo.Folder, "notes.txt")));
        Assert.Equal("?? notes.txt", repo.Git("status", "--porcelain").Trim());   // the plan's files were put back, and only they
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    [Fact]
    public async Task A_failing_doctrine_puts_back_the_files_the_plan_and_the_doctrine_name_and_leaves_the_rest_named()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var setup = Make(new FakeDoctrine(["AGENTS.md", ".claude/skills/x/SKILL.md"], main => Save(main, "notes.txt"), fails: true));
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan, Rig.Bound);

        var refused = steps.Single(s => s.Name == "doctrine");
        Assert.Equal(StepOutcome.Refused, refused.Outcome);
        Assert.Equal(["notes.txt"], refused.Left);
        Assert.Equal("?? notes.txt", repo.Git("status", "--porcelain").Trim());
        Assert.False(Directory.Exists(Path.Combine(repo.Folder, ".claude")));
    }

    [Fact]
    public async Task A_fault_after_the_check_is_a_refused_step_and_the_plan_files_are_put_back()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var head = repo.Git("rev-parse", "HEAD");
        var setup = Make(new FakeDoctrine(meanwhile: _ => throw new IOException("the disk is full")));
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan, Rig.Bound);

        Assert.Equal(StepOutcome.Refused, steps.Single(s => s.Name == "doctrine").Outcome);
        Assert.Equal("", repo.Git("status", "--porcelain"));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    [Fact]
    public async Task A_malformed_value_is_a_stop_in_words()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);

        var gates = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["gates"] = "checks node t.ts" }, Rig.Bound);
        var line = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["line"] = "" }, Rig.Bound);

        Assert.Equal("delivery.setup.stop.value", Assert.Single(gates.Stops).Key);
        Assert.Equal("delivery.setup.stop.value", Assert.Single(line.Stops).Key);
    }

    [Fact]
    public async Task A_planned_path_the_repository_ignores_stops_the_plan_naming_it_and_its_rule()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, [(".gitignore", ".claude/\n")]);

        var plan = await Make(new FakeDoctrine(["AGENTS.md", ".claude/skills/x/SKILL.md"])).PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var stop = Assert.Single(plan.Stops);
        Assert.Equal("delivery.setup.stop.ignored", stop.Key);
        Assert.Contains(".claude/skills/x/SKILL.md", stop.Args!["files"]);
        Assert.Equal(".claude/", stop.Args["rule"]);
    }

    [Fact]
    public async Task A_repository_with_no_git_identity_stops_a_plan_that_commits()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        repo.Git("config", "user.name", "");

        var plan = await Make().PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        Assert.Equal("delivery.setup.stop.identity", Assert.Single(plan.Stops).Key);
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
