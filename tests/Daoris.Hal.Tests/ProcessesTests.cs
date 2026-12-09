using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The stand-in the layers above test on, held to the processes contract.</summary>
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
}

/// <summary>The system's processes, held to the same contract with the stub as a real program.</summary>
public sealed class SystemProcessesTests : ProcessesChecks, IDisposable
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly string Stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing.exe");
    static readonly Dictionary<string, string> Least = new() { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! };
    readonly Scratch scratch = new();

    protected override (IProcesses Processes, string Stub, FilePath Folder, IReadOnlyDictionary<string, string> Environment) Open() =>
        (new SystemProcesses(), Stub, FilePath.Parse(scratch.Path), Least);

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task A_bare_name_is_found_on_the_path_given_and_never_in_the_working_folder()
    {
        var processes = new SystemProcesses();
        var onPath = new Dictionary<string, string>(Least) { ["PATH"] = AppContext.BaseDirectory };
        var found = processes.Start(new StartSpec("Daoris.Testing", ["exit 5"], onPath, FilePath.Parse(scratch.Path)));
        await using (var tree = Assert.IsType<StartResult.Started>(found).Tree) Assert.Equal(new Exit(ExitKind.Finished, 5), await tree.Exited.WaitAsync(Bound));

        var inFolder = processes.Start(new StartSpec("Daoris.Testing", ["exit 5"], Least, FilePath.Parse(AppContext.BaseDirectory)));
        Assert.Equal(StartFailure.NotFound, Assert.IsType<StartResult.NotStarted>(inFolder).Why);
    }

    [Fact]
    public void A_file_no_runner_knows_never_starts()
    {
        File.WriteAllText(scratch.Sub("notes.txt"), "not a program");
        var started = new SystemProcesses().Start(new StartSpec(scratch.Sub("notes.txt"), [], Least, FilePath.Parse(scratch.Path)));
        Assert.Equal(StartFailure.NotRunnable, Assert.IsType<StartResult.NotStarted>(started).Why);
    }

    [Fact]
    public async Task Programs_started_at_the_same_time_never_hold_each_others_output_open()
    {
        var processes = new SystemProcesses();
        var folder = FilePath.Parse(scratch.Path);
        var hanging = new List<ITree>();
        try
        {
            var starts = Enumerable.Range(0, 12).Select(i => Task.Run(() => processes.Start(new StartSpec(Stub, [i == 0 ? "print done; exit 0" : "hang"], Least, folder)))).ToArray();
            var trees = (await Task.WhenAll(starts)).Select(s => Assert.IsType<StartResult.Started>(s).Tree).ToList();
            hanging.AddRange(trees.Skip(1));
            var output = new StreamReader(trees[0].Output);
            Assert.Equal("done", await output.ReadLineAsync().AsTask().WaitAsync(Bound));
            Assert.Null(await output.ReadLineAsync().AsTask().WaitAsync(Bound));   // its end comes while the others still run
            await trees[0].DisposeAsync();
        }
        finally
        {
            foreach (var tree in hanging) await tree.DisposeAsync();
        }
    }
}
