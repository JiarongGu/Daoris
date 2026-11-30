namespace Daoris.Copies;

/// <summary>The keeper's own walks over a slot's files. A reparse point (junction or symbolic link) is read off the entry and never
/// followed: not to count it, not to inspect through it, not to delete through it.</summary>
static class SlotFiles
{
    static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Deletes a slot's folder without touching anything a link inside it points to: every link first, unlinked, then the
    /// files and folders. A folder that is itself a link is only unlinked.</summary>
    public static void Remove(string folder)
    {
        var root = new DirectoryInfo(folder);
        if (!root.Exists) return;
        if (IsLink(root)) { Unlink(root); return; }
        foreach (var link in Links(root).ToList()) Unlink(link);
        Wipe(root);
    }

    /// <summary>Bytes the files under a folder hold; links count for nothing.</summary>
    public static long Bytes(string folder)
    {
        var root = new DirectoryInfo(folder);
        if (!root.Exists) return 0;
        long total = 0;
        foreach (var entry in root.EnumerateFileSystemInfos())
        {
            if (IsLink(entry)) continue;
            total += entry is FileInfo file ? file.Length : Bytes(entry.FullName);
        }
        return total;
    }

    /// <summary>The first thing in a slot that cannot be saved faithfully, outside what the repository ignores: a link or a
    /// repository nested in it. Paths are relative to the slot with '/'; the slot's own `.git` is skipped.</summary>
    public static CopyRefusedException? Unsavable(string slot, Func<string, bool> ignored)
    {
        var pending = new Stack<string>();
        pending.Push("");
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var entry in new DirectoryInfo(Path.Combine(slot, dir)).EnumerateFileSystemInfos())
            {
                if (entry.Name == ".git")
                {
                    if (dir.Length == 0) continue;
                    return CopyWords.Refuse($"{dir} is a repository inside the copy", CopyWords.RefusedNested, ("path", dir));
                }
                var path = dir.Length == 0 ? entry.Name : $"{dir}/{entry.Name}";
                if (ignored(path)) continue;
                if (IsLink(entry)) return CopyWords.Refuse($"{path} is a link", CopyWords.RefusedLink, ("path", path));
                if (entry is DirectoryInfo) pending.Push(path);
            }
        }
        return null;
    }

    static IEnumerable<FileSystemInfo> Links(DirectoryInfo dir)
    {
        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            if (IsLink(entry)) yield return entry;
            else if (entry is DirectoryInfo sub) foreach (var link in Links(sub)) yield return link;
        }
    }

    static void Unlink(FileSystemInfo link)
    {
        if (link is DirectoryInfo) Directory.Delete(link.FullName, false); else File.Delete(link.FullName);
    }

    static void Wipe(DirectoryInfo dir)
    {
        foreach (var entry in dir.EnumerateFileSystemInfos().ToList())
        {
            if (IsLink(entry)) Unlink(entry);   // one made since the first pass
            else if (entry is DirectoryInfo sub) Wipe(sub);
            else { entry.Attributes = FileAttributes.Normal; entry.Delete(); }
        }
        dir.Delete(false);
    }
}
