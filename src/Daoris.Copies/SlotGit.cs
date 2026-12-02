using System.Security.Cryptography;
using System.Text;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>Every local git act of a slot, through the library in-process: no program starts and no hook runs. A repository the
/// library cannot be trusted with is refused first; a library fault leaves as a refusal, never as its own exception.</summary>
static class SlotGit
{
    public const string LockReason = "daoris lease";
    const string SaveRefs = "refs/daoris/saves/";
    const string BranchLine = "branch: ";
    static readonly CheckoutOptions Force = new() { CheckoutModifiers = CheckoutModifiers.Force };

    /// <summary>Runs a library act and turns any fault into the contract's refusal.</summary>
    public static T Guard<T>(Func<T> act)
    {
        try { return act(); }
        catch (Exception e) when (e is not (OperationCanceledException or CopyRefusedException))
        {
            throw CopyWords.Refuse($"git would not do that: {e.Message}", CopyWords.RefusedGit);
        }
    }

    /// <summary>A repository, the main checkout or a slot, opened only where the library can be trusted with it (`LandingProof.Refusal`); else refused with why.</summary>
    internal static Repository OpenTrusted(string path)
    {
        var repo = new Repository(path);
        if (LandingProof.Refusal(repo) is { } why)
        {
            repo.Dispose();
            throw CopyWords.Refuse($"this repository cannot be handled safely: {why}", CopyWords.RefusedRepository, ("reason", why));
        }
        return repo;
    }

    internal static Commit Resolve(Repository repo, string spec) =>
        repo.Lookup<Commit>($"{spec}^{{commit}}") ?? throw CopyWords.Refuse($"'{spec}' names no commit", CopyWords.RefusedRef, ("name", spec));

    /// <summary>The files git does not keep that the repository says every copy needs (`copies.carry` in `daoris.json` at the main
    /// checkout's head; a check's private list, say), copied from the main checkout. A path is carried only inside the repository, through no
    /// link on either side, where the slot's own rules ignore it and the slot tracks nothing at it, so a carried file is never a change to save
    /// or land. One the main checkout lacks, or that cannot be read or written, is skipped: a check that needs it says so itself.</summary>
    public static void Carry(string mainPath, string slotPath) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        var declared = (main.Head.Tip?["daoris.json"]?.Target as Blob)?.GetContentText();
        if (declared is null) return 0;
        List<string> paths;
        try { paths = [.. (System.Text.Json.Nodes.JsonNode.Parse(declared)?["copies"]?["carry"]?.AsArray() ?? []).Select(n => n?.GetValue<string>()).OfType<string>()]; }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException) { return 0; }
        var root = Path.GetFullPath(main.Info.WorkingDirectory);
        using var slot = new Repository(slotPath);
        foreach (var path in paths)
        {
            var from = Path.GetFullPath(Path.Combine(root, path));
            var relative = Path.GetRelativePath(root, from).Replace('\\', '/');
            if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative)) continue;
            if (ThroughLink(root, relative) || ThroughLink(slotPath, relative) || !File.Exists(from)) continue;
            if (!slot.Ignore.IsPathIgnored(relative) || slot.Index[relative] is not null) continue;
            var to = Path.Combine(slotPath, relative);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(from, to, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return 0;
    });

    /// <summary>Whether a link (junction or symbolic link) stands anywhere on the path from the root to the file.</summary>
    static bool ThroughLink(string root, string relative)
    {
        var at = root;
        foreach (var part in relative.Split('/'))
        {
            at = Path.Combine(at, part);
            if (!Path.Exists(at)) return false;
            if (File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint)) return true;
        }
        return false;
    }

    /// <summary>A worktree of the repository at a fixed path, detached at the base.</summary>
    public static void Make(string mainPath, string name, string path, string baseSpec) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        var tip = Resolve(main, baseSpec);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        main.Worktrees.Add(tip.Sha, name, path, false);
        using var slot = new Repository(path);
        Commands.Checkout(slot, slot.Lookup<Commit>(tip.Sha), Force);   // detached, whatever the library made for the name
        if (main.Branches[name] is { } made && made.Tip.Sha == tip.Sha) main.Branches.Remove(made);
        return 0;
    });

    /// <summary>`switch -C branch base` in place: files that differ are rewritten, ignored files stay.</summary>
    public static string? Switch(string slotPath, string branch, string baseSpec, DateTimeOffset now) => Guard(() =>
    {
        using var slot = new Repository(slotPath);
        var tip = Resolve(slot, baseSpec);
        // Commits an existing branch holds that the base does not reach are pinned (a save with no file changes) before it is remade.
        var pinned = slot.Branches[branch]?.Tip is { } old && slot.ObjectDatabase.FindMergeBase(old, tip)?.Sha != old.Sha
            ? WriteSave(slot, old.Tree, old, branch, now) : null;
        Commands.Checkout(slot, tip, Force);
        Commands.Checkout(slot, slot.Branches.Add(branch, tip, true));
        return pinned;
    });

    static string WriteSave(Repository repo, Tree tree, Commit parent, string branch, DateTimeOffset now)
    {
        var signature = new Signature("Daoris", "daoris@daoris.invalid", now);
        var commit = repo.ObjectDatabase.CreateCommit(signature, signature, $"daoris save\n\n{BranchLine}{branch}\n", tree, [parent], false);
        var id = Guid.NewGuid().ToString("N");
        repo.Refs.Add(SaveRefs + id, commit.Id);
        return id;
    }

    public static void Lock(string mainPath, string name, string reason) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        if (main.Worktrees[name] is { IsLocked: false } worktree) worktree.Lock(reason);
        return 0;
    });

    public static void Unlock(string mainPath, string name) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        if (main.Worktrees[name] is { IsLocked: true } worktree && worktree.LockReason == LockReason) worktree.Unlock();   // only our own lock
        return 0;
    });

    /// <summary>The names of the worktrees the repository has registered.</summary>
    public static IReadOnlyList<string> Registered(string mainPath) => Guard<IReadOnlyList<string>>(() =>
    {
        using var main = OpenTrusted(mainPath);   // the collection's own enumerator faults on some layouts: read the registry folder
        var registry = Path.Combine(main.Info.Path, "worktrees");
        return Directory.Exists(registry) ? Directory.GetDirectories(registry).Select(d => Path.GetFileName(d)).ToList() : [];
    });

    /// <summary>Forgets a worktree whose folder is gone, locked or not (git's own prune, done here: the library's leaves it standing).
    /// A worktree whose folder still exists is never forgotten.</summary>
    public static void Prune(string mainPath, string name, string slotPath) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        var entry = Path.Combine(main.Info.Path, "worktrees", name);
        if (!Directory.Exists(slotPath) && Directory.Exists(entry) && PointsAt(entry, slotPath) && !LockedByOther(entry)) SlotFiles.Remove(entry);
        return 0;
    });

    /// <summary>A folder is a slot of this repository only if its `.git` file points into this repository's `worktrees/` and that
    /// entry's `gitdir` points back at the folder.</summary>
    public static bool IsOurs(string mainPath, string slotPath) => Guard(() =>
    {
        var dotGit = Path.Combine(slotPath, ".git");
        if (!File.Exists(dotGit) || !File.ReadAllText(dotGit).Trim().StartsWith("gitdir:", StringComparison.Ordinal)) return false;
        var entry = Path.GetFullPath(File.ReadAllText(dotGit).Trim()[7..].Trim(), slotPath).TrimEnd('\\', '/');
        using var main = OpenTrusted(mainPath);
        return SamePath(Path.GetDirectoryName(entry)!, Path.Combine(main.Info.Path, "worktrees")) && PointsAt(entry, slotPath);
    });

    static bool PointsAt(string entry, string slotPath)
    {
        var back = Path.Combine(entry, "gitdir");
        return File.Exists(back) && SamePath(Path.GetFullPath(File.ReadAllText(back).Trim(), entry), Path.Combine(slotPath, ".git"));
    }

    static bool LockedByOther(string entry) =>
        File.Exists(Path.Combine(entry, "locked")) && File.ReadAllText(Path.Combine(entry, "locked")).Trim() != LockReason;

    static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Pins the head under a save ref and commits every tracked change and every untracked file not ignored, through a tree
    /// built apart from the slot's own index (which, with the files, stays untouched). Returns the save's id, or null when nothing is
    /// unsaved and <paramref name="always"/> is false. Refuses an open operation, a link or a nested repository, with the reason.</summary>
    public static string? Save(string slotPath, bool always, DateTimeOffset now) => Guard(() =>
    {
        using var slot = new Repository(slotPath);
        if (LandingProof.Refusal(slot) is { } why)
            throw CopyWords.Refuse($"this repository cannot be handled safely: {why}", CopyWords.RefusedRepository, ("reason", why));
        var operation = Operation(slot);
        if (operation is not null) throw CopyWords.Refuse($"a {operation} is open in the copy", CopyWords.RefusedOperation, ("operation", operation));
        if (SlotFiles.Unsavable(slotPath, path => slot.Ignore.IsPathIgnored(path)) is { } refused) throw refused;

        var head = slot.Head.Tip;
        var changed = slot.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true, IncludeIgnored = false })
            .Where(e => e.State is not (FileStatus.Unaltered or FileStatus.Ignored)).Select(e => e.FilePath).ToList();
        if (changed.Count == 0 && !always) return null;

        var tree = TreeDefinition.From(head.Tree);
        foreach (var path in changed)
        {
            var full = Path.Combine(slotPath, path);
            if (!File.Exists(full)) { tree.Remove(path); continue; }
            using var stream = File.OpenRead(full);
            var mode = head.Tree[path]?.Mode == Mode.ExecutableFile ? Mode.ExecutableFile : Mode.NonExecutableFile;
            tree.Add(path, slot.ObjectDatabase.CreateBlob(stream), mode);
        }
        var branch = slot.Info.IsHeadDetached ? "saved" : slot.Head.FriendlyName;
        return WriteSave(slot, slot.ObjectDatabase.CreateTree(tree), head, branch, now);
    });

    /// <summary>The builder's `commit`: every tracked change, deletion and untracked file not ignored, committed on the slot's branch with the message as written,
    /// its author the repository's own `user.name` and `user.email`. Refuses what Save refuses, a slot off its branch, an author git does not know and a change that
    /// holds nothing, each before the index is touched.</summary>
    public static string Commit(string slotPath, string branch, string message, DateTimeOffset now) => Guard(() =>
    {
        using var slot = OpenTrusted(slotPath);
        if (slot.Info.IsHeadDetached || slot.Head.FriendlyName != branch) throw CopyWords.Refuse($"The copy is not on its branch {branch}, so nothing was committed.", CopyWords.RefusedBranch);
        if (Operation(slot) is { } operation) throw CopyWords.Refuse($"a {operation} is open in the copy", CopyWords.RefusedOperation, ("operation", operation));
        if (SlotFiles.Unsavable(slotPath, path => slot.Ignore.IsPathIgnored(path)) is { } refused) throw refused;
        var author = slot.Config.BuildSignature(now) ?? throw CopyWords.Refuse("Git knows no author here: set user.name and user.email.", CopyWords.RefusedAuthor);
        if (!slot.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true }).Any(e => e.State is not (FileStatus.Unaltered or FileStatus.Ignored)))
            throw CopyWords.Refuse("Nothing changed in the copy, so there is nothing to commit.", CopyWords.RefusedEmpty);
        Commands.Stage(slot, "*");
        return slot.Commit(message, author, author).Sha;
    });

    /// <summary>The slot back to its head with nothing of the last holder left: tracked changes discarded, untracked files removed
    /// (ignored files stay), the head detached so a branch can be made again elsewhere. Only after a save.</summary>
    public static void Clean(string slotPath) => Guard(() =>
    {
        using var slot = new Repository(slotPath);
        slot.Reset(ResetMode.Hard);
        Commands.Checkout(slot, slot.Head.Tip, Force);
        foreach (var entry in slot.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true }).Untracked)
        {
            var file = Path.Combine(slotPath, entry.FilePath);
            if (!File.Exists(file) || new FileInfo(file).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
            for (var dir = Path.GetDirectoryName(file); dir is not null && dir.Length > slotPath.Length && !Directory.EnumerateFileSystemEntries(dir).Any(); dir = Path.GetDirectoryName(dir))
                Directory.Delete(dir);
        }
        return 0;
    });

    /// <summary>The commit a slot's checkout stands on.</summary>
    public static string HeadOf(string slotPath) => Guard(() =>
    {
        using var slot = new Repository(slotPath);
        return slot.Head.Tip.Sha;
    });

    /// <summary>The branch and the head a save holds.</summary>
    public static (string Branch, string Head) ReadSave(string mainPath, string id) => Guard(() =>
    {
        using var main = OpenTrusted(mainPath);
        if (main.Lookup<Commit>(SaveRefs + id) is not { Parents: var parents } save || parents.Count() != 1)
            throw CopyWords.Refuse($"no save {id}", CopyWords.RefusedSave);
        var line = save.Message.Split('\n').FirstOrDefault(l => l.StartsWith(BranchLine, StringComparison.Ordinal));
        return (line is null ? "restored" : line[BranchLine.Length..].Trim(), parents.Single().Sha);
    });

    /// <summary>Writes a save's files over its head in a slot switched to that head, then proves head and every file by hash. A
    /// mismatch is a refusal; the caller discards what was written.</summary>
    public static void Restore(string slotPath, string mainPath, string id) => Guard(() =>
    {
        string head;
        using (var main = OpenTrusted(mainPath))
            head = main.Lookup<Commit>(SaveRefs + id)?.Parents.Single().Sha ?? throw CopyWords.Refuse($"no save {id}", CopyWords.RefusedSave);
        using var slot = new Repository(slotPath);
        var save = slot.Lookup<Commit>(SaveRefs + id)!;
        var changes = slot.Diff.Compare<TreeChanges>(save.Parents.Single().Tree, save.Tree).ToList();
        foreach (var change in changes)
        {
            var file = Path.Combine(slotPath, change.Path);
            if (change.Status == ChangeKind.Deleted) { File.Delete(file); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var content = slot.Lookup<Blob>(change.Oid).GetContentStream();
            using var target = File.Create(file);
            content.CopyTo(target);
        }
        var mismatch = slot.Head.Tip.Sha != head
            ? "head"
            : changes.FirstOrDefault(c => c.Status == ChangeKind.Deleted ? File.Exists(Path.Combine(slotPath, c.Path)) : BlobId(File.ReadAllBytes(Path.Combine(slotPath, c.Path))) != c.Oid.Sha)?.Path;
        if (mismatch is not null) throw CopyWords.Refuse($"the restored copy differs from the save at {mismatch}", CopyWords.RefusedRestore);
        return 0;
    });

    /// <summary>The name of the operation a slot has open (its merge, rebase, cherry-pick, revert or bisect), or null.</summary>
    static string? Operation(Repository slot) => slot.Info.CurrentOperation switch
    {
        CurrentOperation.None => slot.Index.Conflicts.Any() ? "conflict" : null,
        CurrentOperation.Merge => "merge",
        CurrentOperation.Revert or CurrentOperation.RevertSequence => "revert",
        CurrentOperation.CherryPick or CurrentOperation.CherryPickSequence => "cherry-pick",
        CurrentOperation.Bisect => "bisect",
        CurrentOperation.Rebase or CurrentOperation.RebaseInteractive or CurrentOperation.RebaseMerge => "rebase",
        var other => other.ToString().ToLowerInvariant(),
    };

    /// <summary>The id git gives these bytes as a blob.</summary>
    static string BlobId(byte[] data)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes($"blob {data.Length}\0"));
        hash.AppendData(data);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
