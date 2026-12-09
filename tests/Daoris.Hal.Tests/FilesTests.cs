using Daoris.Hal.Windows;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The stand-in the layers above test on, held to the files contract.</summary>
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

/// <summary>The system's files, held to the same contract on a scratch folder of each test's own.</summary>
public sealed class SystemFilesTests : FilesChecks, IDisposable
{
    readonly Scratch scratch = new();

    protected override (IFiles Files, FilePath Root) Open() => (new SystemFiles(), FilePath.Parse(scratch.Path));

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task A_true_name_spells_a_name_as_the_file_system_keeps_it()
    {
        var (files, root) = Open();
        await files.WriteWholeAsync(root / "Mixed.txt", "m"u8.ToArray());
        Assert.Equal(await files.TrueNameAsync(root) / "Mixed.txt", await files.TrueNameAsync(root / "MIXED.TXT"));
    }
}
