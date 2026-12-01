using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class CastTests
{
    [Fact]
    public void Casting_rows_written_at_a_repository_land_beside_the_rows_kept_and_answer_its_roles()
    {
        using var scratch = new Scratch();
        var casts = new Casts(scratch.Work(), new Places(OfRepo: r => $"machine/{r.Value}"));
        var repo = new RepoId("r");
        Assert.True(casts.Seat("reader", repo) is { Own: null, Fresh: true, Wider.Holder.Agent: "codex-acp" });   // a fresh home's default covers it
        Assert.Null(casts.Seat("builder", repo).Holder);

        Assert.True(casts.Write(repo, [("builder", new Casted("claude-code", "acc-1", null, null)), ("supervisor", new Casted("codex-acp", "any", "m", null))]));

        Assert.Equal(new Casted("claude-code", "acc-1", null, null), casts.Of("builder", repo));
        Assert.True(casts.Seat("supervisor", repo) is { Own.Holder: { Account: "any", Model: "m" } });
        Assert.True(casts.Seat("reader", repo) is { Own: null, Fresh: false, Wider.Holder.Model: "gpt-6.2-sol" });   // the fresh rows were kept in the file
        Assert.True(casts.Write(repo, [("builder", null)]));
        Assert.Null(casts.Of("builder", repo));
        Assert.True(casts.Write(repo, [("panel", new Casted("claude-code", "any", null, null))]) && casts.Write(repo, [("panel", new Casted("codex-acp", "any", null, null))]));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(File.ReadAllText(Path.Combine(scratch.Path, "casting.json")), "\"panel\""));   // a panel is a row an agent: casting one keeps the other
        File.WriteAllText(Path.Combine(scratch.Path, "casting.json"), "{ not json");
        Assert.False(casts.Write(repo, [("builder", new Casted("claude-code", "any", null, null))]));   // a cast that cannot be read is left for its owner to mend
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(scratch.Path, "casting.json")));
    }
}
