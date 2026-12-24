using System.Text;
using System.Text.RegularExpressions;
using LibGit2Sharp;

namespace Daoris.Hal.Git;

/// <summary>Opened anew for each call, which takes under a millisecond: an open repository keeps its packs mapped, and Windows then lets nobody replace them.</summary>
sealed class GitRepository(string folder, Lock writer) : IRepository
{
    // Past this a comparison is Git's, whose memory is not this process's.
    const long Compared = 64 << 20;
    const string Heads = "refs/heads/";

    static readonly CompareOptions Plain = new() { Similarity = SimilarityOptions.None, IndentHeuristic = true };
    static readonly string Empty = "e69de29bb2d1d6434b8b29ae775ad8c2e48c5391";

    T Use<T>(Func<Repository, T> read)
    {
        using var repository = new Repository(folder);
        return read(repository);
    }

    string Add(Func<Repository, string> write)
    {
        lock (writer) return Use(write);
    }

    static T Known<T>(T? found, string name) where T : class => found ?? throw new InvalidDataException($"{name} is not in this repository.");

    // The library puts a mark in place of what is not UTF-8. Git gives the bytes.
    static string Whole(string text) => text.Contains('\uFFFD') ? throw new InvalidDataException("It holds text that may not be UTF-8.") : text;

    static string Mode(Mode mode) => Convert.ToString((int)mode, 8).PadLeft(6, '0');

    static Commit CommitOf(Repository repository, string id) => Known(repository.Lookup<Commit>(new ObjectId(id)), id);

    static Tree TreeOf(Repository repository, string revision) => revision == "HEAD"
        ? Known(repository.Head.Tip, revision).Tree : Known(repository.Lookup(new ObjectId(revision)), revision).Peel<Tree>();

    public (string? Branch, string? Commit) Head() => Use(repository =>
    {
        var head = Known(repository.Refs.Head, "HEAD");
        var branch = head is SymbolicReference ? Whole(head.TargetIdentifier) : null;
        return (branch?.StartsWith(Heads, StringComparison.Ordinal) == true ? branch[Heads.Length..] : branch,
            head.ResolveToDirectReference()?.TargetIdentifier);
    });

    public string Commit(string reference) => Use(repository => !Reference.IsValidName(reference)
        ? throw new ArgumentException($"{reference} is no name of a reference.")
        : CommitOf(repository, Known(repository.Refs[reference]?.ResolveToDirectReference(), reference).TargetIdentifier).Sha);

    // No reference can have the name of a folder of others.
    public IReadOnlyList<string> References(string under) => Use<IReadOnlyList<string>>(repository =>
    {
        if (Reference.IsValidName(under) && repository.Refs[under] is { } exact)
            return exact.ResolveToDirectReference() is null ? [] : [under];
        return [.. repository.Refs.FromGlob(under + "/*").Where(r => r.ResolveToDirectReference() is not null)
            .Select(r => Whole(r.CanonicalName)).Order(StringComparer.Ordinal)];
    });

    public string Tree(string revision) => Use(repository => TreeOf(repository, revision).Sha);

    public IReadOnlyList<string> LocalKeys() => Use(repository =>
    {
        if (repository.Config.Get<bool>("extensions.worktreeConfig")?.Value == true)
            throw new NotSupportedException("Git must include the checkout's own configuration.");
        return repository.Config.Where(entry => entry.Level == ConfigurationLevel.Local).Select(entry => entry.Key).ToArray();
    });

    static string? Base(Repository repository, string one, string other) =>
        repository.ObjectDatabase.FindMergeBase(CommitOf(repository, one), CommitOf(repository, other))?.Sha;

    public bool IsAncestor(string earlier, string later) => Use(repository => Base(repository, earlier, later) == CommitOf(repository, earlier).Sha);

    public string? MergeBase(string one, string other) => Use(repository => Base(repository, one, other));

    public (string Path, string Mode, string Id)? Entry(string revision, string path) => Use(repository =>
        TreeOf(repository, revision)[path] is { } entry ? (path, Mode(entry.Mode), entry.Target.Sha) : default((string, string, string)?));

    public IReadOnlyList<(string Path, string Mode, string Id)>? Files(string revision, int most, CancellationToken ct) => Use(repository =>
    {
        var files = new List<(string, string, string)>();
        bool Walk(Tree tree, string at)
        {
            foreach (var entry in tree)
            {
                ct.ThrowIfCancellationRequested();
                var path = at + Whole(entry.Name);
                if (entry.TargetType == TreeEntryTargetType.Tree)
                {
                    if (!Walk((Tree)entry.Target, path + "/")) return false;
                }
                else if (files.Count == most) return false;
                else files.Add((path, Mode(entry.Mode), entry.Target.Sha));
            }
            return true;
        }
        return Walk(TreeOf(repository, revision), "") ? files : null;
    });

    public byte[]? Blob(string id, int most) => Use(repository =>
    {
        var blob = Known(repository.Lookup<Blob>(new ObjectId(id)), id);
        if (blob.Size > most) return null;
        var content = new byte[blob.Size];
        using var stream = blob.GetContentStream();
        stream.ReadExactly(content);
        return content;
    });

    static void Measure(Repository repository, TreeChanges changes, CancellationToken ct)
    {
        long total = 0;
        foreach (var change in changes)
        {
            ct.ThrowIfCancellationRequested();
            // Git reports two sides when an ordinary file becomes a link or submodule.
            // libgit2's single delta can omit both texts. An executable-bit change is still a file.
            if (change.OldMode != LibGit2Sharp.Mode.Nonexistent && change.Mode != LibGit2Sharp.Mode.Nonexistent
                && ((int)change.OldMode >> 12) != ((int)change.Mode >> 12))
                throw new NotSupportedException("Git must compare the two file kinds.");
            foreach (var (id, mode) in new[] { (change.OldOid, change.OldMode), (change.Oid, change.Mode) })
                if (mode is not (LibGit2Sharp.Mode.Nonexistent or LibGit2Sharp.Mode.GitLink))
                    total += repository.ObjectDatabase.RetrieveObjectMetadata(id).Size;
        }
        if (total > Compared) throw new InvalidDataException($"{total} bytes are more than this process compares.");
    }

    public IReadOnlyList<(string Path, int? Added, int? Removed)> Changes(string from, string to, bool counted, CancellationToken ct) =>
        Use<IReadOnlyList<(string, int?, int?)>>(repository =>
        {
            var (before, after) = (TreeOf(repository, from), TreeOf(repository, to));
            using var changes = repository.Diff.Compare<TreeChanges>(before, after, Plain);
            if (!counted) return [.. changes.Select(c => (Whole(c.Path), default(int?), default(int?)))];
            Measure(repository, changes, ct);
            using var lines = repository.Diff.Compare<PatchStats>(before, after, Plain);
            return [.. changes.Select(c =>
            {
                var count = lines[c.Path];
                // Two texts that differ differ in a line. An absent side is an empty one.
                static string Side(ObjectId id, Mode mode) => mode == LibGit2Sharp.Mode.Nonexistent ? Empty : id.Sha;
                var binary = count.LinesAdded + count.LinesDeleted == 0 && Side(c.OldOid, c.OldMode) != Side(c.Oid, c.Mode);
                return (Whole(c.Path), binary ? default(int?) : count.LinesAdded, binary ? default(int?) : count.LinesDeleted);
            })];
        });

    public byte[] Patch(string from, string to, string path) => Use(repository =>
    {
        var (before, after) = (TreeOf(repository, from), TreeOf(repository, to));
        // The path is a name, never a pattern, and one that did not change is no fault.
        var named = new ExplicitPathsOptions { ShouldFailOnUnmatchedPath = false };
        using var changes = repository.Diff.Compare<TreeChanges>(before, after, [path], named, Plain);
        Measure(repository, changes, CancellationToken.None);
        using var patch = repository.Diff.Compare<Patch>(before, after, [path], named, Plain);
        return Encoding.UTF8.GetBytes(string.Concat(patch.Select(change => Written(Whole(change.Patch)))));
    });

    // The library names two sides where there is no line to show, and leaves off the tab that ends a name with a space.
    static string Written(string patch)
    {
        var lines = patch.IndexOf("\n@@ ", StringComparison.Ordinal);
        var sides = patch.IndexOf("\n--- ", StringComparison.Ordinal);
        var head = lines >= 0 ? patch[..lines] : sides >= 0 ? patch[..(sides + 1)] : patch;
        return Regex.Replace(head, @"(?m)^(---|\+\+\+) .* .*$", "$0\t") + (lines < 0 ? "" : patch[lines..]);
    }

    public string AddBlob(ReadOnlyMemory<byte> content) => Add(repository =>
    {
        using var stream = new MemoryStream(content.ToArray(), writable: false);
        return repository.ObjectDatabase.CreateBlob(stream).Sha;
    });

    public string AddTree(string? basis, IReadOnlyList<(string Path, string? Mode, string? Id)> entries) => Add(repository =>
    {
        var tree = basis is null ? new TreeDefinition() : TreeDefinition.From(TreeOf(repository, basis));
        foreach (var (path, mode, id) in entries)
            if (mode is null || id is null) tree.Remove(path);
            else
            {
                // update-index --add refuses a file/directory collision. TreeDefinition would replace the other entry.
                for (var i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
                    if (tree[path[..i]] is { TargetType: not TreeEntryTargetType.Tree })
                        throw new NotSupportedException($"A file is in the way of {path}.");
                if (tree[path] is { TargetType: TreeEntryTargetType.Tree })
                    throw new NotSupportedException($"A directory is in the way of {path}.");
                tree.Add(path, new ObjectId(id), (Mode)Convert.ToInt32(mode, 8));
            }
        return repository.ObjectDatabase.CreateTree(tree).Sha;
    });

    public string AddCommit(string tree, IReadOnlyList<string> parents, string message, (string Name, string Email, DateTimeOffset At) by) => Add(repository =>
    {
        var signature = new Signature(by.Name, by.Email, by.At);
        return repository.ObjectDatabase.CreateCommit(signature, signature, message, TreeOf(repository, tree),
            parents.Select(id => CommitOf(repository, id)), prettifyMessage: true).Sha;
    });
}
