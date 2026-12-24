using System.Diagnostics;
using Daoris.Hal;
using Daoris.Hal.Git;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

/// <summary>A set-up with real processes: a batch file, as `npm` is one here, whose own child holds a file of the checkout open.</summary>
public sealed class SetupTests
{
    static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    /// <summary>The system's time, with the limit of the request in hand to be met when the test says.</summary>
    sealed class Limit : TimeProvider
    {
        ITimer? last;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = System.CreateTimer(callback, state, dueTime, period);
            if (dueTime == Lease * 0.9) last = timer;
            return timer;
        }

        public void Meet() => last!.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    const string Batch = """
        @echo off
        echo restored
        echo waited 1>&2
        powershell -NoProfile -NonInteractive -Command "$held=[IO.File]::Open('held','Create','Write','None'); [IO.File]::Create([IO.Path]::GetFullPath(\"../../$PID.pid\")).Close(); [Threading.Thread]::Sleep(60000)"
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_setup_that_is_ended_takes_its_child_and_its_checkout_with_it(bool withdrawn)
    {
        using var scratch = new Scratch("setup ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        using var bound = new CancellationTokenSource(Lease);
        var ct = bound.Token;
        var by = TimeProvider.System.GetUtcNow() + Lease;
        var system = new SystemProcesses();
        var files = new SystemFiles();
        var fixture = new GitFixture(system, ct);
        var repo = root / "main";
        await files.CreateFolderAsync(repo);
        await fixture.InitAsync(repo);
        await File.WriteAllTextAsync($"{repo}/daoris.json", """{"copies":{"setup":["./prepare.cmd"]}}""", ct);
        await File.WriteAllTextAsync($"{repo}/prepare.cmd", Batch.ReplaceLineEndings("\r\n"), ct);
        await fixture.Run(repo, "add", ".");
        await fixture.Run(repo, "commit", "-qm", "base");
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, TimeProvider.System, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), Lease);
        var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, system, null, 2, Lease, TimeProvider.System, ct,
            new GitRepositories(new WindowsPaths()), fixture.Person)).RunAsync();
        var handle = kernel.Attach(kernel.Members[1]);
        var clock = new Limit();
        var serving = (await CopiesService.OpenAsync(handle, root.Text, 1 << 20, Lease, clock, ct, new WindowsPaths().Portable)).RunAsync();
        try
        {
            var client = new CopyClient(kernel.Attach(kernel.Members[2]));
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var there = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var watch = new FileSystemWatcher(scratch.Path, "*.pid");
            watch.Created += (_, file) => there.TrySetResult(int.Parse(Path.GetFileNameWithoutExtension(file.Name!)));
            watch.EnableRaisingEvents = true;
            var taking = client.TakeAsync(new(repo.Text, "T1", "main"), "T1", by, stop.Token);
            if (await Task.WhenAny(there.Task.WaitAsync(ct), taking) == taking) await taking;
            using var child = Process.GetProcessById(await there.Task);
            if (withdrawn)
            {
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => taking);
            }
            else
            {
                clock.Meet();
                var why = await Assert.ThrowsAsync<CopyRefusedException>(() => taking);
                Assert.Equal(CopyRefusedException.Setup, why.Code);
                Assert.StartsWith("./prepare.cmd was still running after ", why.Message);
                Assert.Contains("restored", why.Message);
                Assert.Contains("waited", why.Message);
            }
            await child.WaitForExitAsync(ct);
            // The next request is served once the checkout is cleared.
            Assert.Equal(0, (await client.UsageAsync(by, ct)).Bytes);
            Assert.Empty(Directory.GetFileSystemEntries(scratch.Sub("copies")));
            Assert.Empty(await fixture.Run(repo, "for-each-ref", "refs/heads/daoris"));
            Assert.Single((await fixture.Run(repo, "worktree", "list")).Split('\n'));
        }
        finally
        {
            await handle.DisposeAsync();
            await serving.WaitAsync(Lease);
            await kernel.DisposeAsync();
            await running.WaitAsync(Lease);
            await files.DeleteAsync(root, true).AsTask().WaitAsync(Lease);
        }
    }
}
