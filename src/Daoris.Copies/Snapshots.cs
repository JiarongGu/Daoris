using Daoris.Kernel;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>A file at a commit: its path, `/` separated, and the id of its content (git's own blob id, free to compare).</summary>
public sealed record SnapshotFile(string Path, string Blob);

/// <summary>What a repository holds at a commit, read in-process and never from a checkout: the one door for a unit that reads files (the map). Each refuses a name that is no commit or blob,
/// and a blob past <see cref="Snapshots.MostText"/> bytes, as a <see cref="CopyRefusedException"/>.</summary>
public interface ISnapshots
{
    /// <summary>The commit the local branch stands at; null where the repository has no such branch.</summary>
    Task<string?> TipAsync(RepoId repo, string line, CancellationToken ct);
    /// <summary>Every file of the commit's tree (a submodule is none) with its blob id.</summary>
    Task<IReadOnlyList<SnapshotFile>> FilesAsync(RepoId repo, string commit, CancellationToken ct);
    /// <summary>A blob's text.</summary>
    Task<string> TextAsync(RepoId repo, string blob, CancellationToken ct);
}

internal static class Snapshots
{
    public const int MostText = 2 * 1024 * 1024;

    public static string? Tip(string folder, string line)
    {
        using var git = SlotGit.OpenTrusted(folder);
        return git.Branches[line]?.Tip?.Sha;
    }

    public static IReadOnlyList<SnapshotFile> Files(string folder, string commit)
    {
        using var git = SlotGit.OpenTrusted(folder);
        var tip = git.Lookup<Commit>(commit) ?? throw CopyWords.Refuse($"'{commit}' names no commit", CopyWords.RefusedRef, ("name", commit));
        var files = new List<SnapshotFile>();
        void Walk(Tree tree)
        {
            foreach (var entry in tree)
                if (entry.Target is Tree inner) Walk(inner);
                else if (entry.TargetType == TreeEntryTargetType.Blob) files.Add(new SnapshotFile(entry.Path, entry.Target.Sha));
        }
        Walk(tip.Tree);
        return files;
    }

    public static string Text(string folder, string blob)
    {
        using var git = SlotGit.OpenTrusted(folder);
        var found = git.Lookup<Blob>(blob) ?? throw CopyWords.Refuse($"'{blob}' names no file content", CopyWords.RefusedRef, ("name", blob));
        return found.Size <= MostText ? found.GetContentText() : throw CopyWords.Refuse($"'{blob}' is over {MostText} bytes", CopyWords.RefusedRef, ("name", blob));
    }
}
