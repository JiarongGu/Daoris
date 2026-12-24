using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>What a service asks of a repository without its files or its index: references, history and objects, and the objects it adds. Inside this process
/// where Hal opens the repository so, and of Git where it does not, or where a call fails there: Git may still read it, and says in its own words why not.
/// For many objects on a share, where the library is slow, Git is asked first. An answer is the same from either, so no caller knows which gave it. Files checked out are <see cref="Checkout"/>'s, and what only Git may change is
/// <see cref="RepositoryChanges"/>'.</summary>
public sealed class RepositoryCalls(GitPrograms git)
{
    // The library opens a repository again for each object. That is nothing on a drive, and on a share many trips to the server: one Git reads any number of
    // objects there in the time the library takes for this many.
    const int Few = 3;

    readonly Dictionary<(string Folder, bool Adds), IRepositoryLease?> open = [];
    readonly Dictionary<string, bool> shares = [];

    public Task<T> AskAsync<T>(string folder, Func<IRepositoryLease, ValueTask<T>> ask, CancellationToken ct) => UseAsync(folder, ask, null, ct);

    /// <summary>For objects to add. Git builds a tree in an index of its own, which it needs a <paramref name="registration"/> to keep in for that moment: a
    /// repository's `.git`, or the folder in it of one checkout.</summary>
    public Task<T> AddAsync<T>(string folder, string registration, Func<IRepositoryLease, ValueTask<T>> add, CancellationToken ct) =>
        UseAsync(folder, add, registration, ct);

    async Task<T> UseAsync<T>(string folder, Func<IRepositoryLease, ValueTask<T>> ask, string? registration, CancellationToken ct)
    {
        if (await OpenAsync(folder, registration is not null, ct) is { } here)
            try { return await ask(here); }
            catch (HalFault error) when (error.Fault == Fault.Other) { ct.ThrowIfCancellationRequested(); }
        return await ask(new GitObjects(git, folder, registration));
    }

    async Task<IRepositoryLease?> OpenAsync(string folder, bool adds, CancellationToken ct)
    {
        if (!open.TryGetValue((folder, adds), out var here))
            open[(folder, adds)] = here = (await git.Hal.OpenRepositoryAsync(folder, git.Deadline, adds, ct)).OrThrow();
        return here;
    }

    /// <summary>Whether Git, asked before the library, answered for a repository on a share. Where it cannot, the library still does.</summary>
    async Task<bool> OnShareAsync(string folder, Func<GitObjects, Task> ask, CancellationToken ct)
    {
        if (!shares.TryGetValue(folder, out var share))
            shares[folder] = share = GitRoot.Share(await GitRoot.ResolveAsync(git.Hal, folder, git.Deadline, ct));
        if (!share) return false;
        try { await ask(new(git, folder, null)); }
        catch (Exception error) when (error is InvalidDataException or IOException or HalFault { Fault: not (Fault.Busy or Fault.TimedOut or Fault.Interrupted) })
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
        return true;
    }

    /// <summary>Every file of a commit. None for more than <paramref name="most"/>.</summary>
    public async Task<IReadOnlyList<(string Path, string Mode, string Id)>?> FilesAsync(string folder, string commit, int most, CancellationToken ct)
    {
        IReadOnlyList<(string, string, string)>? files = null;
        return await OpenAsync(folder, false, ct) is not null && await OnShareAsync(folder, async git => files = await git.FilesAsync(commit, most, ct), ct)
            ? files : await AskAsync(folder, r => r.FilesAsync(commit, most, ct), ct);
    }

    /// <summary>Many blobs, each told once: its content, none for one longer than <paramref name="most"/> bytes, or why it is not here. Git is started once for
    /// all it has to answer, not once for each.</summary>
    public async Task BlobsAsync(string folder, IEnumerable<string> ids, int most, Action<string, byte[]?, string?> each, CancellationToken ct)
    {
        var (wanted, left) = (ids.ToHashSet(), new List<string>());
        var here = await OpenAsync(folder, false, ct);
        if (here is not null && wanted.Count > Few)
            await OnShareAsync(folder, git => git.BlobsAsync([.. wanted], most, (id, content, why) =>
            {
                wanted.Remove(id);
                each(id, content, why);
            }, ct), ct);
        foreach (var id in wanted)
        {
            byte[]? content = null;
            if (here is not null)
                try { content = await here.BlobAsync(id, most, ct); }
                catch (HalFault error) when (error.Fault == Fault.Other)
                {
                    ct.ThrowIfCancellationRequested();
                    left.Add(id);
                    continue;
                }
            if (here is null) left.Add(id);
            else each(id, content, null);
        }
        await new GitObjects(git, folder, null).BlobsAsync(left, most, each, ct);
    }

    /// <summary>The commit a branch of a main checkout stands at, or a <paramref name="commit"/> that is on it.</summary>
    public async Task<string> ResolveAsync(string repository, string branch, string? commit, CancellationToken ct)
    {
        await MainAsync(repository, ct);
        var tip = await TipAsync(repository, branch, ct);
        if (commit is null) return tip;
        if (commit.Length != tip.Length || !commit.All(char.IsAsciiHexDigit) || !await AskAsync(repository, r => r.IsAncestorAsync(commit, tip, ct), ct))
            throw new ArgumentException($"{commit} is not a commit on {branch}");
        return commit.ToLowerInvariant();
    }

    internal Task<string> TipAsync(string repository, string branch, CancellationToken ct) =>
        AskAsync(repository, r => r.CommitAsync($"refs/heads/{branch}", ct), ct);

    /// <summary>The identity of the `.git` of a main checkout, which another one put in its place does not have. A folder without a `.git` of its own is none:
    /// Git would answer for a repository around it, and a linked checkout belongs to another, which the refusal names.</summary>
    internal async Task<string?> MainAsync(string repository, CancellationToken ct)
    {
        var found = (await git.Hal.StatAsync(Folder(repository), git.Deadline, ct)).OrThrow();
        if (found is { Folder: true, Link: false }) return found.Identity;
        var kept = found is { Folder: false, Link: false } ? await KeptAsync(repository, ct) : null;
        throw new ArgumentException($"Expected the main checkout at {repository}" + (kept is null ? "" : $". Its repository is kept at {kept}"));
    }

    // "gitdir: " and the registration of a linked checkout, which is in the repository's `worktrees`, or the repository of any other.
    async Task<string?> KeptAsync(string checkout, CancellationToken ct)
    {
        using var files = (await git.Hal.OpenLeaseAsync(checkout, git.Deadline, cancel: ct)).Required();
        const string prefix = "gitdir: ";
        var link = Encoding.UTF8.GetString(await files.ReadAsync(".git", ct) ?? []).Trim().Replace('\\', '/');
        if (!link.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var at = link[prefix.Length..].Split('/');
        return string.Join('/', at is [.. var repository, "worktrees", _] ? repository : at);
    }

    /// <summary>Where a main checkout keeps its repository.</summary>
    public static string Folder(string repository) => $"{repository.TrimEnd('/')}/.git";

    /// <summary>Whether what is asked in this folder is answered by the `.git` in it, and not by a repository around it.</summary>
    public async Task<bool> OwnsAsync(string folder, CancellationToken ct) =>
        await OpenAsync(folder, false, ct) is not null || await git.TextAsync(folder, ct, "rev-parse", "--show-prefix") == "";

    /// <summary>The commit a line began with, following first parents.</summary>
    public Task<string> BeginningAsync(string repository, string reference, CancellationToken ct) =>
        git.TextAsync(repository, ct, "rev-list", "--first-parent", "--max-parents=0", reference);

    /// <summary>What a commit brings to another since they parted, as one patch, with the id Git gives the same change wherever it is made.</summary>
    public async Task<(string Patch, string Id)> ProposalAsync(string folder, string onto, string commit, CancellationToken ct)
    {
        var patch = await git.TextAsync(folder, ct, "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--full-index", $"{onto}...{commit}", "--");
        return (patch, patch.Length == 0 ? "" : (await git.FeedAsync(folder, patch + "\n", ct, "patch-id", "--stable")).Split(' ')[0]);
    }

    /// <summary>Whether a repository is read here is asked again for the next request: its person can convert it at any time.</summary>
    public void Release()
    {
        foreach (var lease in open.Values) lease?.Dispose();
        open.Clear();
        shares.Clear();
    }
}
