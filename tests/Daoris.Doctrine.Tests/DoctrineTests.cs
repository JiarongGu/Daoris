using System.Diagnostics;
using System.Text;
using Xunit;

namespace Daoris.Doctrine.Tests;

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }
    public static string RepositoryRoot { get; } = FindRoot();

    public Scratch()
    {
        Path = System.IO.Path.Combine(RepositoryRoot, "_fixtures", "doctrine-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    static string FindRoot()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        return root;
    }

    public string At(string relative) => System.IO.Path.Combine(Path, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));

    public void Write(string relative, string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(At(relative))!);
        File.WriteAllText(At(relative), text);
    }

    public string Read(string relative) => File.ReadAllText(At(relative));

    /// <summary>Every file as its bytes and write time: what "changes nothing" means.</summary>
    public Dictionary<string, (string Hash, DateTime Written)> Snapshot() =>
        Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories).Where(f => !f.Contains(".git" + System.IO.Path.DirectorySeparatorChar))
            .ToDictionary(f => f, f => (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))), File.GetLastWriteTimeUtc(f)));

    public async Task Git(params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = Path, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(bound.Token);
            var error = process.StandardError.ReadToEndAsync(bound.Token);
            await Task.WhenAll(output, error, process.WaitForExitAsync(bound.Token));
            Assert.True(process.ExitCode == 0, await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
    }

    public async Task Track()
    {
        await Git("init", "-q");
        await Git("add", "-A");
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public sealed class DoctrineTests
{
    const string Rules = "1. First rule.\n2. Second rule\n   goes on here.\n3. Third rule.\n";

    static Canon CanonIn(Scratch scratch, string folder, params (string Name, string When, string Body)[] entries)
    {
        scratch.Write($"{folder}/rules.md", Rules);
        foreach (var (name, when, body) in entries)
            scratch.Write($"{folder}/entries/{name}.md", $"---\nname: {name}\nwhen: {when}\n---\n{body}\n");
        return Canon.FromFolder(scratch.At(folder));
    }

    static (int Code, string Output) Run(Scratch scratch, Canon canon, params string[] args)
    {
        var output = new StringWriter();
        var code = Cli.Run(args, scratch.Path, canon, output);
        return (code, output.ToString());
    }

    static string Cut(string brief)
    {
        var from = brief.IndexOf("<!-- daoris:begin -->", StringComparison.Ordinal) + "<!-- daoris:begin -->".Length;
        var to = brief.IndexOf("<!-- daoris:end -->", StringComparison.Ordinal);
        return brief[..from] + "\n" + brief[to..];
    }

    [Fact]
    public void Apply_into_a_bare_repository_writes_the_block_the_entries_and_the_lock_and_a_second_apply_changes_nothing()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon", ("alpha", "you split a task", "Do the alpha steps."));

        var first = Run(scratch, canon, "apply");

        Assert.Equal(0, first.Code);
        var brief = scratch.Read("AGENTS.md");
        Assert.Contains("<!-- daoris:begin -->", brief);
        Assert.Contains("<!-- daoris:end -->", brief);
        Assert.Contains("First rule.", brief);
        Assert.Contains("you split a task", brief);
        var skill = scratch.Read(".claude/skills/alpha/SKILL.md");
        Assert.Contains("name: alpha", skill);
        Assert.Contains("description: you split a task", skill);
        Assert.Contains("Do the alpha steps.", skill);
        Assert.Contains(canon.Version, scratch.Read("daoris.lock"));

        var before = scratch.Snapshot();
        Assert.Equal(0, Run(scratch, canon, "apply").Code);
        Assert.Equal(before, scratch.Snapshot());
        Assert.Equal(0, Run(scratch, canon, "check", "managed").Code);
    }

    [Fact]
    public void A_canon_with_no_rules_applies_to_a_block_with_no_rules_heading_that_opens_with_where_things_are()
    {
        using var scratch = new Scratch();
        scratch.Write("canon/rules.md", "");
        scratch.Write("canon/entries/alpha.md", "---\nname: alpha\nwhen: you split a task\n---\nSteps.\n");
        var canon = Canon.FromFolder(scratch.At("canon"));
        scratch.Write("daoris.json", """{ "paths": { "router": "docs/README.md" } }""");

        Assert.Equal(0, Run(scratch, canon, "apply").Code);

        var brief = scratch.Read("AGENTS.md");
        Assert.DoesNotContain("## Rules", brief);
        var block = brief[(brief.IndexOf("<!-- daoris:begin -->", StringComparison.Ordinal) + "<!-- daoris:begin -->".Length)..];
        var heading = block.Split('\n').First(l => l.StartsWith("## ", StringComparison.Ordinal));
        Assert.Equal("## Where things are", heading);
        Assert.Contains("- When you split a task: `.claude/skills/alpha/SKILL.md`", brief);
        Assert.Equal(0, Run(scratch, canon, "check", "managed").Code);
    }

    [Fact]
    public void Apply_with_plan_names_each_file_and_the_digest_of_what_apply_then_writes_and_writes_nothing()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon", ("alpha", "you split a task", "Steps."));
        var before = scratch.Snapshot();

        var planned = Run(scratch, canon, "apply", "--plan");

        Assert.Equal(0, planned.Code);
        Assert.Equal(before, scratch.Snapshot());
        var lines = planned.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(["AGENTS.md", ".claude/skills/alpha/SKILL.md", "daoris.lock"], lines.Select(l => l.Split(' ', 3)[2]));
        var applied = Run(scratch, canon, "apply");
        Assert.Equal(0, applied.Code);
        Assert.All(lines, line => Assert.Contains(line, applied.Output));   // apply names what it wrote as the plan did
        Assert.All(lines, line => Assert.Equal(line.Split(' ', 3)[1],
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(scratch.At(line.Split(' ', 3)[2]))))));
        Assert.Equal("", Run(scratch, canon, "apply", "--plan").Output);   // nothing is left to write
    }

    [Fact]
    public void Text_outside_the_markers_survives_byte_for_byte_and_a_dropped_rule_is_absent()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon", ("alpha", "you split a task", "Steps."));
        var head = "# Mine\r\n\r\n\ttabbed  text with trailing spaces   \r\n";
        var tail = "\n\n## After\r\nlast line without a newline";
        File.WriteAllBytes(scratch.At("AGENTS.md"), Encoding.UTF8.GetBytes(head));
        Assert.Equal(0, Run(scratch, canon, "apply").Code);   // the first run creates the markers after the authored text
        var applied = scratch.Read("AGENTS.md");
        Assert.StartsWith(head, applied);
        File.WriteAllBytes(scratch.At("AGENTS.md"), Encoding.UTF8.GetBytes(applied + tail));
        scratch.Write("daoris.json", """{ "drop": [2] }""");

        Assert.Equal(0, Run(scratch, canon, "apply").Code);

        var text = Encoding.UTF8.GetString(File.ReadAllBytes(scratch.At("AGENTS.md")));
        Assert.StartsWith(head + "\n<!-- daoris:begin -->", text);
        Assert.EndsWith("<!-- daoris:end -->\n" + tail, text);
        Assert.Contains("First rule.", text);
        Assert.Contains("Third rule.", text);
        Assert.DoesNotContain("Second rule", text);
        Assert.DoesNotContain("goes on here", text);
    }

    [Fact]
    public void An_edited_block_or_entry_stops_apply_before_any_write_and_names_it_and_after_the_edit_moves_out_apply_restores_it()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon", ("alpha", "you split a task", "Steps."));
        Run(scratch, canon, "apply");
        var original = scratch.Read("AGENTS.md");
        scratch.Write("AGENTS.md", original.Replace("First rule.", "First rule, as I like it."));
        scratch.Write(".claude/skills/alpha/SKILL.md", scratch.Read(".claude/skills/alpha/SKILL.md") + "my addition\n");
        var newer = CanonIn(scratch, "canon2", ("alpha", "you split a task", "Steps, revised."), ("beta", "you review", "More."));
        var before = scratch.Snapshot();

        var stopped = Run(scratch, newer, "apply");

        Assert.Equal(1, stopped.Code);
        Assert.Contains("AGENTS.md", stopped.Output);
        Assert.Contains(".claude/skills/alpha/SKILL.md", stopped.Output);
        Assert.Contains("delete the managed part", stopped.Output);
        Assert.Equal(before, scratch.Snapshot());   // nothing written, not even the new entry
        Assert.Equal(1, Run(scratch, newer, "check", "managed").Code);

        File.Delete(scratch.At(".claude/skills/alpha/SKILL.md"));
        scratch.Write("AGENTS.md", Cut(original));   // the edit moved out: the managed part is deleted
        Assert.Equal(0, Run(scratch, newer, "apply").Code);

        Assert.Contains("First rule.", scratch.Read("AGENTS.md"));
        Assert.Contains("Steps, revised.", scratch.Read(".claude/skills/alpha/SKILL.md"));
        Assert.True(File.Exists(scratch.At(".claude/skills/beta/SKILL.md")));
        Assert.Equal(0, Run(scratch, newer, "check", "managed").Code);
    }

    [Fact]
    public void A_canon_update_retires_an_entry_that_still_matches_the_lock_and_keeps_one_that_was_edited_saying_so()
    {
        using var scratch = new Scratch();
        var old = CanonIn(scratch, "canon", ("alpha", "a", "A."), ("beta", "b", "B."));
        Run(scratch, old, "apply");
        scratch.Write(".claude/skills/beta/SKILL.md", scratch.Read(".claude/skills/beta/SKILL.md") + "mine\n");
        var next = CanonIn(scratch, "canon2", ("gamma", "c", "C."));

        var result = Run(scratch, next, "apply");

        Assert.Equal(0, result.Code);
        Assert.False(File.Exists(scratch.At(".claude/skills/alpha/SKILL.md")));
        Assert.True(File.Exists(scratch.At(".claude/skills/gamma/SKILL.md")));
        Assert.Contains("mine", scratch.Read(".claude/skills/beta/SKILL.md"));
        Assert.Contains("beta", result.Output);
        Assert.Contains("kept", result.Output);
        Assert.DoesNotContain("beta", scratch.Read("daoris.lock"));
    }

    const string OldDeclaration = """
        { // a comment goes with the rewrite
          "paths": { "router": "docs/README.md" },
          "gates": [ { "name": "checks", "run": "node t.ts", "minutes": 15 } ],
          "copies": { "carry": ["local/x.txt"] },
          "delivery": { "line": "release", "readers": { "families": ["openai"], "minutes": 20 } } }
        """;

    [Fact]
    public void Apply_rewrites_an_old_declaration_once_into_one_checks_list_keeping_every_other_key_and_plan_names_the_file()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon");
        scratch.Write("daoris.json", OldDeclaration);

        var planned = Run(scratch, canon, "apply", "--plan");
        Assert.Equal(0, planned.Code);
        Assert.Contains("daoris.json", planned.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).First());   // the declaration is the first file named
        Assert.Equal(OldDeclaration, scratch.Read("daoris.json"));   // a plan writes nothing

        Assert.Equal(0, Run(scratch, canon, "apply").Code);
        var after = System.Text.Json.Nodes.JsonNode.Parse(scratch.Read("daoris.json"))!;
        Assert.Null(after["gates"]);
        Assert.Null(after["delivery"]!["readers"]);
        var checks = after["checks"]!.AsArray();
        Assert.Equal(["checks", "reader"], checks.Select(c => (string?)c!["name"]));
        Assert.Equal(("node t.ts", 15, "reader", 20), ((string?)checks[0]!["run"], (int?)checks[0]!["minutes"] ?? 0, (string?)checks[1]!["role"], (int?)checks[1]!["minutes"] ?? 0));
        Assert.Equal(("docs/README.md", "release", "local/x.txt"), ((string?)after["paths"]!["router"], (string?)after["delivery"]!["line"], (string?)after["copies"]!["carry"]![0]));   // every other key stays

        var before = scratch.Snapshot();
        Assert.Equal(0, Run(scratch, canon, "apply").Code);   // once: the next apply finds the new form
        Assert.Equal(before, scratch.Snapshot());
    }

    [Fact]
    public void A_declaration_holding_both_the_old_and_the_new_key_stops_apply_before_any_write_and_says_so()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon");
        const string both = """{ "gates": [ { "name": "a", "run": "x" } ], "checks": [ { "name": "b", "run": "y" } ] }""";
        scratch.Write("daoris.json", both);
        var before = scratch.Snapshot();

        var stopped = Run(scratch, canon, "apply");

        Assert.Equal(1, stopped.Code);
        Assert.Contains("daoris.json holds both gates and checks", stopped.Output);
        Assert.Equal(before, scratch.Snapshot());
    }

    [Theory]
    [InlineData("""{ "gates": [ { "name": "a", "run": "x" } ], "checks": [] }""", "gates and checks")]
    [InlineData("""{ "delivery": { "readers": { "families": ["a"] } }, "checks": [] }""", "delivery.readers and checks")]
    [InlineData("""{ "delivery": { "readers": ["openai"] } }""", "delivery.readers is not an object")]
    [InlineData("""{ "gates": { "name": "a" } }""", "gates is not a list")]
    public void A_declaration_that_cannot_be_rewritten_stops_apply_and_fails_check_managed_saying_what_to_change(string declaration, string said)
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon");
        scratch.Write("daoris.json", declaration);
        var before = scratch.Snapshot();

        var applied = Run(scratch, canon, "apply");
        var managed = Run(scratch, canon, "check", "managed");

        Assert.Equal(1, applied.Code);
        Assert.Contains(said, applied.Output);
        Assert.NotEqual(0, managed.Code);
        Assert.Contains(said, managed.Output);
        Assert.Equal(before, scratch.Snapshot());
    }

    [Fact]
    public async Task Check_names_fails_on_a_planted_machine_path_and_on_a_listed_term_passes_clean_and_fails_without_the_list()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon");
        scratch.Write("daoris.json", """{ "names": { "list": "local/names.txt" } }""");
        scratch.Write("notes.md", "clean text\n");
        scratch.Write("local/names.txt", "# private terms\nacme-corp\n");
        scratch.Write(".gitignore", "local/\n");
        await scratch.Track();

        Assert.Equal(0, Run(scratch, canon, "check", "names").Code);

        scratch.Write("path.md", "see " + "C:" + "\\Users\\" + "someone" + "\\work for it\n");
        await scratch.Git("add", "-A");
        var machine = Run(scratch, canon, "check", "names");
        Assert.Equal(1, machine.Code);
        Assert.Contains("path.md", machine.Output);
        Assert.DoesNotContain("someone", machine.Output);   // the report finds the leak without spreading it

        File.Delete(scratch.At("path.md"));
        scratch.Write("term.md", "we work for Acme-Corp now\n");
        await scratch.Git("add", "-A");
        var term = Run(scratch, canon, "check", "names");
        Assert.Equal(1, term.Code);
        Assert.Contains("term.md", term.Output);

        File.Delete(scratch.At("term.md"));
        File.Delete(scratch.At("local/names.txt"));
        await scratch.Git("add", "-A");
        var missing = Run(scratch, canon, "check", "names");
        Assert.Equal(1, missing.Code);
        Assert.Contains("local/names.txt", missing.Output);
    }

    [Fact]
    public async Task Check_links_fails_on_a_link_to_a_missing_file_and_check_budget_fails_over_the_ceiling()
    {
        using var scratch = new Scratch();
        var canon = CanonIn(scratch, "canon");
        scratch.Write("daoris.json", """{ "brief": { "path": "AGENTS.md", "words": 8 } }""");
        scratch.Write("AGENTS.md", "one two three four five six seven\n");
        scratch.Write("docs/a.md", "[here](b.md) and [there](https://example.org/x) and `[code](nowhere.md)`\n");
        scratch.Write("docs/b.md", "text\n");
        await scratch.Track();

        Assert.Equal(0, Run(scratch, canon, "check", "links").Code);
        Assert.Equal(0, Run(scratch, canon, "check", "budget").Code);

        scratch.Write("docs/a.md", "[gone](missing.md)\n");
        scratch.Write("AGENTS.md", "one two three four five six seven eight nine\n");
        await scratch.Git("add", "-A");
        var links = Run(scratch, canon, "check", "links");
        var budget = Run(scratch, canon, "check", "budget");

        Assert.Equal(1, links.Code);
        Assert.Contains("docs/a.md", links.Output);
        Assert.Contains("missing.md", links.Output);
        Assert.Equal(1, budget.Code);
        Assert.Contains("9", budget.Output);
    }

    [Theory]
    [InlineData("engine")]
    [InlineData("game")]
    public async Task An_example_adopts_through_the_same_command_with_the_bundled_canon(string example)
    {
        using var scratch = new Scratch();
        var from = Path.Combine(Scratch.RepositoryRoot, "examples", example);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var to = scratch.At(Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        await scratch.Track();
        var canon = Canon.Embedded();

        var applied = Run(scratch, canon, "apply");
        await scratch.Git("add", "-A");

        Assert.Equal(0, applied.Code);
        Assert.Contains("<!-- daoris:begin -->", scratch.Read("AGENTS.md"));
        foreach (var check in new[] { "managed", "links", "budget" })
        {
            var result = Run(scratch, canon, "check", check);
            Assert.True(result.Code == 0, check + ": " + result.Output);
        }
    }
}
