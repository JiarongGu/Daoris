using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>A kernel opened by nothing but its own types: the services' declarations, one charter, one record.</summary>
public sealed class CharterTests
{
    static readonly Service Garden = new("garden", ["garden.grown@1"], ["act.garden@1"], ["garden.notice@1"]), Gate = new("gate", [], [], []);

    [Fact]
    public async Task Services_opened_on_a_kernel_alone_ask_each_other_and_keep_their_own_publications()
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(Patience.Token);
        var clock = new FakeClock();
        using var store = new SqliteStore(":memory:");
        var charter = Charter.Of([Garden, Gate], new Condition(0, Effect.Deny, new Match("act.shed@1", [])));
        await using var kernel = Microkernel.Open(store, clock, charter, FakeClock.Retry, FakeClock.Lease);
        var (garden, gate) = (kernel.Attach(kernel.Members[0]), kernel.Attach(kernel.Members[1]));
        await garden.DeclareAndJoinAsync("garden", Garden.Served, 1, FakeClock.Lease);
        Message Ask(string kind) => new(kind, "bed") { Request = true, Deadline = clock.Now + FakeClock.Lease };

        var asked = gate.CallAsync(Ask("act.garden@1"));
        var read = (await garden.ReadAsync(bound.Token))!;
        Assert.Equal(Value.Of(Gate.Name), read.Sender!.Attrs[Service.Attr]);
        await garden.Acknowledge(read.Receipt, new("done@1", "bed"));
        Assert.Equal("done@1", (await asked.WaitAsync(bound.Token)).Reply!.Message.Kind);

        // Its publications and notices are its own. Neither another service nor whoever that one opens may send them.
        var guest = await gate.OpenAsync(Attrs.None, "*");
        foreach (var kind in new[] { "garden.grown@1", "garden.notice@1" })
        {
            Assert.Equal(Verdict.Admitted, (await garden.SendAsync(new(kind, "bed"))).Verdict);
            Assert.Equal(Verdict.Denied, (await gate.SendAsync(new(kind, "bed"))).Verdict);
            Assert.Equal(Verdict.Denied, (await guest.SendAsync(new(kind, "bed"))).Verdict);
        }
        // The opener's own rule holds beside them.
        Assert.Equal((Kinds.Refused, Verdict.Denied), ((await guest.CallAsync(Ask("act.shed@1"))).Word, (await gate.SendAsync(new("act.shed@1", "bed"))).Verdict));

        // A consumer that may only ask can still take its own question back.
        var asker = await gate.OpenAsync(Attrs.None, "act.garden@1");
        using var cancel = new CancellationTokenSource();
        var withdrawn = asker.CallAsync(Ask("act.garden@1"), cancel: cancel.Token);
        var held = (await garden.ReadAsync(bound.Token))!;
        cancel.Cancel();
        Assert.Equal(Kinds.Ended, (await withdrawn.WaitAsync(bound.Token)).Word);
        Assert.True(held.Ended.IsCancellationRequested);
    }

    [Theory]
    [InlineData("garden", "act.other@1", "There is already a service named garden.")]
    [InlineData("shed", "act.garden@1", "The service shed declares act.garden@1, which belongs to garden.")]
    [InlineData("shed", "garden.*", "The service shed declares garden.*, which belongs to garden.")]
    [InlineData("shed", "kernel.opened", "The service shed declares kernel.opened, which belongs to the kernel.")]
    [InlineData("shed", Kinds.Ask, "The service shed declares gate.ask, which belongs to the kernel.")]
    public void A_service_that_claims_what_is_taken_cannot_join(string name, string kind, string why)
    {
        Assert.Equal(why, Assert.Throws<ArgumentException>(() => new Service(name, [], [kind], []).After([Garden, Gate])).Message);
        Assert.Equal<Service>([Garden, Gate], Gate.After([Garden]).AsEnumerable());
    }
}
