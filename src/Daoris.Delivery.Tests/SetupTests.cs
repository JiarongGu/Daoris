using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>The doctrine as a stand-in: its plan names its files (`AGENTS.md` unless the case says), and its apply writes each and names it, then does what
/// the case asks meanwhile (root saving a file, a fault), and fails where the case says.</summary>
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

/// <summary>The machine's cast as a stand-in: the repository's own rows at `machine/r`, a wider row per role at `machine`, and each write it took.</summary>
sealed class FakeCast : ISeats
{
    public readonly Dictionary<string, Seat> Own = [], Wider = [];
    public readonly List<Seat> Put = [];
    public readonly List<string> Removed = [];

    public string PlaceOf(RepoId repo) => $"machine/{repo.Value}";

    public int Writes;

    public SeatTable Read() => new([.. Own.Values, .. Wider.Values]);

    public bool Write(RepoId repo, IReadOnlyList<Seat> put, IReadOnlyList<string> removed)
    {
        Writes++;
        Put.AddRange(put);
        Removed.AddRange(removed);
        return true;
    }
}

public class SetupTests
{
    const string Declared = """{ "paths": { "router": "docs/README.md" }, "checks": [ { "name": "checks", "run": "node t.ts" } ] }""";
    static readonly Dictionary<string, string?> Draft = new() { ["reader"] = "yes", ["doctrine"] = "yes" };

    static Setup Make(IDoctrine? doctrine = null, FakeCast? cast = null) => new(doctrine ?? new FakeDoctrine(), (_, _, _) => throw new InvalidOperationException("nothing pushes here"), cast ?? new FakeCast());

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
        Assert.Equal([new Check("checks", "node t.ts", null, null), new Check("reader", null, "reader", null)], Declaration.Parse(plan.Files[0].After).Checks);   // the reading is a check beside the commands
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
        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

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

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

        // The check, the declaration, the doctrine and the commit are done; the push was not chosen, and no casting row changes.
        Assert.Equal([StepOutcome.Done, StepOutcome.Done, StepOutcome.Done, StepOutcome.Done, StepOutcome.Skipped, StepOutcome.Skipped], steps.Select(s => s.Outcome));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD~1").Trim());
        Assert.Equal("main", repo.Git("branch", "--show-current").Trim());
        Assert.Equal(["AGENTS.md", "daoris.json"], repo.Git("diff", "--name-only", "HEAD~1", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(plan.Files[0].After, File.ReadAllText(Path.Combine(repo.Folder, "daoris.json")));
        Assert.Equal("", repo.Git("status", "--porcelain"));
        Assert.Equal(("t <t@example.invalid>", "t"), (repo.Git("log", "-1", "--format=%an <%ae>").Trim(), plan.Author));   // the repository's own identity, which the plan says it commits as
    }

    [Fact]
    public async Task A_plan_that_moved_since_it_was_shown_refuses_and_writes_nothing()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var cast = new FakeCast();
        var setup = Make(cast: cast);
        var shown = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);
        var tree = Tree(repo.Folder);

        // Root's choice moved under the shown plan, then the line did.
        var chose = await setup.ApplyAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(Draft) { ["push"] = "yes", ["cast/builder"] = "claude-code/any" }, shown.Digest, Rig.Bound);
        var head = repo.Commit("b.txt", "two\n", "a commit lands");
        var landed = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, shown.Digest, Rig.Bound);

        Assert.All([chose, landed], steps => Assert.Equal("delivery.setup.moved", steps[0].Why!.Key));
        Assert.All([chose, landed], steps => Assert.All(steps.Skip(1), s => Assert.Equal(StepOutcome.Skipped, s.Outcome)));
        Assert.Equal(tree, Tree(repo.Folder).Where(f => f.Key != "b.txt").ToDictionary());
        Assert.Equal(head, repo.Git("rev-parse", "HEAD").Trim());
        Assert.Equal(0, cast.Writes);   // nothing written, removals included
    }

    [Fact]
    public async Task A_plan_of_casting_rows_alone_passes_a_checkout_with_uncommitted_work_and_commits_nothing()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        Save(repo.Folder, "mine.txt");
        var head = repo.Git("rev-parse", "HEAD");
        var cast = new FakeCast();
        var setup = Make(cast: cast);
        var draft = new Dictionary<string, string?> { ["cast/builder"] = "claude-code/acc-1" };
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, draft, plan.Digest, Rig.Bound);

        Assert.True(plan.Ready);
        Assert.Empty(plan.Files);
        Assert.Equal(StepOutcome.Done, steps.Single(s => s.Name == "casting").Outcome);
        Assert.Equal([new Seat("builder", "machine/r", "claude-code", "acc-1")], cast.Put);
        Assert.Equal("mine\n", File.ReadAllText(Path.Combine(repo.Folder, "mine.txt")));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    [Fact]
    public async Task A_roles_mode_is_picked_in_set_up_and_written_to_its_casting_row_and_a_mode_no_harness_has_stops_it()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var cast = new FakeCast();
        cast.Own["builder"] = new("builder", "machine/r", "claude-code", "acc-1", "m", null);
        var setup = Make(cast: cast);
        var shown = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(), Rig.Bound);
        Assert.Equal(["mode/builder"], shown.Choices.Where(c => c.Key.StartsWith("mode/", StringComparison.Ordinal) && c.Value == "own").Select(c => c.Key));   // only a role somebody holds

        var draft = new Dictionary<string, string?> { ["mode/builder"] = "full" };
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);
        await setup.ApplyAsync(Rig.Id, repo.Folder, draft, plan.Digest, Rig.Bound);

        Assert.Equal([new Seat("builder", "machine/r", "claude-code", "acc-1", "m", null, "full")], cast.Put);
        Assert.NotEmpty((await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["mode/builder"] = "sometimes" }, Rig.Bound)).Stops);

        var asking = new FakeCast();
        asking.Own["builder"] = new("builder", "machine/r", "claude-code", "acc-1", "m", null, "ask");
        var recast = new Dictionary<string, string?> { ["cast/builder"] = "codex-acp/acc-2" };
        var recasting = Make(cast: asking);
        await recasting.ApplyAsync(Rig.Id, repo.Folder, recast, (await recasting.PlanAsync(Rig.Id, repo.Folder, recast, Rig.Bound)).Digest, Rig.Bound);
        Assert.Equal(("codex-acp", "ask"), (asking.Put.Single().Agent, asking.Put.Single().Mode));   // a recast keeps the row's mode, so it never loosens a builder
    }

    [Fact]
    public async Task Casting_writes_only_the_rows_the_plan_shows_and_keeps_the_model_of_an_agent_that_stays()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var cast = new FakeCast();
        cast.Own["builder"] = new("builder", "machine/r", "claude-code", "acc-1", null, null);
        cast.Own["supervisor"] = new("supervisor", "machine/r", "claude-code", "any", null, null);
        cast.Wider["reader"] = new("reader", "machine", "codex-acp", "any", "gpt-6.2-sol", "high");
        var setup = Make(cast: cast);
        // The builder is picked as it is, the reader moves to another account of its agent, and the supervisor's own row is cleared.
        var draft = new Dictionary<string, string?> { ["cast/builder"] = "claude-code/acc-1", ["cast/reader"] = "codex-acp/acc-2", ["cast/supervisor"] = null };
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);

        await setup.ApplyAsync(Rig.Id, repo.Folder, draft, plan.Digest, Rig.Bound);

        Assert.Equal(["reader", "supervisor"], plan.Casts.Select(c => c.Role));
        Assert.Equal([new Seat("reader", "machine/r", "codex-acp", "acc-2", "gpt-6.2-sol", "high")], cast.Put);
        Assert.Equal(["supervisor"], cast.Removed);
        Assert.Equal(new Choice("cast/builder", "claude-code/acc-1", Source.Cast, "machine/r", Clears: true), plan.Choices.Single(c => c.Key == "cast/builder"));
    }

    [Fact]
    public async Task A_file_root_saves_during_apply_is_left_alone_and_named_and_nothing_is_committed()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var head = repo.Git("rev-parse", "HEAD");
        var setup = Make(new FakeDoctrine(meanwhile: main => Save(main, "notes.txt")));
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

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

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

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

        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

        Assert.Equal(StepOutcome.Refused, steps.Single(s => s.Name == "doctrine").Outcome);
        Assert.Equal("", repo.Git("status", "--porcelain"));
        Assert.Equal(head, repo.Git("rev-parse", "HEAD"));
    }

    const string Old = """{ "paths": { "router": "docs/README.md" }, "gates": [ { "name": "checks", "run": "node t.ts", "heavy": true } ], "delivery": { "line": "main", "readers": { "families": ["openai"], "minutes": 20 } } }""";

    [Fact]
    public async Task A_declaration_in_the_old_form_is_planned_as_a_rename_and_apply_writes_it_keeping_every_other_key()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Old, null);
        var setup = Make();

        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(), Rig.Bound);

        Assert.Empty(plan.Stops);
        Assert.True(plan.Ready);
        var after = JsonNode.Parse(Assert.Single(plan.Files).After!)!;
        Assert.Equal([new Check("checks", "node t.ts", null, null), new Check("reader", null, "reader", 20)], Declaration.Parse(after.ToJsonString()).Checks);
        Assert.DoesNotContain("heavy", after.ToJsonString());   // nothing reads it now
        Assert.Null(after["gates"]);
        Assert.Null(after["delivery"]!["readers"]);
        Assert.Equal(("docs/README.md", "main"), (after["paths"]!["router"]!.GetValue<string>(), after["delivery"]!["line"]!.GetValue<string>()));
        var steps = await setup.ApplyAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(), plan.Digest, Rig.Bound);
        Assert.All(steps.Where(s => s.Name is "check" or "declaration" or "commit"), s => Assert.Equal(StepOutcome.Done, s.Outcome));
        Assert.Equal(2, Declaration.At(repo.Folder).Checks.Count);
    }

    [Fact]
    public async Task A_reading_chosen_with_nobody_seated_is_a_warning_in_the_plan_and_none_where_the_role_is_held()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var draft = new Dictionary<string, string?> { ["reader"] = "yes" };
        var held = new FakeCast();
        held.Own["reader"] = new Seat("reader", "machine/r", "codex-acp", "any");

        var vacant = await Make().PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);
        var seated = await Make(cast: held).PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);

        Assert.True(vacant.Ready);
        Assert.Equal("delivery.setup.warn.reader", Assert.Single(vacant.Warns).Key);
        Assert.Empty(seated.Warns);
    }

    [Theory]
    [InlineData("""{ "gates": [ { "name": "a", "run": "x" } ], "checks": [ { "name": "b", "run": "y" } ] }""")]
    [InlineData("""{ "delivery": { "readers": { "families": ["a"] } }, "checks": [] }""")]
    [InlineData("""{ "delivery": { "readers": ["openai"] } }""")]
    [InlineData("""{ "gates": { "name": "a" } }""")]
    public async Task A_declaration_holding_both_forms_or_an_old_key_that_cannot_be_rewritten_stops_the_plan_in_words(string declaration)
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, declaration, null);

        var plan = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(), Rig.Bound);

        Assert.Equal("delivery.setup.stop.unparsed", Assert.Single(plan.Stops).Key);
        Assert.False(plan.Ready);
    }

    [Fact]
    public async Task A_chosen_command_named_like_a_check_the_declaration_holds_is_a_stop_never_a_duplicate()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, """{ "checks": [ { "name": "reader", "role": "reader" } ] }""", null);

        var plan = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["checks"] = "reader: node t.ts" }, Rig.Bound);

        Assert.Equal("delivery.setup.stop.unparsed", Assert.Single(plan.Stops).Key);
    }

    [Fact]
    public async Task A_malformed_value_is_a_stop_in_words()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);

        var gates = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["checks"] = "checks node t.ts" }, Rig.Bound);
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
    public async Task A_repository_with_no_git_identity_of_its_own_is_committed_to_as_daoris_never_by_the_machines_global_one()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        repo.Git("config", "user.name", "");
        var setup = Make();

        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, Draft, Rig.Bound);
        await setup.ApplyAsync(Rig.Id, repo.Folder, Draft, plan.Digest, Rig.Bound);

        Assert.Equal((0, "Daoris", "Daoris <daoris@daoris.invalid>"), (plan.Stops.Count, plan.Author, repo.Git("log", "-1", "--format=%an <%ae>").Trim()));   // said in the plan as an item, never a stop
    }

    [Fact]
    public async Task A_value_says_where_it_comes_from_and_clearing_it_sets_the_default_back()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var setup = Make();

        var chosen = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["push"] = "yes" }, Rig.Bound);
        var cleared = await setup.PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?> { ["checks"] = null }, Rig.Bound);

        Assert.Equal(new Choice("checks", "checks: node t.ts", Source.Declared, Clears: true), chosen.Choices.Single(c => c.Key == "checks"));
        Assert.Equal(new Choice("line", "main", Source.Default), chosen.Choices.Single(c => c.Key == "line"));
        Assert.Equal(new Choice("push", "yes", Source.Chosen, Clears: true), chosen.Choices.Single(c => c.Key == "push"));
        Assert.Equal(new Choice("checks", "", Source.Default), cleared.Choices.Single(c => c.Key == "checks"));
        Assert.Empty(Declaration.Parse(cleared.Files.Single().After).Checks);
    }

    [Fact]
    public async Task A_repository_with_no_declaration_is_planned_one_with_every_choice_at_its_default_and_apply_is_offered()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, null, null);

        var plan = await Make().PlanAsync(Rig.Id, repo.Folder, new Dictionary<string, string?>(), Rig.Bound);

        Assert.True(plan.Ready);
        Assert.Equal(("daoris.json", null, "main"), (plan.Files.Single().Path, plan.Files[0].Before, Declaration.Parse(plan.Files[0].After).Line));
    }

    [Fact]
    public async Task Apply_of_a_later_change_commits_a_message_that_says_what_it_changes()
    {
        using var scratch = new Scratch();
        var repo = Repo.Seeded(scratch, Declared, null);
        var draft = new Dictionary<string, string?> { ["checks"] = "syntax: node --check a.js" };
        var setup = Make();
        var plan = await setup.PlanAsync(Rig.Id, repo.Folder, draft, Rig.Bound);

        await setup.ApplyAsync(Rig.Id, repo.Folder, draft, plan.Digest, Rig.Bound);

        Assert.Equal("chore(daoris): set the syntax check", repo.Git("log", "-1", "--format=%s").Trim());
    }
}
