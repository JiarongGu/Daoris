using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class StreamTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly SqliteStore store = new(":memory:");
    readonly Microkernel kernel;
    readonly Handle runtime, window;
    readonly ViewService views;
    readonly Channel<long> live = Channel.CreateUnbounded<long>();
    readonly CancellationToken until = Patience.Token;
    WindowAsks reader = null!;
    Task reading = Task.CompletedTask;

    public StreamTests()
    {
        kernel = Microkernel.Open(store, clock, Services.Charter, FakeClock.Retry, FakeClock.Lease);
        (runtime, window) = (kernel.Attach(kernel.Members[2]), kernel.Attach(kernel.Members[3]));
        views = new(store);
    }

    public async Task InitializeAsync() => reader = await WindowAsks.OpenAsync(window, FakeClock.Lease, clock).WaitAsync(until);

    public async Task DisposeAsync()
    {
        await reader.CloseAsync(Task.CompletedTask).WaitAsync(until);
        await reading.WaitAsync(until);
        await runtime.DisposeAsync();
        await kernel.DisposeAsync().AsTask().WaitAsync(until);
        store.Dispose();
    }

    async Task<long> Send(SessionFact fact) => (await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(until)).Seq;

    async Task<SnapshotMsg> OpenDuringReplay(SessionFact racing, int tail = 50)
    {
        await Send(new Requested("s", "builder", new(), "brief", null));
        await Send(new Entered("s", new(1, Entry.Brief, "brief")));
        await runtime.SendAdmittedAsync(new("unwatched@1", "s")).WaitAsync(until);
        var through = store.Load().LastPos;
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        var snapshot = new TaskCompletionSource<SnapshotMsg>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watch = views.Watch;
        reading = Task.Run(() => reader.RunAsync(_ => Assert.Fail(), _ => Assert.Fail(), watch with
        {
            Row = row =>
            {
                watch.Row(row);
                if (first.TrySetResult()) resume.Wait(until);
                if (snapshot.Task.IsCompleted) live.Writer.TryWrite(row.Message.Seq);
            },
            CaughtUp = pos =>
            {
                watch.CaughtUp(pos);
                snapshot.SetResult(views.Open(new("session/s", tail)));
            },
        }));
        await first.Task.WaitAsync(until);
        long seq;
        try { seq = await Send(racing); }
        finally { resume.Set(); }
        var opened = await snapshot.Task.WaitAsync(until);
        Assert.Equal(through, await views.Ready.WaitAsync(until));
        Assert.Equal(seq, await live.Reader.ReadAsync(until));
        return opened;
    }

    [Fact]
    public async Task The_cut_is_exact_and_a_burst_of_fragments_becomes_one_replacement_per_paint()
    {
        var opened = await OpenDuringReplay(new Streamed("s", "first"));
        Assert.DoesNotContain(opened.Rows, r => r.Kind == "stream");
        var first = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal(opened.Seq + 1, first.Seq);
        var row = Assert.Single(first.Upsert, r => r.Kind == "stream");
        Assert.Equal("first", row.Text);
        var parts = Enumerable.Range(1, 100).Select(i => $" {i}").ToArray();
        var expected = new List<long>();
        foreach (var part in parts) expected.Add(await Send(new Streamed("s", part)));
        foreach (var seq in expected) Assert.Equal(seq, await live.Reader.ReadAsync(until));
        var burst = Assert.IsType<ChangeMsg>(views.Paint());
        var next = Assert.Single(burst.Upsert, r => r.Id == row.Id);
        Assert.Equal(("first" + string.Concat(parts), expected[^1]), (next.Text, next.Evidence.Seq));
        Assert.True(next.Version > row.Version);
        Assert.DoesNotContain(burst.Upsert, r => r.Kind is "page" or "shell" or "list");
        Assert.Null(views.Paint());

        var complete = await Send(new Entered("s", new(2, Entry.Said, "corrected")));
        Assert.Equal(complete, await live.Reader.ReadAsync(until));
        var end = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal((first.Seq + 1, burst.Seq + 1), (burst.Seq, end.Seq));
        Assert.Equal(row.Id, Assert.Single(end.Remove).Id);
        Assert.Single(end.Upsert, r => r.Text == "corrected");
        Assert.Equal("first", row.Text);
    }
}
