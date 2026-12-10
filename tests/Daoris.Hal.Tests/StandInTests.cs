using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The files stand-in the layers above test on, held to the files contract.</summary>
public sealed class MemoryFilesTests : FilesChecks
{
    protected override (IFiles Files, FilePath Root) Open()
    {
        var root = FilePath.Parse("C:/memory/root");
        var files = new MemoryFiles();
        files.CreateFolderAsync(root).AsTask().GetAwaiter().GetResult();
        return (files, root);
    }

    [Fact]
    public async Task A_file_moved_to_another_root_is_refused_as_another_volume_and_left_where_it_was()
    {
        var files = new MemoryFiles();
        var (here, there) = (FilePath.Parse("C:/memory"), FilePath.Parse("D:/memory"));
        await files.CreateFolderAsync(here);
        await files.CreateFolderAsync(there);
        await files.WriteWholeAsync(here / "a.bin", new byte[] { 1 });
        await FilesChecks.Refused(FileFaultKind.Other, () => files.MoveAsync(here / "a.bin", there / "a.bin"));
        Assert.Equal(new byte[] { 1 }, await files.ReadAsync(here / "a.bin"));
        Assert.Null(await files.ReadAsync(there / "a.bin"));
    }
}

/// <summary>The seal stand-in the layers above test on, held to the seal contract.</summary>
public sealed class MemorySealTests : SealChecks
{
    protected override ISeal Open() => new MemorySeal();

    [Fact]
    public void While_it_is_not_here_a_value_it_made_is_not_here_and_opens_again_once_it_is()
    {
        var seal = new MemorySeal();
        var sealedValue = seal.Seal([1, 2]);
        seal.Here = false;
        Assert.IsType<Opened.NotHere>(seal.Open(sealedValue));
        seal.Here = true;
        Assert.Equal(new byte[] { 1, 2 }, Assert.IsType<Opened.Value>(seal.Open(sealedValue)).Plain);
    }
}

/// <summary>The processes stand-in the layers above test on, held to the processes contract.</summary>
public sealed class FakeProcessesTests : ProcessesChecks
{
    protected override (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/memory/work");
        files.CreateFolderAsync(folder).AsTask().GetAwaiter().GetResult();
        var processes = new FakeProcesses(files);
        processes.Register("stub", Behaviour.Run);
        return (processes, "stub", folder, new Dictionary<string, string>());
    }

    protected override TimeSpan Grace => TimeSpan.FromSeconds(1);   // its signal a quarter in: room for a program to end at its input's end
}

/// <summary>The stand-in's own rules beside the contract's.</summary>
public sealed class FakeProcessesOwnTests
{
    [Fact]
    public async Task A_killed_program_that_still_writes_output_nobody_reads_ends_as_a_killed_one_does()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/memory/work");
        await files.CreateFolderAsync(folder);
        var processes = new FakeProcesses(files);
        processes.Register("late", async (io, killed) =>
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
        var tree = Assert.IsType<StartResult.Started>(processes.Start(new StartSpec("late", [], new Dictionary<string, string>(), folder))).Tree;
        tree.Kill();
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(TimeSpan.FromSeconds(20))).Kind);
    }

    [Fact]
    public async Task A_program_that_closes_its_output_ends_it_for_the_reader_while_it_runs_on()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/memory/work");
        await files.CreateFolderAsync(folder);
        var processes = new FakeProcesses(files);
        processes.Register("closes", async (io, killed) =>
        {
            await io.Output.WriteAsync("x\n"u8.ToArray());
            await io.Output.DisposeAsync();   // as a program closes its standard output and goes on
            await Task.Delay(Timeout.Infinite, killed);
            return 0;
        });
        await using var tree = Assert.IsType<StartResult.Started>(processes.Start(new StartSpec("closes", [], new Dictionary<string, string>(), folder))).Tree;
        var output = new StreamReader(tree.Output);
        Assert.Equal("x", await output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Null(await output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));   // its end, though the program runs
        Assert.False(tree.Exited.IsCompleted);
    }
}

/// <summary>The load stand-in the layers above test on, held to the load contract.</summary>
public sealed class FakeLoadTests : LoadChecks
{
    protected override (ILoad Load, FilePath Folder, ManualClock Clock) Open()
    {
        var files = new MemoryFiles();
        var folder = FilePath.Parse("C:/memory/work");
        files.CreateFolderAsync(folder).AsTask().GetAwaiter().GetResult();
        var clock = new ManualClock();
        return (new FakeLoad(files, clock), folder, clock);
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

    [Fact]
    public void The_stand_in_reads_what_the_test_set_and_its_processor_time_grows_with_its_clock()
    {
        var clock = new ManualClock();
        var load = new FakeLoad(new MemoryFiles(), clock) { MemoryTotal = 16L << 30, MemoryAvailable = 4L << 30, Processors = 8, Busy = 0.5 };
        var first = load.Machine();
        clock.Advance(TimeSpan.FromSeconds(2));
        var second = load.Machine();
        Assert.Equal((16L << 30, 4L << 30, 8), (second.MemoryTotal, second.MemoryAvailable, second.Processors));
        Assert.Equal(TimeSpan.FromSeconds(16), second.ProcessorTime - first.ProcessorTime);   // two seconds of eight processors
        Assert.Equal(0.5, MachineLoad.Busy(first, second));
    }
}

/// <summary>Daoris's own folders under one home, whatever the system.</summary>
public sealed class FoldersTests
{
    [Fact]
    public void Under_a_home_each_folder_is_its_own_place_inside_it()
    {
        var home = FilePath.Parse("D:/daoris-home");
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
