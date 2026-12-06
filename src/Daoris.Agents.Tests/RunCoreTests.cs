using System.Diagnostics;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>What a door reports into: a fact reported from a line peer's reading loop must not wait on the account's file.</summary>
public class RunCoreTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    RunCore Core() => new(h.Accounts, h.Accounts.Add(TestAgents.Stub, h.Home("a")), h.Clock, _ => Task.FromResult<Used?>(null));

    IDisposable Hold() => new FileStore(h.Dir.Sub("store")).Lock("accounts", TimeSpan.FromSeconds(1));   // the account's record waits for this

    [Fact]
    public async Task A_fact_reported_while_the_account_store_is_held_returns_at_once_and_is_handed_on_at_once_in_its_order()
    {
        var core = Core();
        var hold = Hold();
        var clock = Stopwatch.StartNew();
        core.Said("one");
        core.Report(new ContextNow(h.Clock.Now, 1, 2), record: true);
        core.Said("two");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"the caller waited {clock.Elapsed} for the account's file");
        var heard = new List<RunFact>();
        while (heard.Count < 3 && await core.Reader.WaitToReadAsync().AsTask().WaitAsync(Harness.Guard))   // the store is still held
            while (core.Reader.TryRead(out var fact)) heard.Add(fact);
        hold.Dispose();
        Assert.Equal(["one", "two"], heard.OfType<Said>().Select(s => s.Text));
        Assert.IsType<ContextNow>(heard[1]);
        await core.Drained(Harness.Guard);
    }

    [Fact]
    public async Task A_record_that_fails_any_way_does_not_keep_the_run_from_ending()
    {
        var core = Core();
        File.WriteAllText(Path.Combine(h.Dir.Sub("store"), "accounts.json"), "{ not json");   // a record that throws something other than a lock's timeout
        core.Said("one");
        core.End(EndKind.Done, null);
        await core.Drained(Harness.Guard);
        var heard = new List<RunFact>();
        await foreach (var fact in core.Reader.ReadAllAsync().WithCancellation(new CancellationTokenSource(Harness.Guard).Token)) heard.Add(fact);
        Assert.Equal(["Said", "Ended"], heard.Select(f => f.GetType().Name));
        Assert.True(core.EndedAtOpen);
    }

    [Fact]
    public void A_run_that_ends_after_its_first_prompt_went_did_not_end_at_its_open_however_soon()
    {
        var core = Core();
        core.BeginTurn();   // the prompt goes with the open: a limit that ends the run then is the turn's end
        core.End(EndKind.Limit, "limit");
        Assert.False(core.EndedAtOpen);
    }

    [Fact]
    public async Task What_is_queued_to_be_recorded_at_the_end_of_a_run_is_waited_for_within_the_bound_and_no_longer()
    {
        var core = Core();
        var hold = Hold();
        core.Said("one");
        core.End(EndKind.Done, null);
        var clock = Stopwatch.StartNew();
        await core.Drained(TimeSpan.FromMilliseconds(300));   // still held: it gives up at the bound
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
        hold.Dispose();
        await core.Drained(Harness.Guard);   // free: the queue empties and it returns
    }
}
