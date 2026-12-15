using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class RunMachineTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sealing_an_in_flight_registration_preserves_an_early_end(bool ended)
    {
        await using var rig = await Rig.Open();
        RunMachine machine = null!;
        RunOpening opening = null!;
        var death = new Report.RunEnded("gone", 7);
        machine = new(rig.Window, rig.Runtime, new(), default, rig.Clock, Rig.Ending, _ =>
        {
            if (ended) opening.Report(death);
            else machine.Seal();
        }, _ => Task.CompletedTask);
        var cast = new Cast(Rig.Provider);
        var start = new RunStart("s", 1, cast, Harness.Full, ImmutableSortedDictionary<string, RunDoor>.Empty,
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
    public async Task Cancellation_drains_the_current_read_and_starts_no_next_file()
    {
        using var stop = new CancellationTokenSource();
        var lease = new HeldRead(stop);
        var check = RunMachine.ReadFromAsync(lease, ".rules", stop.Token);
        try
        {
            Assert.True(stop.IsCancellationRequested);
            Assert.False(check.IsCompleted);
        }
        finally { lease.Release.SetResult([]); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.WaitAsync(Patience.Token));
        Assert.Equal(1, lease.Reads);
    }

    sealed class HeldRead(CancellationTokenSource stop) : ILease
    {
        public readonly TaskCompletionSource<byte[]?> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Reads;
        public string Name => "rules";
        public ValueTask<FileEntry?> StatAsync(string path) => new(new FileEntry(true, 0, default));
        public ValueTask<IReadOnlyList<(string Path, FileEntry Entry)>> ListAsync(string path = "") =>
            new([("one.rules", new(false, 1, default)), ("two.rules", new(false, 1, default))]);

        public ValueTask<byte[]?> ReadAsync(string path, CancellationToken ct = default)
        {
            Reads++;
            stop.Cancel();
            return new(Release.Task);
        }

        public ValueTask WriteWholeAsync(string path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask CreateFolderAsync(string path = "") => throw new NotSupportedException();
        public void Dispose() { }
    }
}
