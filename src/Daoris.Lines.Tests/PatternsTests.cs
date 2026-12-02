using System.Diagnostics;
using System.Text.Json;
using Daoris.Delivery.Tests;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>Every permission ask lowers to argv for the one ruler, as Claude Code and Codex lower before they match, failing closed: a shell's text only in the
/// literal subset its shell's recogniser reads, a harness's own argv as given, a file tool and the place it names, any other tool and its arguments. The card
/// suggests the narrow pattern Claude Code's "don't ask again" would, a part each; a rule matches argv token by token.</summary>
public class PatternsTests
{
    static readonly string Copy = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "copy-under-test"));

    /// <summary>An ask as a harness sends it: a shell's command text, argv written as a JSON array, or a file tool's place.</summary>
    static CommandText Read(string tool, string said, string? copy = null)
    {
        var key = tool is "Bash" or "PowerShell" or "cmd" ? "command" : tool == "WebFetch" ? "url" : "file_path";
        return Patterns.Read(tool, said.StartsWith('[') ? $$"""{"command":{{said}}}""" : JsonSerializer.Serialize(new Dictionary<string, string> { [key] = said }), copy ?? Copy);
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
    [InlineData("shell", "[\"bash\",\"-lc\",\"npm test && npm run lint\"]", "npm|test ; npm|run|lint")]   // a harness's own argv: its shell's script lowered
    [InlineData("shell", "[\"powershell.exe\",\"-NoProfile\",\"-Command\",\"Get-ChildItem src\"]", "Get-ChildItem|src")]
    [InlineData("shell", "[\"git\",\"status\"]", "git|status")]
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
    [InlineData("cmd", "dir", null)]   // cmd is opaque
    [InlineData("shell", "[\"cmd\",\"/c\",\"dir\"]", null)]
    public void A_shells_text_lowers_to_argv_only_in_the_literal_subset_its_recogniser_reads_a_harnesss_own_argv_as_given(string tool, string said, string? argv) =>
        Assert.Equal(argv, Lowered(Read(tool, said)));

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
    [InlineData("Bash", "a && b && c && d && e && f", null)]   // more than five parts
    [InlineData("Bash", "npm test > out.txt", null)]   // one that could not be lowered
    public void The_card_suggests_the_narrow_pattern_Claude_Code_would_a_part_each_or_none(string tool, string said, string? suggested) =>
        Assert.Equal(suggested, Read(tool, said).Suggested is { } all ? string.Join(" ; ", all) : null);

    [Theory]
    [InlineData("npm test *", "Bash", "npm test -- --watch=false", true)]
    [InlineData("npm test *", "Bash", "npm test", true)]
    [InlineData("npm test *", "Bash", "npm testing", false)]
    [InlineData("git push *", "Bash", "GIT.exe push origin work", true)]
    [InlineData("git push *", "Bash", "./tools/git push origin work", false)]   // a program given by its path matches only a rule naming that path
    [InlineData("rm build/tmp.txt", "Bash", "rm build/tmp.txt", true)]
    [InlineData("rm build/tmp.txt", "Bash", "rm -rf build", false)]
    [InlineData("rm -r {repo}/**", "Bash", "rm -r build/out", true)]   // a place inside the line's copy
    [InlineData("rm -r {repo}/**", "Bash", "rm -r ../other", false)]
    [InlineData("rm -r {repo}/**", "Bash", "rm -r .git/hooks", false)]   // the copy's git, the agent's settings and servers are not the work
    [InlineData("rm -r {repo}/**", "Bash", "rm -r build./x", false)]   // a part ending in a dot, which Windows drops
    [InlineData("Edit {repo}/src/*.cs", "Edit", "src/a.cs", true)]
    [InlineData("Edit {repo}/src/*.cs", "Edit", "src/deeper/a.cs", false)]
    [InlineData("Edit {repo}/**", "Edit", ".claude/settings.local.json", false)]
    [InlineData("Edit {repo}/**", "Edit", ".mcp.json", false)]
    [InlineData("Write {repo}/**", "Write", "/outside/a.txt", false)]
    [InlineData("Write {repo}/**", "Write", ".GIT/config", false)]
    [InlineData("Write {repo}/**", "Write", "sub/.git/hooks/x", false)]
    [InlineData("Write {repo}/**", "Write", "\\\\?\\C:\\x.txt", false)]   // a long or device path
    [InlineData("Write {repo}/**", "Write", "\\\\host\\share\\x.txt", false)]   // a network one
    [InlineData("cat {repo}/**", "Bash", "cat /etc/hosts", false)]
    [InlineData("cat {repo}/**", "Bash", "cat a.txt", true)]
    [InlineData("git status * !--output* !--no-index", "Bash", "git status", true)]   // the read-only git the seeds allow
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

    /// <summary>The review's ways past the ruler: each either cannot be lowered or is no rule's, so it reaches the owner.</summary>
    [Theory]
    [InlineData("Bash", @"git status \""; echo PWNED; \""", "git status *")]
    [InlineData("Bash", @"ls \""; rm -rf ~; \""", "ls *")]
    [InlineData("PowerShell", "dir ^\"& echo PWNED ^\"", "dir *")]
    [InlineData("Bash", "cat {x,~/.ssh/id_rsa}", "cat *")]
    [InlineData("Bash", "cat src/{,../../../x}", "cat {repo}/**")]
    [InlineData("Bash", "cat src/{a,..}/../x", "cat {repo}/**")]   // bash reads `src/a/../x src/../../x`; one path read whole stays in the copy
    [InlineData("Bash", "type env:ANTHROPIC_API_KEY", "type {repo}/**")]
    [InlineData("Edit", ".mcp.json::$DATA", "Edit {repo}/**")]
    [InlineData("Edit", ".git::$INDEX_ALLOCATION/config", "Edit {repo}/**")]
    [InlineData("Write", ".claude::$INDEX_ALLOCATION/settings.local.json", "Write {repo}/**")]
    public void A_way_past_the_ruler_reaches_the_owner(string tool, string said, string pattern)
    {
        var asked = Read(tool, said);
        Assert.False(asked.Parts is { Count: > 0 } parts && parts.All(part => asked.Matches(part, pattern)));
    }

    [Fact]
    public void A_place_ignores_case_on_Windows_and_a_link_or_junction_out_of_the_copy_is_no_place_inside_it()
    {
        Assert.Equal(OperatingSystem.IsWindows(), Read("Edit", "SRC/A.cs").Parts is [var upper] && Read("Edit", "SRC/A.cs").Matches(upper, "Edit {repo}/src/*.cs"));
        using var scratch = new Scratch();
        var copy = scratch.Sub("copy");
        var outside = scratch.Sub("outside");
        Directory.CreateDirectory(copy);
        Directory.CreateDirectory(outside);
        var link = Path.Combine(copy, "link");
        if (OperatingSystem.IsWindows())
        {
            var junction = new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/J", link, outside }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var make = Process.Start(junction)!;
            Assert.True(make.WaitForExit(30_000) && make.ExitCode == 0, "the junction could not be made");
        }
        else Directory.CreateSymbolicLink(link, outside);
        try
        {
            bool Inside(string tool, string place) => Read(tool, place, copy) is { Parts: [var part] } asked && asked.Matches(part, tool + " {repo}/**");
            Assert.Equal((false, false, true),   // a copy of its own is still the copy
                (Inside("Write", "link/x.txt"), Inside("Edit", Path.Combine(link, "deeper", "x.txt")), Inside("Write", "plain/x.txt")));
        }
        finally { Directory.Delete(link); }
    }
}
