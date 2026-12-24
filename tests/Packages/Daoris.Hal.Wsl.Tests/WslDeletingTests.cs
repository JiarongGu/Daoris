using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Wsl.Tests;

/// <summary>What a delete of a distribution's own folder asks there and makes of the answer, with a stand-in for the shell. A real one is asked in
/// Daoris.Copies.Windows.Tests.</summary>
public sealed class WslDeletingTests
{
    static readonly FilePath Folder = FilePath.Parse("//wsl.localhost/Garden/people/me/copy.trash");

    static Task Delete(string there, FakeProgram shell)
    {
        var programs = new FakeProcesses(new MemoryFiles()) { Sites = new FakeSites() };
        programs.Register("/bin/sh", shell);
        return WslSites.DeleteAsync(programs.Start, new(FakeSites.Garden, "Garden"), FilePath.Parse(there), Folder, 45422, default);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(3, FileFaultKind.Taken)]
    [InlineData(1, FileFaultKind.Denied)]
    public async Task The_folder_goes_by_its_number_there_and_a_refusal_says_what_stayed(int code, FileFaultKind? kind)
    {
        ProgramIo asked = null!;
        var ended = await Record.ExceptionAsync(() => Delete("/people/me/copy.trash", async (io, _) =>
        {
            asked = io;
            await io.Error.WriteAsync("find: './root': Permission denied"u8.ToArray());
            return code;
        }));
        Assert.Equal((FakeSites.Garden, "/people/me"), (asked.Site, asked.WorkingFolder.Text));
        Assert.Equal(["/people/me/copy.trash", "45422"], asked.Arguments.TakeLast(2));
        Assert.Equal(kind, (ended as FileFault)?.Kind);
        if (code == 1) Assert.Contains("./root", ended!.Message);
    }

    [Fact]
    public async Task A_whole_distribution_is_never_deleted() =>
        Assert.Equal(FileFaultKind.Denied, (await Assert.ThrowsAsync<FileFault>(() => Delete("/", (_, _) => throw new InvalidOperationException()))).Kind);
}
