using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The files stand-in the layers above test on, held to the files contract.</summary>
public sealed class MemoryFilesTests : FilesChecks
{
    protected override (IFiles Files, FilePath Root) Open()
    {
        var root = FilePath.Parse("C:/work/root");
        var files = new MemoryFiles();
        files.CreateFolder(root);
        return (files, root);
    }

    [Fact]
    public async Task A_file_moved_to_another_root_is_refused_as_another_volume_and_left_where_it_was()
    {
        var files = new MemoryFiles();
        var (here, there) = (FilePath.Parse("C:/work"), FilePath.Parse("/work"));
        await files.CreateFolderAsync(here);
        await files.CreateFolderAsync(there);
        await files.WriteWholeAsync(here / "a.bin", new byte[] { 1 });
        await FilesChecks.Refused(FileFaultKind.Other, () => files.MoveAsync(here / "a.bin", there / "a.bin"));
        Assert.Equal(new byte[] { 1 }, await files.ReadAsync(here / "a.bin"));
        Assert.Null(await files.ReadAsync(there / "a.bin"));
    }
}

/// <summary>The processes stand-in the layers above test on, held to the processes contract.</summary>
public sealed class FakeProcessesTests : ProcessesChecks
{
    protected override (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/work");
        files.CreateFolder(folder);
        var processes = new FakeProcesses(files);
        processes.Register("stub", Behaviour.Run);
        return (processes, "stub", folder, new Dictionary<string, string>());
    }

}

/// <summary>The stand-in's own rules beside the contract's.</summary>
public sealed class FakeProcessesOwnTests
{
    static ITree Start(FakeProgram program)
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/work");
        files.CreateFolder(folder);
        var processes = new FakeProcesses(files);
        processes.Register("stub", program);
        return Assert.IsType<StartResult.Started>(processes.Start(new("stub", [], new Dictionary<string, string>(), folder))).Tree;
    }

    [Fact]
    public async Task Killing_a_program_unblocks_a_synchronous_write_and_refuses_its_final_flush()
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var cancelled = false;
        await using var tree = Start((io, _) =>
        {
            try { io.Output.Write(new byte[1 << 20]); }
            catch (OperationCanceledException)
            {
                try { io.Output.Flush(); }
                catch (OperationCanceledException) { cancelled = true; }
            }
            return Task.FromResult(0);
        });
        try
        {
            // One byte proves the write started and leaves far more than the pipe's resume threshold.
            await tree.Output.ReadExactlyAsync(new byte[1], bound.Token);
            tree.Kill();
            Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(bound.Token)).Kind);
            Assert.True(cancelled);
        }
        finally { tree.Output.Dispose(); }   // unblock even a broken writer before disposing the tree
    }

    [Fact]
    public async Task Closing_input_breaks_a_synchronous_write_while_the_program_still_runs()
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var tree = Start(async (io, killed) =>
        {
            await io.Input.ReadExactlyAsync(new byte[1], killed);
            read.SetResult();
            await Task.Delay(Timeout.Infinite, killed);
            return 0;
        });
        var write = Task.Run(() => tree.Input.Write(new byte[1 << 20]));
        await read.Task.WaitAsync(bound.Token);
        tree.Input.Dispose();
        await Assert.ThrowsAsync<IOException>(() => write.WaitAsync(bound.Token));
        Assert.False(tree.Exited.IsCompleted);
    }

    [Fact]
    public async Task A_killed_program_that_still_writes_output_nobody_reads_ends_as_a_killed_one_does()
    {
        await using var tree = Start(async (io, killed) =>
        {
            try { await Task.Delay(Timeout.Infinite, killed); }
            catch (OperationCanceledException) { }
            // After its kill, as a runtime flushing its writer on the way out does: a killed process writes nothing, so
            // each write is refused, the second as the first.
            try { await io.Output.WriteAsync(new byte[1 << 20]); }
            catch (Exception e) when (e is OperationCanceledException or IOException) { }
            await io.Output.WriteAsync(new byte[1 << 20]);
            return 0;
        });
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(TimeSpan.FromSeconds(20))).Kind);
    }

    [Fact]
    public async Task A_program_that_closes_its_output_ends_it_for_the_reader_while_it_runs_on()
    {
        await using var tree = Start(async (io, killed) =>
        {
            await io.Output.WriteAsync("x\n"u8.ToArray());
            await io.Output.DisposeAsync();   // as a program closes its standard output and goes on
            await Task.Delay(Timeout.Infinite, killed);
            return 0;
        });
        var output = new StreamReader(tree.Output);
        Assert.Equal("x", await output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Null(await output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));   // its end, though the program runs
        Assert.False(tree.Exited.IsCompleted);
    }
}

/// <summary>The load stand-in the layers above test on, held to the load contract.</summary>
public sealed class FakeLoadTests : LoadChecks
{
    protected override (ILoad Load, FilePath Folder) Open()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/work");
        files.CreateFolder(folder);
        return (new FakeLoad(files, new ManualClock()), folder);
    }

    [Fact]
    public void The_stand_in_counts_each_stretch_of_time_at_the_share_set_for_it()
    {
        var clock = new ManualClock();
        var load = new FakeLoad(new MemoryFiles(), clock) { Busy = 0 };
        var first = load.Machine();
        clock.Advance(TimeSpan.FromSeconds(5));
        load.Busy = 1;
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(0.5, MachineLoad.Busy(first, load.Machine()));
    }
}

/// <summary>Daoris's own folders under one home, whatever the system.</summary>
public sealed class FoldersTests
{
    [Fact]
    public void Under_a_home_each_folder_is_its_own_place_inside_it()
    {
        var home = FilePath.Parse("/agent-home");
        var f = Folders.Under(home);
        FilePath[] all = [f.Config, f.State, f.Cache, f.Logs, f.Run];
        Assert.All(all, f => Assert.True(f.IsUnder(home) && f != home));
        Assert.Equal(5, all.Distinct().Count());
    }
}

/// <summary>The paths stand-in the layers above test on, held to the paths contract.</summary>
public sealed class MemoryPathsTests : PathsChecks
{
    protected override IPaths Open() => new MemoryPaths();
}
