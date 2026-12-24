using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>The directory each occupant is given, known by the identity its file system gives it. A room for plain work is this and nothing more, so it needs
/// neither a repository nor an installed Git. A checkout is one with a registration (<see cref="Registration"/>).</summary>
/// <param name="portable">How this system's separators read in what a person or Git's own files name.</param>
sealed class Folders(HalClient hal, RecordWrites writes, Func<string, string> portable)
{
    public Func<string, string> Portable => portable;

    public static string Trash(CopyLease copy) => $"{copy.Path}.trash";
    internal static string Parent(string path) => path[..path.LastIndexOf('/')];

    public async Task<ILease> OpenAsync(string folder, CancellationToken ct, bool write = false) =>
        (await hal.OpenLeaseAsync(folder, writes.Deadline, write, ct)).Required();

    public async Task<FileEntry?> StatAsync(string path, CancellationToken ct) => (await hal.StatAsync(path, writes.Deadline, ct)).OrThrow();

    public async Task<bool> PresentAsync(string path, CancellationToken ct) => await StatAsync(path, ct) is not null;

    public async Task CreateAsync(string path, CancellationToken ct) => (await hal.CreateFolderAsync(path, writes.Deadline, ct)).Check();

    /// <summary>Makes a folder that leads to another. False where this system, or the volume, keeps none.</summary>
    public async Task<bool> LinkAsync(string path, string folder, CancellationToken ct)
    {
        var made = await hal.LinkFolderAsync(path, folder, writes.Deadline, ct);
        if (made.Fault == Fault.Other) return false;
        made.Check();
        return true;
    }

    public async Task<string> MakeAsync(string path, CancellationToken ct)
    {
        await CreateAsync(path, ct);
        return await IdentityAsync(path, null, ct);
    }

    public async Task<string> IdentityAsync(string path, string? expected, CancellationToken ct)
    {
        using var files = await OpenAsync(path, ct);
        return (await files.StatAsync(""))?.Identity is { } found && (expected is null || found == expected) ? found
            : throw new IOException($"A different folder is at {path}");
    }

    public async Task MoveAsideAsync(CopyLease copy, CancellationToken ct) => (await hal.MoveAsync(copy.Path, Trash(copy), writes.Deadline, ct)).Check();

    /// <summary>The tree moved aside, bound to its identity, in one pass.</summary>
    public async Task DeleteAsync(CopyLease copy, string identity, CancellationToken ct) =>
        (await hal.DeleteAsync(Trash(copy), writes.Deadline, recursive: true, cancel: ct, identity: identity)).Check();

    /// <summary>A file or a link as itself, never a tree: a folder that holds anything, standing there instead, is refused.</summary>
    public async Task RemoveAsync(string path, CancellationToken ct) => (await hal.DeleteAsync(path, writes.Deadline, cancel: ct)).Check();
}
