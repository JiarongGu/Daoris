using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>A folder that leads to another one. What it leads to is a person's repository, so nothing that takes the link may take what is behind it.</summary>
public sealed class LinkingTests : IDisposable
{
    readonly Scratch scratch = new("link ");
    readonly IFiles files = new SystemFiles();

    public void Dispose() => scratch.Dispose();

    async Task<(FilePath Link, FilePath Real)> MakeAsync()
    {
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var (link, real) = (root / "home" / "it's 链接", root / "仓库 one");
        await files.CreateFolderAsync(real / "sub");
        await files.CreateFolderAsync(link.Parent!.Value);
        await files.WriteWholeAsync(real / "sub" / "kept", "kept"u8.ToArray());
        await files.LinkFolderAsync(link, real);
        return (link, real);
    }

    static async Task<string?> Text(IFiles files, FilePath path) => await files.ReadAsync(path) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : null;

    static bool Closed(FilePath folder)
    {
        Debug.Assert(OperatingSystem.IsWindows());
        foreach (FileSystemAccessRule rule in new DirectoryInfo(folder.Text).GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (rule.AccessControlType == AccessControlType.Deny && rule.FileSystemRights.HasFlag(FileSystemRights.ListDirectory)) return true;
        return false;
    }

    [Fact]
    public async Task A_path_through_a_link_reaches_the_folder_and_nobody_may_list_it_there()
    {
        var (link, real) = await MakeAsync();
        Assert.Equal((true, real), ((await files.StatAsync(link))!.Value.Link, (await files.StatAsync(link))!.Value.Resolved));
        Assert.True((await files.ListAsync(link.Parent!.Value).SingleAsync()).Link);
        Assert.Equal(real / "sub", (await files.StatAsync(link / "sub"))!.Value.Resolved);
        await files.WriteWholeAsync(link / "sub" / "new", "new"u8.ToArray());
        Assert.Equal("new", await Text(files, real / "sub" / "new"));
        // Read from the rules: a session with a backup right in use, as Git Bash of an administrator is, lists whatever they say.
        Assert.Equal((true, false), (Closed(link), Closed(real)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_delete_or_a_move_takes_the_link_and_leaves_the_folder(bool tree)
    {
        var (link, real) = await MakeAsync();
        var moved = link.Parent!.Value / "moved";
        await files.MoveAsync(link, moved);
        Assert.Equal(real, (await files.StatAsync(moved))!.Value.Resolved);
        await files.DeleteAsync(tree ? link.Parent!.Value : moved, tree);
        Assert.Null(await files.StatAsync(moved));
        Assert.Equal("kept", await Text(files, real / "sub" / "kept"));
    }

    [Fact]
    public async Task What_cannot_be_a_link_is_refused_and_leaves_nothing()
    {
        var (link, real) = await MakeAsync();
        var home = link.Parent!.Value;
        await FilesChecks.Refused(FileFaultKind.Taken, () => files.LinkFolderAsync(link, real / "sub"));
        Assert.Equal(real, (await files.StatAsync(link))!.Value.Resolved);
        await FilesChecks.Refused(FileFaultKind.Taken, () => files.LinkFolderAsync(home / "file", real / "sub" / "kept"));
        await FilesChecks.Refused(FileFaultKind.NotFound, () => files.LinkFolderAsync(home / "gone", real / "gone"));
        // Windows follows a link on a drive to this machine's drives alone, and this name leads to a share.
        var share = FilePath.Parse($"//localhost/{real.Text[0]}${real.Text[2..]}");
        if (await files.StatAsync(share) is not null)
        {
            await FilesChecks.Refused(FileFaultKind.Other, () => files.LinkFolderAsync(home / "share", share));
            // A link kept on a share is followed by its server, whose drives are others.
            await FilesChecks.Refused(FileFaultKind.Other, () => files.LinkFolderAsync(share.Parent!.Value / "kept there", real));
        }
        Assert.Equal(1, await files.ListAsync(home).CountAsync());
    }
}
