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
}

/// <summary>The processes stand-in the layers above test on, held to the processes contract.</summary>
public sealed class FakeProcessesTests : ProcessesChecks
{
    protected override TimeSpan Grace => TimeSpan.FromSeconds(0.4);   // in memory the signal is taken at once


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

/// <summary>Daoris's own folders under one home, whatever the system.</summary>
public sealed class FoldersTests
{
    [Fact]
    public void Under_a_home_each_folder_is_its_own_place_inside_it()
    {
        var home = FilePath.Parse(@"D:\daoris-home");
        var f = Folders.Under(home);
        FilePath[] all = [f.Config, f.State, f.Cache, f.Logs, f.Run];
        Assert.All(all, f => Assert.True(f.IsUnder(home) && f != home));
        Assert.Equal(5, all.Distinct().Count());
    }
}
