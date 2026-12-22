using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;
using Daoris.Views.Tests;
using Xunit;

namespace Daoris.Host.Tests;

public sealed class WindowReaderTests : IAsyncLifetime
{
    [Fact]
    public async Task Copies_owns_its_facts_and_the_window_can_ask_for_copies()
    {
        var fact = new Message("copies.held@1", "task");
        Assert.Equal(Verdict.Denied, (await window.SendAsync(fact).WaitAsync(Patience.Token)).Verdict);
        var sent = await window.SendAsync(new("copies.take@1", "task")).WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Admitted, sent.Verdict);
    }

    [Fact]
    public async Task An_extra_member_attaches_by_name_and_alone_can_publish_its_fact()
    {
        const string fact = "board.changed@1";
        var services = Wiring.Compose(new Service("board", [fact], [], []));
        using var record = new Record();
        await using var bus = Microkernel.Open(record, clock, services.Charter, FakeClock.Retry, FakeClock.Lease);
        var members = services.Attach(bus);
        Assert.Equal(Verdict.Admitted, (await members["board"].SendAsync(new(fact, "task")).WaitAsync(Patience.Token)).Verdict);
        Assert.Equal(Verdict.Denied, (await members[Services.Window].SendAsync(new(fact, "task")).WaitAsync(Patience.Token)).Verdict);
    }

    readonly FakeClock clock = new();
    readonly Record store = new();
    readonly Microkernel kernel;
    readonly Handle window, config;
    WindowAsks reader = null!;

    public WindowReaderTests()
    {
        kernel = Microkernel.Open(store, clock, Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        var members = Wiring.Core.Attach(kernel);
        (window, config) = (members[Services.Window], members[Services.Config]);
    }

    public async Task InitializeAsync() => reader = await WindowAsks.OpenAsync(window, PressSeat.Desktop, FakeClock.Lease, clock).WaitAsync(Patience.Token);

    public async Task DisposeAsync()
    {
        await window.DisposeAsync();
        await config.DisposeAsync();
        await kernel.DisposeAsync().AsTask().WaitAsync(Patience.Token);
        store.Dispose();
    }

    async Task<Sent> Ask() => await config.SendAdmittedAsync(await GateCard.Question(kernel, config, clock)).WaitAsync(Patience.Token);

    [Fact]
    public async Task Waiting_for_a_card_leaves_direct_requests_and_other_taking_groups_untouched()
    {
        await window.DeclareAndJoinAsync("side", ["side@1"], 1, FakeClock.Lease, until: Patience.Token);
        var shown = new TaskCompletionSource<WindowAsk>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = reader.RunAsync(card => shown.SetResult(card), new(["note@1"], _ => { }, _ => { }));
        var request = new Message("side@1", "work") { Request = true, Deadline = clock.Now + FakeClock.Lease };
        var direct = await config.SendAdmittedAsync(request with { About = window.Consumer }).WaitAsync(Patience.Token);
        var grouped = await config.SendAdmittedAsync(request).WaitAsync(Patience.Token);
        var ask = await Ask();
        Assert.Equal(ask.Seq, (await shown.Task.WaitAsync(Patience.Token)).Message.Seq);
        Assert.DoesNotContain(store.Load().Takes, t => t.Seq == direct.Seq || t.Seq == grouped.Seq);
        foreach (var expected in new[] { direct, grouped })
        {
            var read = await window.ReadAsync(Patience.Token, watches: false);
            Assert.Equal(expected.Seq, read!.Message.Seq);
            Assert.Equal(1, read.Attempt);
        }
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task Another_window_can_replay_a_different_selection_from_the_same_record()
    {
        await config.SendAdmittedAsync(new("row@1", "first")).WaitAsync(Patience.Token);
        await config.SendAdmittedAsync(new("note@1", "second")).WaitAsync(Patience.Token);
        Assert.Equal(["first"], await Replay(reader, ["row@1"]));
        await using var again = kernel.Attach(window.Consumer);
        var next = await WindowAsks.OpenAsync(again, PressSeat.Desktop, FakeClock.Lease, clock).WaitAsync(Patience.Token);
        Assert.Equal(["first", "second"], await Replay(next, ["row@1", "note@1"]));

        static async Task<string[]> Replay(WindowAsks asks, string[] kinds)
        {
            var rows = new List<string>();
            var caught = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var run = asks.RunAsync(_ => Assert.Fail(), new(kinds, row => rows.Add(row.Message.Message.Subject), _ => caught.SetResult()));
            await await Task.WhenAny(caught.Task, run).WaitAsync(Patience.Token);
            await asks.CloseAsync(Task.CompletedTask).WaitAsync(Patience.Token);
            await run.WaitAsync(Patience.Token);
            return [.. rows];
        }
    }

    [Fact]
    public async Task Serving_other_takes_leaves_the_earlier_watch_row_for_the_follower()
    {
        await window.DeclareAndJoinAsync("feed", ["row@1"], fromStart: false, until: Patience.Token);
        var row = await config.SendAdmittedAsync(new("row@1", "first")).WaitAsync(Patience.Token);
        var direct = await config.SendAdmittedAsync(new("note@1", "second") { About = window.Consumer }).WaitAsync(Patience.Token);
        var other = new TaskCompletionSource<Read>(TaskCreationOptions.RunContinuationsAsynchronously);
        await reader.TakeCardsAsync(_ => Assert.Fail(), read => other.TrySetResult(read), async (handle, _) =>
        {
            Assert.Equal(direct.Seq, (await other.Task.WaitAsync(Patience.Token)).Message.Seq);
            Assert.Equal(row.Seq, (await handle.ReadAsync(Patience.Token, watches: true))!.Message.Seq);
        }).WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task Only_configuration_can_publish_a_card_even_with_its_exact_body_link_and_service_attribute()
    {
        var card = await GateCard.Question(kernel, config, clock);
        var child = await config.SendAdmittedAsync(ConfigurationService.OpenConsumer("work", Attrs.None.With(Services.Attr, Services.Config)));
        await using var fake = kernel.Attach(child.Made!.Value);
        foreach (var sender in new[] { window, fake })
            Assert.Equal(Verdict.Denied, (await sender.SendAsync(card)).Verdict);
        Assert.Equal(Verdict.Admitted, (await config.SendAsync(card)).Verdict);
    }

    [Theory]
    [InlineData("once", "refuse")]
    [InlineData("refuse", "once")]
    public async Task An_unoffered_answer_cannot_spend_the_take(string missing, string offered)
    {
        var question = await GateCard.Question(kernel, config, clock);
        var body = System.Text.Json.Nodes.JsonNode.Parse(question.Body)!.AsObject();
        body.Remove(missing);
        var shown = new TaskCompletionSource<WindowAsk>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = reader.RunAsync(c => shown.SetResult(c));
        var sent = await config.SendAdmittedAsync(question with { Body = body.ToJsonString() });
        var card = await shown.Task.WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Denied, (await reader.AnswerAsync(sent.Seq, card.Version, missing)).Verdict);
        Assert.Equal(Verdict.Admitted, (await reader.AnswerAsync(sent.Seq, card.Version, offered)).Verdict);
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_throwing_callback_releases_every_held_ask(bool offer)
    {
        var held = new List<WindowAsk>();
        var failure = new InvalidOperationException("view failed");
        var run = reader.TakeCardsAsync(card =>
        {
            held.Add(card);
            if (offer && held.Count == 2) throw failure;
        }, _ => throw failure);
        await Ask();
        await Ask();
        if (!offer) await config.SendAdmittedAsync(new Message("note@1", "work") { About = window.Consumer });

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Patience.Token)));
        Assert.Equal(2, held.Count);
        Assert.All(held, card => Assert.True(card.Closed.IsCompletedSuccessfully));
        await config.SendAdmittedAsync(new Message("after@1", "work"));
        Assert.DoesNotContain(store.Load().Takes, t => t.Taker == window.Consumer);
    }

    [Fact]
    public async Task A_second_run_cannot_compete_for_the_windows_reads()
    {
        var first = reader.RunAsync(_ => { });
        var second = reader.RunAsync(_ => { });
        await reader.CloseAsync(Task.CompletedTask);
        await first.WaitAsync(Patience.Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.WaitAsync(Patience.Token));
    }

    [Fact]
    public async Task Closing_the_window_between_replayed_rows_ends_the_watch_without_claiming_it_caught_up()
    {
        await config.SendAdmittedAsync(new Message("row@1", "first"));
        await config.SendAdmittedAsync(new Message("row@1", "second"));
        Task? closing = null;
        var run = reader.RunAsync(_ => Assert.Fail(), new(["row@1"], row =>
        {
            Assert.Equal("first", row.Message.Message.Subject);
            closing = reader.CloseAsync(Task.CompletedTask);
        }, _ => Assert.Fail("Replay was interrupted.")));
        await run.WaitAsync(Patience.Token);
        Assert.NotNull(closing);
        await closing;
    }

    [Fact]
    public async Task Live_asks_can_be_answered_during_replay_while_rows_stay_in_order()
    {
        Task<Sent> Row(string subject) => config.SendAdmittedAsync(new Message("row@1", subject));
        await Row("first");
        await Row("second");
        var through = store.Load().LastPos;
        var seen = new List<string>();
        var caught = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var last = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = new TaskCompletionSource<WindowAsk>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var run = Task.Run(() => reader.RunAsync(card => shown.SetResult(card), new(["row@1"], read =>
        {
            seen.Add(read.Message.Message.Subject);
            if (first.TrySetResult()) resume.Wait(bound.Token);
            if (read.Message.Message.Subject == "third") last.TrySetResult();
        }, pos =>
        {
            seen.Add("caught up");
            caught.SetResult(pos);
        })));
        try
        {
            await first.Task.WaitAsync(bound.Token);
            var ask = await Ask();
            clock.Now += FakeClock.Lease / 4;
            var card = await shown.Task.WaitAsync(bound.Token);
            Assert.Equal(Verdict.Admitted, (await reader.AnswerAsync(ask.Seq, card.Version, "once").WaitAsync(bound.Token)).Verdict);
            await Row("third");
        }
        finally { resume.Set(); }
        Assert.Equal(through, await caught.Task.WaitAsync(Patience.Token));
        await last.Task.WaitAsync(Patience.Token);
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
        Assert.Equal(["first", "second", "caught up", "third"], seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stopped_kernel_closes_the_card_and_a_press_during_detach_is_denied(bool detach)
    {
        var shown = new TaskCompletionSource<WindowAsk>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = reader.RunAsync(card => shown.SetResult(card));
        await Ask();
        var card = await shown.Task.WaitAsync(Patience.Token);
        Task<Sent>? press = null;
        if (detach) store.BeforeFault = () =>
        {
            // The kernel cannot process the queued leave until this lookup returns.
            _ = window.DisposeAsync();
            press = reader.AnswerAsync(card.Message.Seq, card.Version, "once");
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            config.SendAsync(new Message("work@1", "work") { Key = "lost" }).WaitAsync(Patience.Token));
        await card.Closed.WaitAsync(Patience.Token);
        await run.WaitAsync(Patience.Token);
        if (detach) Assert.Equal(Verdict.Denied, (await press!.WaitAsync(Patience.Token)).Verdict);
    }

    // A failed lookup outside the commit stops the kernel, leaving the window attached.
    sealed class Record : CommitStore, IStore
    {
        public Action? BeforeFault;
        Sent? IStore.Find(string key)
        {
            BeforeFault?.Invoke();
            throw new IOException("record unavailable");
        }
    }
}
