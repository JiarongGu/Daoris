using System.Diagnostics;
using System.Text.Json;
using Daoris.Delivery.Tests;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>Every permission ask lowers to argv for the one ruler, as Claude Code and Codex lower before they match, failing closed: a shell tool's text only in
/// the literal subset its shell's recogniser reads, its own argv only as exactly a shell and its script, a file tool and the place it names, any other tool and
/// its arguments, each placed from the working directory the ask carries. The card suggests the narrow pattern Claude Code's "don't ask again" would, a part
/// each; a rule matches argv token by token.</summary>
public class PatternsTests
{
    static readonly string Copy = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "copy-under-test"));
    static readonly HashSet<string> Shells = ["Bash", "PowerShell", "exec_command"], Placed = [.. Shells, "Read", "Edit", "Write", "Grep", "Glob"];

    /// <summary>An ask as a harness sends it, run from the copy unless another working directory (or none, as Claude's) is said: a shell's command text, argv
    /// written as a JSON array, a file tool's place, or the arguments whole as a JSON object.</summary>
    static CommandText Read(string tool, string said, string? cwd = ".", string? copy = null)
    {
        var arguments = said.StartsWith('{') ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(said)! : new Dictionary<string, JsonElement>
        {
            [Shells.Contains(tool) || said.StartsWith('[') ? "command" : tool == "WebFetch" ? "url" : "file_path"] =
                said.StartsWith('[') ? JsonDocument.Parse(said).RootElement.Clone() : JsonSerializer.SerializeToElement(said),
        };
        var from = cwd is null ? null : Path.GetFullPath(cwd, copy ?? Copy);
        if (from is not null && tool == "exec_command") arguments["cwd"] = JsonSerializer.SerializeToElement(from);   // only Codex's shell tool says where it runs
        else if (from is not null && !Shells.Contains(tool))   // Claude's file tools say none and send their place whole
            foreach (var name in new[] { "file_path", "path" })
                if (arguments.TryGetValue(name, out var place) && place.ValueKind == JsonValueKind.String) arguments[name] = JsonSerializer.SerializeToElement(Path.GetFullPath(place.GetString()!, from));
        return Patterns.Read(tool, JsonSerializer.Serialize(arguments), copy ?? Copy);
    }

    static string? Lowered(CommandText asked) => asked.Parts is { } parts ? string.Join(" ; ", parts.Select(p => string.Join("|", p))) : null;

    [Theory]
    [InlineData("Bash", "npm test -- --watch", "npm|test|--|--watch")]
    [InlineData("Bash", "git add -A && git commit -m 'a b'", "git|add|-A ; git|commit|-m|a b")]   // quotes decoded, parts split at && || ; |
    [InlineData("Bash", "echo \"hi there\" | grep hi || ls; pwd", "echo|hi there ; grep|hi ; ls ; pwd")]
    [InlineData("Bash", "ls 'a$b'", "ls|a$b")]
    [InlineData("Bash", "FOO=1 npm test", "FOO=1|npm|test")]   // lowered, so no rule naming npm matches it
    [InlineData("PowerShell", "Get-ChildItem -Path src", "Get-ChildItem|-Path|src")]
    [InlineData("PowerShell", "Write-Output 'it''s' && dir C:\\src", "Write-Output|it's ; dir|C:\\src")]
    [InlineData("exec_command", "[\"bash\",\"-c\",\"npm test && npm run lint\"]", "npm|test ; npm|run|lint")]   // a shell tool's own argv: exactly a shell and its script
    [InlineData("exec_command", "[\"bash\",\"-lc\",\"npm test && rm -rf /\"]", "npm|test ; rm|-rf|/")]   // a login shell reads its script as -c does
    [InlineData("exec_command", "[\"zsh\",\"-c\",\"npm test && rm -rf /\"]", "npm|test ; rm|-rf|/")]
    [InlineData("exec_command", "[\"zsh\",\"-lc\",\"ls\"]", "ls")]
    [InlineData("exec_command", "[\"powershell.exe\",\"-NoProfile\",\"-Command\",\"Get-ChildItem src\"]", "Get-ChildItem|src")]
    [InlineData("Grep", "src", "Grep|src")]   // a file tool and its place
    [InlineData("WebFetch", "https://example.invalid/x", "WebFetch|https://example.invalid/x")]   // any other tool and its arguments
    [InlineData("Bash", "ls \"a$b\"", null)]   // nothing outside the literal subset lowers
    [InlineData("Bash", "=cmd x", null)]
    [InlineData("Bash", "npm test &", null)]
    [InlineData("Bash", "npm test > out.txt", null)]
    [InlineData("Bash", "npm test $(rm -rf ~)", null)]
    [InlineData("Bash", "ls &&", null)]
    [InlineData("Bash", "npm test\rRemove-Item -Recurse -Force ~", null)]
    [InlineData("Bash", "ls 'x’; Remove-Item -Recurse -Force ~; ’y'", null)]
    [InlineData("PowerShell", "Get-ChildItem -Path:src", null)]
    [InlineData("PowerShell", "Remove-Item $env:TEMP", null)]
    [InlineData("PowerShell", "Get-Content a, b", null)]
    [InlineData("PowerShell", "git commit -m ''", null)]   // an empty word, which Windows PowerShell drops
    [InlineData("exec_command", "[\"git\",\"status\"]", null)]   // any other argv is opaque, cmd's among them
    [InlineData("exec_command", "[\"cmd\",\"/c\",\"dir\"]", null)]
    [InlineData("exec_command", "[\"bash\",\"-x\",\"ls\"]", null)]   // a shell with any other flag is opaque
    [InlineData("", "{\"command\":\"ls\"}", null)]   // a tool with no name
    public void A_shells_text_lowers_to_argv_only_in_the_literal_subset_its_recogniser_reads_its_own_argv_only_as_exactly_a_shell_and_its_script(string tool, string said, string? argv) =>
        Assert.Equal(argv, Lowered(Read(tool, said, null)));

    [Fact]
    public void Codexs_command_text_lowers_by_the_machines_shell_PowerShell_on_Windows() =>
        Assert.Equal(OperatingSystem.IsWindows() ? "Write-Output|it's" : "Write-Output|its", Lowered(Read("exec_command", "Write-Output 'it''s'")));

    [Theory]
    [InlineData("Bash", "npm test -- --watch", "npm test *")]   // a tool of subcommands: its prefix to the subcommand, then `*`
    [InlineData("Bash", "GIT.exe log -n 3", "git log *")]
    [InlineData("Bash", "npm run build --prod", "npm run build *")]
    [InlineData("Bash", "git commit -m 'a b'", "git commit *")]
    [InlineData("Bash", "git -C . push", "git -C . push")]   // any other command exactly as it was asked
    [InlineData("Bash", "rm build/tmp.txt", "rm build/tmp.txt")]
    [InlineData("Bash", "./tools/git push", "./tools/git push")]   // a path in the first word: never a prefix
    [InlineData("Bash", "npm test && npm run lint", "npm test * ; npm run lint *")]   // a rule a part
    [InlineData("Edit", "build/out.txt", "Edit build/out.txt")]
    [InlineData("Bash", "echo 'a b'", null)]   // a word no pattern can say
    [InlineData("Bash", "rm '*'", null)]
    [InlineData("Bash", "xargs rm -rf", null)]   // one that runs another
    [InlineData("Bash", "find . -name x -delete", null)]
    [InlineData("Bash", "npm exec some-tool", null)]
    [InlineData("Bash", "cd src", null)]   // one that moves the shell's directory
    [InlineData("PowerShell", "Set-Location src", null)]
    [InlineData("Bash", "pushd src && popd", null)]
    [InlineData("Bash", "a && b && c && d && e && f", null)]   // more than five parts
    [InlineData("Bash", "npm test > out.txt", null)]   // one that could not be lowered
    public void The_card_suggests_the_narrow_pattern_Claude_Code_would_a_part_each_or_none(string tool, string said, string? suggested) =>
        Assert.Equal(suggested, Read(tool, said, null).Suggested is { } all ? string.Join(" ; ", all) : null);

    [Theory]
    [InlineData("npm test *", "Bash", "npm test -- --watch=false", true)]
    [InlineData("npm test *", "Bash", "npm test", true)]
    [InlineData("npm test *", "Bash", "npm testing", false)]
    [InlineData("git push *", "Bash", "GIT.exe push origin work", true)]
    [InlineData("git push *", "Bash", "./tools/git push origin work", false)]   // a program given by its path matches only a rule naming that path
    [InlineData("rm build/tmp.txt", "Bash", "rm build/tmp.txt", true)]
    [InlineData("rm build/tmp.txt", "Bash", "rm -rf build", false)]
    [InlineData("rm -r {repo}/**", "exec_command", "rm -r build/out", true)]   // a place inside the line's copy
    [InlineData("rm -r {repo}/**", "exec_command", "rm -r ../other", false)]
    [InlineData("rm -r {repo}/**", "exec_command", "rm -r .git/hooks", false)]   // the copy's git, the agents' settings and servers are not the work
    [InlineData("rm -r {repo}/**", "exec_command", "rm -r build./x", false)]   // a part ending in a dot, which Windows drops
    [InlineData("Edit {repo}/src/*.cs", "Edit", "src/a.cs", true)]
    [InlineData("Edit {repo}/src/*.cs", "Edit", "src/deeper/a.cs", false)]
    [InlineData("Edit {repo}/**", "Edit", ".claude/settings.local.json", false)]
    [InlineData("Edit {repo}/**", "Edit", ".codex/config.toml", false)]
    [InlineData("Edit {repo}/**", "Edit", ".mcp.json", false)]
    [InlineData("Write {repo}/**", "Write", "/outside/a.txt", false)]
    [InlineData("Write {repo}/**", "Write", ".GIT/config", false)]
    [InlineData("Write {repo}/**", "Write", "sub/.git/hooks/x", false)]
    [InlineData("Write {repo}/**", "Write", "\\\\?\\C:\\x.txt", false)]   // a long or device path
    [InlineData("Write {repo}/**", "Write", "\\\\host\\share\\x.txt", false)]   // a network one
    [InlineData("Glob {repo}/**", "Glob", "{\"pattern\":\"**/*.cs\",\"path\":\"src\"}", true)]   // a search's place, its pattern within it
    [InlineData("cat {repo}/**", "Bash", "cat /etc/hosts", false)]
    [InlineData("cat {repo}/**", "exec_command", "cat a.txt", true)]
    [InlineData("git status * !--output* !--no-index", "Bash", "git status", true)]   // after a last star, the tokens none may match
    [InlineData("git diff * !--output* !--no-index", "Bash", "git diff --stat", true)]
    [InlineData("git diff * !--output* !--no-index", "Bash", "git diff --output=../out.txt", false)]
    [InlineData("git diff * !--output* !--no-index", "Bash", "git diff --no-index a.txt /etc/hosts", false)]
    [InlineData("git log * !--output* !--no-index", "Bash", "git -c alias.p=push p", false)]
    public void A_rule_matches_argv_token_by_token_a_last_star_any_remaining_tokens_but_the_ones_it_excludes_and_repo_a_literal_place_inside_the_copy(
        string pattern, string tool, string said, bool matches)
    {
        var asked = Read(tool, said);
        Assert.Equal(matches, asked.Parts is [var part] && asked.Matches(part, pattern));
    }

    /// <summary>The reviews' ways past the ruler: each either cannot be lowered or is no rule's, so it reaches root.</summary>
    [Theory]
    [InlineData("Bash", @"git status \""; echo PWNED; \""", "git status *")]
    [InlineData("Bash", @"ls \""; rm -rf ~; \""", "ls *")]
    [InlineData("PowerShell", "dir ^\"& echo PWNED ^\"", "dir *")]
    [InlineData("Bash", "cat {x,~/.ssh/id_rsa}", "cat *")]
    [InlineData("Bash", "cat src/{,../../../x}", "cat {repo}/**")]
    [InlineData("exec_command", "cat src/{a,..}/../x", "cat {repo}/**")]   // bash reads `src/a/../x src/../../x`; one path read whole stays in the copy
    [InlineData("exec_command", "type env:ANTHROPIC_API_KEY", "type {repo}/**")]
    [InlineData("Edit", ".mcp.json::$DATA", "Edit {repo}/**")]
    [InlineData("Edit", ".git::$INDEX_ALLOCATION/config", "Edit {repo}/**")]
    [InlineData("Write", ".claude::$INDEX_ALLOCATION/settings.local.json", "Write {repo}/**")]
    [InlineData("PowerShell", "git log -1 '--format=tformat:a b\" --output=../x \"HEAD'", "git log *")]   // Windows PowerShell splits a word holding a quote
    [InlineData("PowerShell", "git log -1 \"--format=tformat:c d\"\" --output=../x \"\"HEAD\"", "git log *")]
    [InlineData("mcp__ops__deploy", "{\"command\":[\"ls\"]}", "ls")]   // argv only from a shell tool, and only as exactly a shell and its script
    [InlineData("exec_command", "[\"powershell\",\"-File\",\"evil.ps1\",\"-Command\",\"ls\"]", "ls")]
    [InlineData("exec_command", "[\"bash\",\"-co\",\"pipefail\",\"-c\",\"ls\"]", "ls")]
    [InlineData("exec_command", "[\"./bash\",\"-c\",\"ls\"]", "ls")]
    [InlineData("exec_command", "[\"C:/tmp/pwsh.exe\",\"-Command\",\"ls\"]", "ls")]
    [InlineData("exec_command", "ls 'u?\\*'", "ls {repo}/**")]   // a wildcard the program expands, through a junction
    [InlineData("exec_command", "Get-Content 'u?\\secret.txt'", "Get-Content {repo}/**")]
    [InlineData("exec_command", "cat link/../secret.txt", "cat {repo}/**")]   // `..` taken after a link
    [InlineData("Glob", "{\"pattern\":\"C:/elsewhere/.ssh/*\",\"path\":\"src\"}", "Glob {repo}/**")]   // a search pattern naming a place of its own
    [InlineData("Glob", "{\"pattern\":\"../../x/*\",\"path\":\"src\"}", "Glob {repo}/**")]
    public void A_way_past_the_ruler_reaches_root(string tool, string said, string pattern)
    {
        var asked = Read(tool, said);
        Assert.False(asked.Parts is { Count: > 0 } parts && parts.All(part => asked.Matches(part, pattern)));
    }

    [Fact]
    public void Only_the_shell_tool_codex_runs_has_a_working_directory_and_a_search_of_the_copy_root_itself_is_a_place_inside_the_copy()
    {
        var beyond = JsonSerializer.Serialize(new { command = "ls", cwd = Path.Combine(Copy, "..", "elsewhere") });
        Assert.Equal(("ls", (string?)null), (Lowered(Patterns.Read("Bash", beyond, Copy)), Patterns.Read("Bash", beyond, Copy).Cwd));   // no other tool's `cwd` says where it runs
        Assert.Null(Lowered(Patterns.Read("exec_command", beyond, Copy)));   // Codex's does, and beyond the copy no rule matches
        var root = Read("Grep", JsonSerializer.Serialize(new { path = Copy }));
        Assert.Equal((true, false), (root.Matches(root.Parts![0], "Grep {repo}/**"), root.Matches(root.Parts[0], "Grep {repo}/src/**")));   // the root is inside, and only what a rule names at the root
    }

    [Fact]
    public void The_copy_root_is_no_place_for_a_shell_word_or_a_write_whatever_rule_names_the_copy_so_its_git_and_settings_stay_roots()
    {
        var root = Copy.Replace('\\', '/');
        foreach (var (tool, said, rule) in new[] { ("exec_command", "rm -r .", "rm -r {repo}/**"), ("exec_command", "rm -r ./", "rm -r {repo}/**"), ("exec_command", "git clean -fdx .", "git clean -fdx {repo}/**"),
            ("exec_command", "tar -xf build/a.tar -C .", "tar -xf {repo}/** -C {repo}/**"), ("Bash", $"rm -r {root}", "rm -r {repo}/**"), ("Bash", $"rm -r {root}/", "rm -r {repo}/**"), ("Write", Copy, "Write {repo}/**") })
        {
            var asked = Read(tool, said);
            Assert.False(asked.Parts is [var part] && asked.Matches(part, rule), said);
        }
    }

    [Fact]
    public void An_ask_is_placed_from_the_directory_it_says_one_outside_the_copy_matching_nothing_and_one_saying_none_placing_only_whole_paths()
    {
        var beyond = Read("exec_command", "npm test", Path.Combine(Copy, "..", "elsewhere"));   // run beyond the copy: no rule, even one naming it
        Assert.False(beyond.Parts is [var away] && beyond.Matches(away, "npm test *"));
        Assert.True(Read("exec_command", "rm -r out", Path.Combine(Copy, "build")) is { Parts: [var below] } inside && inside.Matches(below, "rm -r {repo}/build/out"));   // from a folder of it
        var unknown = Read("Bash", "rm -r build/out", cwd: null);   // Claude's shell keeps a `cd` Daoris may never see: a relative place from it is never placed
        var whole = Read("Bash", "rm -r " + Path.Combine(Copy, "build", "out").Replace('\\', '/'), cwd: null);
        Assert.Equal((false, true, true),
            (unknown.Matches(unknown.Parts![0], "rm -r {repo}/**"), unknown.Matches(unknown.Parts[0], "rm -r build/out"), whole.Matches(whole.Parts![0], "rm -r {repo}/**")));
    }

    [Fact]
    public void A_place_ignores_case_on_Windows_and_a_link_or_junction_out_of_the_copy_or_links_nested_past_eight_are_no_place_inside_it()
    {
        Assert.Equal(OperatingSystem.IsWindows(), Read("Edit", "SRC/A.cs").Parts is [var upper] && Read("Edit", "SRC/A.cs").Matches(upper, "Edit {repo}/src/*.cs"));
        using var scratch = new Scratch();
        var copy = scratch.Sub("copy");
        var outside = scratch.Sub("outside");
        Directory.CreateDirectory(copy);
        Directory.CreateDirectory(Path.Combine(outside, string.Join(Path.DirectorySeparatorChar, Enumerable.Repeat("sub", 10))));
        List<string> links = [];
        void Link(string at, string target)
        {
            links.Add(at);
            if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(at, target); return; }
            var junction = new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/J", at, target }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var make = Process.Start(junction)!;
            Assert.True(make.WaitForExit(30_000) && make.ExitCode == 0, "the junction could not be made");
        }
        try
        {
            Link(Path.Combine(copy, "link"), outside);
            Link(Path.Combine(copy, "k10"), outside);   // copy/k1 → copy/k2/sub → … → copy/k10 → outside: followed no deeper than eight, it would read as in the copy
            for (var k = 9; k >= 1; k--) Link(Path.Combine(copy, $"k{k}"), Path.Combine(copy, $"k{k + 1}", "sub"));
            bool Inside(string tool, string place) => Read(tool, place, ".", copy) is { Parts: [var part] } asked && asked.Matches(part, tool + " {repo}/**");
            Assert.Equal((false, false, false, true),   // a copy of its own is still the copy
                (Inside("Write", "link/x.txt"), Inside("Edit", Path.Combine(copy, "link", "deeper", "x.txt")), Inside("Write", "k1/x.txt"), Inside("Write", "plain/x.txt")));
        }
        finally { foreach (var link in links) Directory.Delete(link); }
    }

    [Fact]
    public void The_readable_ask_hides_nothing_a_character_that_hides_or_reorders_text_and_anything_beyond_ascii_in_a_command_reads_as_its_code_and_every_line_stays()
    {
        var command = "rm -rf \u0441rc\u202E/txt.exe\0\u200B" + new string('\n', 200) + "\u001B[2Jecho \u4F60";
        var shown = Patterns.Readable("Bash", JsonSerializer.Serialize(new { command, description = "tidy \u202Eup\r\n" }));

        Assert.Equal("Bash\nrm -rf \\u{0441}rc\\u{202E}/txt.exe\\u{0000}\\u{200B}" + new string('\n', 200) + "\\u{001B}[2Jecho \\u{4F60}\ndescription: tidy \\u{202E}up\\u{000D}\n", shown);
        Assert.Equal(204, shown.Split('\n').Length);   // nothing folded away
        // Codex's own argv: a shell named bare reads as its script, any other as its words
        Assert.Equal("exec_command\ngit status && ls", Patterns.Readable("exec_command", """{"command":["bash","-c","git status && ls"]}"""));
        Assert.Equal("exec_command\nbash -x ls\ncwd: x", Patterns.Readable("exec_command", """{"command":["bash","-x","ls"],"cwd":"x"}"""));
    }
}
