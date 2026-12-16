using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>What a transport reports into: a fact reported from a line peer's reading loop must not wait on the account's file.</summary>
public class RunCoreTests : IAsyncLifetime
{
    readonly Harness h = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => h.DisposeAsync().AsTask();

    RunCore Core() => new(h.Accounts, h.Accounts.Add(TestAgents.Stub, h.Home("a")), h.Clock, _ => Task.FromResult<Used?>(null));

    IDisposable Hold() => new FileStore(h.Dir.Sub("store")).Lock("accounts", TimeSpan.FromSeconds(1));   // the account's record waits for this

    [Fact]
    public async Task A_fact_reported_while_the_account_store_is_held_returns_at_once_and_is_handed_on_at_once_in_its_order()
    {
        var core = Core();
        using (Hold())
        {
            core.Said("one");
            core.Report(new ContextNow(h.Clock.Now, 1, 2), record: true);
            core.Said("two");
            var heard = new List<RunFact>();
            while (heard.Count < 3 && await core.Reader.WaitToReadAsync().AsTask().WaitAsync(Harness.Guard))   // the store is still held
                while (core.Reader.TryRead(out var fact)) heard.Add(fact);
            Assert.Equal(["one", "two"], heard.OfType<Said>().Select(s => s.Text));
            Assert.IsType<ContextNow>(heard[1]);
        }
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
        using (Hold())
        {
            core.Said("one");
            core.End(EndKind.Done, null);
            await core.Drained(TimeSpan.Zero).WaitAsync(Harness.Guard);   // the bound has already elapsed, with the store still held
            Assert.IsType<Said>(await core.Reader.ReadAsync(Patience.Token));
            Assert.False(core.Reader.TryRead(out _));   // Ended waits for its record
        }
        await core.Drained(Harness.Guard);
        var facts = new List<RunFact>();
        await foreach (var fact in core.Reader.ReadAllAsync(Patience.Token)) facts.Add(fact);
        Assert.IsType<Ended>(facts.Last());
    }

    // Gemini keys given to accounts, so the seal holds them.
    List<AccountId> Keyed(params string[] keys) =>
        [.. keys.Select((key, i) => { var id = h.Accounts.Add(new AgentId("gemini-cli"), h.Home($"keyed-{i}")); h.Accounts.GiveKey(id, key, "gemini-4-neon"); return id; })];

    static async Task<string> SaidThroughEnd(RunCore core)
    {
        var said = new System.Text.StringBuilder();
        while (await core.Reader.WaitToReadAsync().AsTask().WaitAsync(Harness.Guard))
            while (core.Reader.TryRead(out var fact))
            {
                if (fact is Said s) said.Append(s.Text);
                if (fact is MessageEnded) said.Append('¶');
                if (fact is TurnEnded or Ended) return said.ToString();
            }
        return said.ToString();
    }

    // The seal (design 46): every value Daoris holds is masked in what an agent says before a fact holds it. `|` parts a chunk from the next and `¶` ends a message within
    // the turn (the facts say it where it ends); two keys are held, the short one inside the long one.
    [Theory]
    [InlineData("AIza-test-k|ey-1", "[sealed]")]   // the short value inside the long one unmasks none of it
    [InlineData("ends AIza-tes", "ends [sealed]")]   // eight characters or more of a value, left at the turn's end
    [InlineData("ends AIz", "ends AIz")]   // fewer are words
    [InlineData("see AIza¶next", "see AIza¶next")]   // a message's last characters stay in it: none is held past its end
    [InlineData("ends AIza-tes¶next", "ends [sealed]¶next")]   // and at its end eight or more of a value are masked
    public async Task An_agent_s_words_reach_a_fact_with_every_held_value_masked(string chunks, string said)
    {
        Keyed("AIza-test", "AIza-test-key-1");
        var core = Core();
        core.BeginTurn();
        var messages = chunks.Split('¶');
        for (var i = 0; i < messages.Length; i++)
        {
            foreach (var chunk in messages[i].Split('|')) core.Said(chunk);
            if (i < messages.Length - 1) core.MessageEnded();
        }
        core.TurnEnded();
        Assert.Equal(said, await SaidThroughEnd(core));
    }

    [Fact]
    public async Task A_run_masks_a_value_it_started_with_after_the_value_is_removed()
    {
        var keyed = Keyed("AIza-test-key-1").Single();
        var core = Core();
        h.Accounts.Remove(keyed);
        core.BeginTurn();
        core.Said("AIza-test-key-1 was it");
        core.TurnEnded();
        Assert.Equal("[sealed] was it", await SaidThroughEnd(core));
    }

    [Fact]
    public async Task Words_the_seal_holds_back_when_a_run_is_cancelled_are_handed_on_before_it_ends()
    {
        Keyed("AIza-test-key-1");
        var core = Core();
        core.BeginTurn();
        core.Said("the end AIza");
        core.Close();
        core.End(EndKind.Cancelled, null);
        Assert.Equal("the end AIza", await SaidThroughEnd(core));
    }
}
