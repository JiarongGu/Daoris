using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class RunMachineTests
{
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
