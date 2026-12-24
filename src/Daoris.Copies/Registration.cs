using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>What binds a checkout to the repository it came from and to this reservation: its `.git`, the registration that `.git` names, the way back from
/// there and the lock's reason. All of them are files, read as files, so what Git would make of a changed one is never asked.</summary>
sealed class Registration(Folders folders)
{
    internal static string Of(CopyLease copy) => $"{RepositoryCalls.Folder(copy.Repository)}/worktrees/{copy.Id}";
    internal static string Reason(CopyLease copy) => $"daoris/{copy.Id}";

    // Beside the checkout and one for each: it is made and goes with that checkout, and is in nobody's way inside it.
    static string Link(CopyLease copy) => $"{copy.Path}.repository";

    /// <summary>The way up and down from one folder to another, null where they share no root. Both are named by where they really are:
    /// only from there does `..` lead to the same place on every system.</summary>
    static string? Way(string? from, string? to)
    {
        if (from is null || to is null) return null;
        // A drive, or the server and the share.
        static int Root(string path) => path.StartsWith("//", StringComparison.Ordinal) ? 4 : 1;
        var (here, there) = (from.Split('/'), to.Split('/'));
        var same = here.Zip(there).TakeWhile(names => names.First == names.Second).Count();
        return Root(from) != Root(to) || same < Root(from) ? null
            : string.Concat(Enumerable.Repeat("../", here.Length - same)) + string.Join('/', there[same..]);
    }

    /// <summary>Whether every system's Git can be led from the checkout to its repository. No `..` leads to another drive, so there a link beside the
    /// checkout does. Where this system makes none, as to a share, the checkout stays as this system's Git makes it.</summary>
    public async Task<bool> ReachesAsync(CopyLease copy, CancellationToken ct)
    {
        var git = RepositoryCalls.Folder(copy.Repository);
        return Way((await folders.StatAsync(Folders.Parent(copy.Path), ct))?.Resolved, (await folders.StatAsync(git, ct))?.Resolved) is not null
            || await folders.LinkAsync(Link(copy), git, ct);
    }

    /// <summary>How the checkout names its registration for every system: straight, or through its link while that leads to this very registration.
    /// Git goes on from where a link leads, so nothing after the first look depends on it.</summary>
    async Task<string?> WayAsync(CopyLease copy, FileEntry? checkout, FileEntry? registration, CancellationToken ct) =>
        Way(checkout?.Resolved, registration?.Resolved) is { } way ? way
        : registration?.Resolved is { } there && (await folders.StatAsync($"{Link(copy)}/worktrees/{copy.Id}", ct))?.Resolved == there
            ? $"../{copy.Id}.repository/worktrees/{copy.Id}" : null;

    /// <summary>Whether one clock dates the checkout's files and its index, which Git keeps in the registration. A share has the clock of its server.</summary>
    public async Task<bool> OneClockAsync(CopyLease copy, CancellationToken ct)
    {
        static string Server(FileEntry? at) => at?.Resolved is { } path && path.StartsWith("//", StringComparison.Ordinal) ? path.Split('/')[2] : "";
        return Server(await folders.StatAsync(Folders.Parent(copy.Path), ct)).Equals(Server(await folders.StatAsync(Of(copy), ct)), StringComparison.OrdinalIgnoreCase);
    }

    // Git of WSL cannot follow a drive letter, and Git's own setting for relative links marks the whole repository with a format that
    // an older Git refuses. So only the checkout's side is written here, which every Git reads. The registration keeps the path Git
    // gave it. A checkout can be returned with either link, so stopping before this write loses nothing.
    public async Task<string> ShareAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        using var work = await folders.OpenAsync(copy.Path, ct, write: true);
        if (await WayAsync(copy, await work.StatAsync(""), await folders.StatAsync(Of(copy), ct), ct) is not { } way) return identity;
        await work.WriteWholeAsync(".git", Encoding.UTF8.GetBytes($"gitdir: {way}\n"), ct);
        return await VerifyAsync(copy, identity, ct);
    }

    async Task<string> ReadAsync(ILease lease, string file, CancellationToken ct)
    {
        var text = Encoding.UTF8.GetString(await lease.ReadAsync(file, ct) ?? []).TrimEnd('\r', '\n');
        return file == "locked" ? text : folders.Portable(text);
    }

    // Git can write the physical name of a linked home. The parent still resolves after the checkout
    // has moved aside or been removed, when we must verify the same registration to release it.
    async Task<bool> PointsBackAsync(ILease admin, CopyLease copy, CancellationToken ct)
    {
        var target = await ReadAsync(admin, "gitdir", ct);
        return target == $"{copy.Path}/.git" ||
            (await folders.StatAsync(Folders.Parent(copy.Path), ct))?.Resolved is { } actual && target == $"{actual}/{copy.Id}/.git";
    }

    static async Task CheckLockAsync(CopyLease copy, ILease admin)
    {
        if (await admin.StatAsync("index.lock") is not null) throw new IOException($"Git lock at {Of(copy)}/index.lock");
    }

    // Deinit empties the checkout but leaves the submodule's object database in the registration.
    static async Task CheckModulesAsync(CopyLease copy, ILease admin)
    {
        if (await admin.StatAsync("modules") is { Folder: true })
            throw new IOException($"A save cannot keep submodule commits in {Of(copy)}/modules");
    }

    public async Task CheckModulesAsync(CopyLease copy, CancellationToken ct)
    {
        using var admin = await folders.OpenAsync(Of(copy), ct);
        await CheckModulesAsync(copy, admin);
    }

    /// <summary>The registration and the checkout must point at each other. The lock binds them to this reservation. Gives the checkout's identity.</summary>
    public async Task<string> VerifyAsync(CopyLease copy, string? expected, CancellationToken ct, bool aside = false)
    {
        var path = aside ? Folders.Trash(copy) : copy.Path;
        using var work = await folders.OpenAsync(path, ct);
        using var admin = await folders.OpenAsync(Of(copy), ct);
        if (await work.StatAsync("") is not { Link: false, Identity: { } id } folder || expected is not null && id != expected ||
            await admin.StatAsync("") is not { Link: false } registered ||
            await work.StatAsync(".git") is not { Link: false, Folder: false } ||
            // Git writes where a mapped drive letter or a link leads, whatever name the repository was chosen by.
            await ReadAsync(work, ".git", ct) is var home && home != $"gitdir: {Of(copy)}" && home != $"gitdir: {registered.Resolved}" &&
                (await WayAsync(copy, folder, registered, ct) is not { } way || home != $"gitdir: {way}") ||
            !await PointsBackAsync(admin, copy, ct) ||
            await ReadAsync(admin, "locked", ct) != Reason(copy))
            throw new IOException($"Checkout identity changed at {path}");
        await CheckLockAsync(copy, admin);
        if (aside) await CheckModulesAsync(copy, admin);
        return id;
    }

    /// <summary>Whether the registration of a checkout that is gone still stands, and is locked. One that is another's, or whose checkout stands, is refused.</summary>
    public async Task<(bool Standing, bool Locked)> LeftAsync(CopyLease copy, CancellationToken ct)
    {
        if (!await folders.PresentAsync(Of(copy), ct)) return (false, false);
        using var admin = await folders.OpenAsync(Of(copy), ct);
        await CheckModulesAsync(copy, admin);
        var reason = await ReadAsync(admin, "locked", ct);
        await CheckLockAsync(copy, admin);
        if (!await PointsBackAsync(admin, copy, ct) || reason != "" && reason != Reason(copy) || await folders.PresentAsync(copy.Path, ct))
            throw new IOException($"Different registration at {copy.Path}");
        return (true, reason != "");
    }

    /// <summary>The link leaves by itself. What it leads to is the repository.</summary>
    public Task ForgetLinkAsync(CopyLease copy, CancellationToken ct) => folders.RemoveAsync(Link(copy), ct);
}
