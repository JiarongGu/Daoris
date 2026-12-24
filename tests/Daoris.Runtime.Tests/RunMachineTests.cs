using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime.Tests;

public sealed class RunMachineTests
{
    static RecordWrites Writes(Rig rig) => new(rig.RuntimeHandle, rig.Clock, Rig.Ending, rig.Backoff);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sealing_an_in_flight_registration_preserves_an_early_end(bool ended)
    {
        await using var rig = await Rig.Open();
        RunMachine machine = null!;
        RunOpening opening = null!;
        var death = new Report.RunEnded("gone", 7);
        machine = new(rig.Window, new(), default, Writes(rig), _ =>
        {
            if (ended) opening.Report(death);
            else machine.Seal();
        }, (_, _) => Task.FromResult<GroupUsage?>(null), StringComparer.Ordinal, path => path);
        var cast = new Cast(Rig.Provider);
        var start = new RunStart("s", 1, cast, OwnRules.Free, ImmutableSortedDictionary<string, RunDoor>.Empty,
            [], null, null, "/work", ImmutableSortedDictionary<string, string>.Empty);
        var seed = new RunPlan.Seed(new Session("s").Assemble(), new("s", 1, cast, null, Opening.Cold, Seeding.Native, [], 100, 0), start);
        var sent = new List<object>();
        opening = new RunOpening(seed.Opened, sent.Add, machine);
        var token = Patience.Token;
        await opening.StartAsync(seed, new Scripted(Rig.Provider, probe: true), token).WaitAsync(token);
        Assert.Equal(ended ? [death] : Array.Empty<object>(), sent);
        Assert.False(token.IsCancellationRequested);
    }

    [Fact]
    public async Task A_settled_machine_retires_unclaimed_exit_routes()
    {
        await using var rig = await Rig.Open();
        var routes = new RunExits();
        RunMachine.Registration request = null!;
        var machine = new RunMachine(rig.Window, routes, default, Writes(rig),
            item => request = (RunMachine.Registration)item, (_, _) => Task.FromResult<GroupUsage?>(null), StringComparer.Ordinal, path => path);
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work"));
        var start = machine.StartAsync("probe", [], "/work", new Dictionary<string, string>(), default, Patience.Token);
        await machine.RegisterAsync(request, new Session("s"), 1, _ => Task.CompletedTask);
        var tree = (await start.WaitAsync(Patience.Token)).Required();
        using var streams = tree.Streams;
        await machine.SettleAsync().WaitAsync(Patience.Token);
        routes.Ended(rig.Window.Consumer, tree.Tree, 99);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => machine.EndedAsync(tree.Tree, Patience.Token));
    }

    [Fact]
    public async Task A_host_stop_during_results_release_after_detachment_is_safe()
    {
        await using var rig = await Rig.Open();
        await rig.DropRuntime();
        await rig.RuntimeEnded;
        await rig.HalHandle.DisposeAsync();
        await rig.Window.DeclareAndJoinAsync("held", [HalProtocol.OpenLease], 1, Rig.QueueLease);

        // Deliver the host stop synchronously inside the detached runtime's last cleanup step.
        var released = false;
        var lease = new TestLease(disposing: () => { rig.RequestStop(); released = true; });
        var restart = rig.RestartRuntime();
        var open = await rig.Asked(HalProtocol.OpenLease);
        await rig.Window.Acknowledge(open.Receipt, new Message(HalProtocol.Done, open.Message.Message.Subject), lease);
        open = await rig.Asked(HalProtocol.OpenLease, open.Message.Seq);   // the conversations' own
        await rig.Window.Acknowledge(open.Receipt, new Message(HalProtocol.Done, open.Message.Message.Subject), new TestLease());
        await restart.WaitAsync(Patience.Token);
        await rig.DropRuntime();
        await rig.RuntimeEnded;
        Assert.True(released);
    }

    [Fact]
    public async Task Cancellation_drains_the_current_read_and_starts_no_next_file()
    {
        using var stop = new CancellationTokenSource();
        var lease = new TestLease(reading: stop.Cancel);
        var check = RunMachine.ReadFromAsync(lease, ".rules", StringComparer.Ordinal, stop.Token);
        try
        {
            Assert.True(stop.IsCancellationRequested);
            Assert.False(check.IsCompleted);
        }
        finally { lease.Release.SetResult([]); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.WaitAsync(Patience.Token));
        Assert.Equal(1, lease.Reads);
    }

    sealed class TestLease(Action? reading = null, Action? disposing = null) : ILease
    {
        public readonly TaskCompletionSource<byte[]?> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Reads;
        public string Name => "rules";
        public ValueTask<FileEntry?> StatAsync(string path) => new(new FileEntry(true, 0, default));
        public ValueTask<int> ReadRangeAsync(string path, long offset, Memory<byte> buffer, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "", int most = int.MaxValue) =>
            new([("one.rules", new(false, 1, default)), ("two.rules", new(false, 1, default))]);

        public ValueTask<byte[]?> ReadAsync(string path, CancellationToken ct = default)
        {
            Reads++;
            reading?.Invoke();
            return new(Release.Task);
        }

        public ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<(IDisposable? Hold, string? Holder)> TryHoldAsync(string path, IReadOnlyDictionary<string, string> says) => throw new NotSupportedException();
        public ValueTask CreateFolderAsync(string path = "") => throw new NotSupportedException();
        public void Dispose() => disposing?.Invoke();
    }
}
