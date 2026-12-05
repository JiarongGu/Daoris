using System.Diagnostics;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>What a door reports into: a fact reported from a line peer's reading loop must not wait on the account's file.</summary>
public class RunCoreTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task A_fact_reported_while_the_account_store_is_held_returns_at_once_and_is_handed_on_recorded_in_its_order_when_the_store_is_free()
    {
        var core = new RunCore(h.Accounts, h.Accounts.Add(TestAgents.Stub, h.Home("a")), h.Clock, _ => Task.FromResult<Used?>(null));
        var hold = new FileStore(h.Dir.Sub("store")).Lock("accounts", TimeSpan.FromSeconds(1));   // the account's record waits for this
        var clock = Stopwatch.StartNew();
        core.Said("one");
        core.Report(new ContextNow(h.Clock.Now, 1, 2), record: true);
        core.Said("two");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"the caller waited {clock.Elapsed} for the account's file");
        hold.Dispose();
        var heard = new List<RunFact>();
        while (heard.Count < 3 && await core.Reader.WaitToReadAsync().AsTask().WaitAsync(Harness.Guard))
            while (core.Reader.TryRead(out var fact)) heard.Add(fact);
        Assert.Equal(["one", "two"], heard.OfType<Said>().Select(s => s.Text));
        Assert.IsType<ContextNow>(heard[1]);
    }
}
