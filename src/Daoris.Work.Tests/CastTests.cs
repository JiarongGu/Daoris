using Daoris.Kernel;
using Xunit;

namespace Daoris.Work.Tests;

public class CastTests
{
    [Fact]
    public void Casting_rows_written_at_a_repository_land_beside_the_rows_kept_and_answer_its_roles()
    {
        using var scratch = new Scratch();
        var work = scratch.Work();
        var casts = new Casts(work, new Places(OfRepo: r => $"machine/{r.Value}"));
        Assert.True(work.Seat("reader", "machine/r") is { Own: false, Fresh: true, Holder.Agent: "codex-acp" });   // a fresh home's default covers it
        Assert.Null(work.Seat("builder", "machine/r").Holder);

        work.Cast("machine/r", "builder", "claude-code", "acc-1");
        work.Cast("machine/r", "supervisor", "codex-acp", "any");

        Assert.Equal(new Casted("claude-code", "acc-1", null, null, "restricted"), casts.Of("builder", new RepoId("r")));
        Assert.True(work.Seat("supervisor", "machine/r") is { Own: true, Holder.Account: "any" });
        Assert.True(work.Seat("reader", "machine/r") is { Own: false, Fresh: false, Holder.Agent: "codex-acp" });   // the fresh rows were kept in the file
        work.Cast("machine/r", "builder", null, null);
        Assert.Null(casts.Of("builder", new RepoId("r")));
    }
}
