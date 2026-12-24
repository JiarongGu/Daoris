namespace Daoris.Hal;

/// <summary>Git repositories read inside this process, and objects added to them, without starting Git. A platform has them only where they are read from the
/// same files its <see cref="IFiles"/> and a Git started by its <see cref="IProcesses"/> see. One that puts other files behind its paths has none, and
/// everything is asked of Git.</summary>
public interface IRepositories
{
    /// <summary>The repository, or the linked checkout of one, whose `.git` is in this very folder: never one around it, and whoever owns it. Refuses, with
    /// the reason, one that is read otherwise here than by Git, before anything is answered from it.</summary>
    IRepository Open(FilePath folder);
}

/// <summary>Each call looks at the repository as it is then, and leaves no file of it open. An id is given and answered whole, and a revision is the id of a
/// commit or a tree, or `HEAD`. A mode is written as Git writes it (`100644`). A call that cannot answer as Git would throws. No reference, index or checked
/// out file is ever written here: those have hooks, filters and a transaction, which are Git's.</summary>
public interface IRepository
{
    /// <summary>The branch checked out, without `refs/heads/`, none where HEAD is detached; and the commit, none before the first.</summary>
    (string? Branch, string? Commit) Head();

    /// <summary>The commit at a reference given by its whole name.</summary>
    string Commit(string reference);

    /// <summary>The whole names of the reference so named, or of those under it.</summary>
    IReadOnlyList<string> References(string under);

    IReadOnlyList<string> LocalKeys();

    string Tree(string revision);

    /// <summary>A commit is its own ancestor.</summary>
    bool IsAncestor(string earlier, string later);

    string? MergeBase(string one, string other);

    /// <summary>What a tree holds at a path, none where nothing is.</summary>
    (string Path, string Mode, string Id)? Entry(string revision, string path);

    /// <summary>Every entry under a tree that is not itself a folder. None for more than <paramref name="most"/>.</summary>
    IReadOnlyList<(string Path, string Mode, string Id)>? Files(string revision, int most, CancellationToken ct);

    /// <summary>None for one longer than <paramref name="most"/> bytes.</summary>
    byte[]? Blob(string id, int most);

    /// <summary>The paths that differ, a rename as both. Counted, with the lines added and removed, none for a file that is not text.</summary>
    IReadOnlyList<(string Path, int? Added, int? Removed)> Changes(string from, string to, bool counted, CancellationToken ct);

    /// <summary>One path's change as a patch.</summary>
    byte[] Patch(string from, string to, string path);

    /// <summary>The bytes as given, through no filter.</summary>
    string AddBlob(ReadOnlyMemory<byte> content);

    /// <summary>A tree as another, or as an empty one, with these entries put in. One without a mode and an id is taken out.</summary>
    string AddTree(string? basis, IReadOnlyList<(string Path, string? Mode, string? Id)> entries);

    string AddCommit(string tree, IReadOnlyList<string> parents, string message, (string Name, string Email, DateTimeOffset At) by);
}
