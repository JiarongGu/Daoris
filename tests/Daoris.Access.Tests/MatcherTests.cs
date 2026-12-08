using System.Text.RegularExpressions;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>A work area for tests: a word names the place it says unless it is rooted, climbs with `..`, is a flag or is on `forbidden`, as the copy's own classifier reads a plain path.
/// It counts how often it was asked.</summary>
sealed class Area(params string[] forbidden) : IWorkArea
{
    public int Asked { get; private set; }

    public string? Inside(string word, string? cwd, string? root, bool rootCounts)
    {
        Asked++;
        if (root is null || word.StartsWith('/') || word.Contains("..") || word.StartsWith('-') || forbidden.Any(f => word == f || word.StartsWith(f + "/"))) return null;
        return word == "." ? rootCounts ? "" : null : word;
    }
}

/// <summary>Access alone matches an act's command against a rule's pattern, token by token, purely: the program by its name, any other token as written, `{repo}/glob` a place inside the work area, a last
/// `*` any remaining tokens none of which may match a `!glob`; where a glob overruns its bound the match throws, and the gate applies it only where it is stricter than allow.</summary>
public class MatcherTests
{
    const string Root = "/copy";

    static bool Is(string pattern, string argv, Area? area = null) =>
        Matcher.Matches(pattern, argv.Split(' '), new Resolution(new ActCommand([argv.Split(' ')], Root, Root), area ?? new Area()));

    [Theory]
    [InlineData("npm test *", "npm test -- --watch=false", true)]
    [InlineData("npm test *", "npm test", true)]
    [InlineData("npm test *", "npm testing", false)]
    [InlineData("git push *", "GIT.exe push origin work", true)]
    [InlineData("git push *", "./tools/git push origin work", false)]   // a program given by its path matches only a rule naming that path
    [InlineData("./tools/git push *", "./tools/git push origin", true)]
    [InlineData("rm build/tmp.txt", "rm build/tmp.txt", true)]
    [InlineData("rm build/tmp.txt", "rm -rf build", false)]
    [InlineData("rm build/tmp.txt", "rm build/tmp.txt extra", false)]   // with no last star, every token is named
    [InlineData("ls", "ls -la", false)]
    [InlineData("git status * !--output* !--no-index", "git status", true)]   // after a last star, the tokens none may match
    [InlineData("git diff * !--output* !--no-index", "git diff --stat", true)]
    [InlineData("git diff * !--output* !--no-index", "git diff --output=../out.txt", false)]
    [InlineData("git diff * !--output* !--no-index", "git diff --no-index a.txt /etc/hosts", false)]
    [InlineData("git log * !--output* !--no-index", "git -c alias.p=push p", false)]
    [InlineData("git log !--x *", "git log --x", false)]   // a negation is collected from anywhere in the pattern
    [InlineData("git log !--x", "git log", true)]   // and checked only against the surplus tokens: here none
    [InlineData("*", "ls", false)]   // a bare star matches no argv: it names the delegation, which the rule keeps
    [InlineData("*", "*", false)]
    public void A_rule_matches_argv_token_by_token_a_last_star_any_remaining_tokens_but_the_ones_it_excludes(string pattern, string argv, bool matches) => Assert.Equal(matches, Is(pattern, argv));

    [Theory]
    [InlineData("rm -r {repo}/**", "rm -r build/out", true)]   // a place inside the work area
    [InlineData("rm -r {repo}/**", "rm -r ../other", false)]
    [InlineData("rm -r {repo}/**", "rm -r /etc", false)]
    [InlineData("rm -r {repo}/**", "rm -r .git/hooks", false)]   // what the area refuses (the copy's git, the agents' settings)
    [InlineData("Edit {repo}/src/*.cs", "Edit src/a.cs", true)]
    [InlineData("Edit {repo}/src/*.cs", "Edit src/deeper/a.cs", false)]
    [InlineData("Edit {repo}/**", "Edit .mcp.json", false)]
    [InlineData("cat {repo}/**", "cat", false)]   // a token with no word to name it
    public void A_repo_token_is_a_place_inside_the_work_area_by_the_areas_own_reading_of_the_word(string pattern, string argv, bool matches) =>
        Assert.Equal(matches, Is(pattern, argv, new Area(".git", ".mcp.json")));

    [Fact]
    public void The_copy_root_is_a_place_only_to_a_search_tool_and_the_exception_is_case_sensitive() =>
        Assert.Equal((true, true, false, false), (Is("Grep {repo}/**", "Grep ."), Is("Glob {repo}/**", "Glob ."), Is("rm {repo}/**", "rm ."), Is("grep {repo}/**", "grep .")));

    [Fact]
    public void A_work_area_with_no_root_places_nothing_and_neither_does_a_gate_with_none()
    {
        Assert.False(Matcher.Matches("rm {repo}/**", ["rm", "a"], new Resolution(new ActCommand([["rm", "a"]], null, null), new Area())));
        Assert.False(Matcher.Matches("rm {repo}/**", ["rm", "a"], new Resolution(new ActCommand([["rm", "a"]], Root, Root), null)));
    }

    [Fact]
    public void A_resolution_asks_the_area_once_a_word_in_one_evaluation_and_afresh_in_the_next()
    {
        var area = new Area();
        var command = new ActCommand([["Edit", "a.cs"]], Root, Root);
        var one = new Resolution(command, area);
        Assert.True(Matcher.Matches("Edit {repo}/*.cs", ["Edit", "a.cs"], one) && Matcher.Matches("Edit {repo}/**", ["Edit", "a.cs"], one));
        Assert.Equal(1, area.Asked);
        Assert.True(Matcher.Matches("Edit {repo}/*.cs", ["Edit", "a.cs"], new Resolution(command, area)));
        Assert.Equal(2, area.Asked);
    }

    [Fact]
    public void A_negation_glob_that_overruns_its_bound_throws_for_the_gate_to_judge() =>
        Assert.Throws<RegexMatchTimeoutException>(() => Is("x * !*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b", "x " + new string('a', 60)));

    [Theory]
    [InlineData("npm test -- --watch", "npm test *")]   // a tool of subcommands: its prefix to the subcommand, then `*`
    [InlineData("GIT.exe log -n 3", "git log *")]
    [InlineData("npm run build --prod", "npm run build *")]
    [InlineData("git commit -m ab", "git commit *")]
    [InlineData("git -C . push", "git -C . push")]   // any other command exactly as it was asked
    [InlineData("rm build/tmp.txt", "rm build/tmp.txt")]
    [InlineData("./tools/git push", "./tools/git push")]   // a path in the first word: never a prefix
    [InlineData("Edit build/out.txt", "Edit build/out.txt")]
    [InlineData("rm *", null)]   // a word no pattern can say
    [InlineData("xargs rm -rf", null)]   // one that runs another
    [InlineData("find . -name x -delete", null)]
    [InlineData("npm exec some-tool", null)]
    [InlineData("cd src", null)]   // one that moves the shell's directory
    [InlineData("Set-Location src", null)]
    [InlineData("pushd src", null)]
    [InlineData("rm !x", null)]
    public void The_card_suggests_the_narrow_pattern_Claude_Code_would_for_a_simple_command_or_none(string argv, string? suggested) => Assert.Equal(suggested, Matcher.Suggest(argv.Split(' ')));

    [Fact]
    public void A_word_with_a_space_has_no_pattern() => Assert.Null(Matcher.Suggest(["echo", "a b"]));
}
