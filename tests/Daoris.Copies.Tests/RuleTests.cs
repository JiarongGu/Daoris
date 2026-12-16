using Xunit;

namespace Daoris.Copies.Tests;

public sealed class RuleTests
{
    [Theory]
    [InlineData("*.g.cs", "src/a/b.g.cs", true)]
    [InlineData("obj/", "src/obj/a", true)]
    [InlineData("src/*", "src/sub/a", false)]
    [InlineData("src/**/v?.ts", "src/v1.ts", true)]
    [InlineData("src/**/v?.ts", "src/sub/gen/v2.ts", true)]
    [InlineData("/root", "folder/root", false)]
    [InlineData("*.g.cs", "folder.g.cs/handwritten", false)]
    public void Generated_paths_respect_segments_and_the_root(string glob, string path, bool matches) =>
        Assert.Equal(matches, new MergeRules([glob], []).IsGenerated(path));

    [Fact]
    public void Records_merge_independent_edits_and_deletions_without_resurrecting_an_archived_row()
    {
        const string header = "Board\n\n| Layer | Unit | State |\n|---|---|---|\n";
        const string a = "| 5 | a | open |\n", b = "| 5 | b | open |\n", c = "| 5 | c | new |\n";
        var line = header + b + "Tail\n";
        var before = header + a + b + "Tail\n";
        var done = b.Replace("open", "done");
        Assert.Equal(header + done + c + "Tail\n", MergeRules.Rows("Unit", before, line, header + a + done + c + "Tail\n"));
        foreach (var bad in new[] { a + a, a.Replace("open", "done"), a + b + b, b + "| 5 | | unnamed |\n" })
            Assert.Null(MergeRules.Rows("Unit", before, line, header + bad + "Tail\n"));
        Assert.Null(MergeRules.Rows("Unit", before, header + done, header + b.Replace("open", "other")));
    }

    [Theory]
    [InlineData(@"|a\|b|x|first|", @"|c\|b|y|second|")]
    [InlineData("||x|same|", "||y|same|")]
    public void Only_real_separators_count_before_the_id(string x, string y)
    {
        const string header = "|Label|Id|Note|\n|---|---|---|\n";
        Assert.Equal(header + x + "\n" + y + "\n", MergeRules.Rows("Id", header, header + x + "\n", header + y + "\n"));
    }

    [Theory]
    [InlineData("|too|many|fields|here|")]
    [InlineData("|too|few|")]
    [InlineData("|||missing id|")]
    [InlineData(@"|x\|one|same|a|" + "\n" + @"|y\|two|same|b|")]
    public void Ambiguity_in_any_input_is_a_conflict(string rows)
    {
        const string header = "|Label|Id|Note|\n|---|---|---|\n";
        var bad = header + rows + "\n";
        Assert.Null(MergeRules.Rows("Id", header, header, bad));
        Assert.Null(MergeRules.Rows("Id", header, bad, header));
        Assert.Null(MergeRules.Rows("Id", bad, header, header));
    }
}
