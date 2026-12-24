using LibGit2Sharp;

namespace Daoris.Hal.Git;

/// <summary>The library reads a repository as Git does, except for what it passes over in silence (<see cref="Open"/>) and what it refuses itself: another
/// object format, references in tables, a partial clone, any extension it does not know.</summary>
public sealed class GitRepositories(IPaths paths) : IRepositories
{
    // A Windows writer can hold a new loose object open while another tries to install it.
    // Share a writer across checkouts of one object database without retaining paths after use.
    static readonly Lock[] Writers = [.. Enumerable.Range(0, 64).Select(_ => new Lock())];

    // Compose a platform without loading libgit2. A first open loads it inside the HAL lease,
    // where a missing native runtime can be handled like any other unsupported repository.
    static class Library
    {
        static Library()
        {
            // Settings in this process alone. No configuration file is written.
            foreach (var level in new[] { ConfigurationLevel.ProgramData, ConfigurationLevel.System, ConfigurationLevel.Xdg, ConfigurationLevel.Global })
                GlobalSettings.SetConfigSearchPaths(level, "");
            // Shares and site folders can show a different owner. The caller names the exact folder.
            GlobalSettings.SetOwnerValidation(false);
            GlobalSettings.SetExtensions("relativeworktrees");
        }

        internal static Repository Open(string path) => new(path);
    }

    public IRepository Open(FilePath folder)
    {
        var at = Registration(paths.ToSystem(folder));
        using var repository = Library.Open(at);
        if (repository.Refs.FromGlob("refs/replace/*").Any()) throw new NotSupportedException("It has replaced objects, which only Git follows.");
        var common = Path.TrimEndingDirectorySeparator(Common(repository.Info.Path));
        if (File.Exists(Path.Combine(common, "info", "grafts")))
            throw new NotSupportedException("It has grafted history, which only Git follows.");
        return new GitRepository(at, Writers[(uint)StringComparer.OrdinalIgnoreCase.GetHashCode(common) % Writers.Length]);
    }

    // A junction can give the same object store two writer locks and a name too long for libgit2.
    // Open the registration at the target. Its HEAD belongs to this checkout, unlike the main one.
    static string Registration(string folder)
    {
        var file = Path.Combine(folder, ".git");
        if (!File.Exists(file)) return folder;
        using var link = File.OpenText(file);
        const string prefix = "gitdir: ";
        if (link.ReadLine() is not { } line || !line.StartsWith(prefix, StringComparison.Ordinal)) return folder;
        var entry = new DirectoryInfo(Path.GetFullPath(line[prefix.Length..], folder));
        return entry.Parent is { Name: "worktrees", Parent: { } common } && common.ResolveLinkTarget(true) is { } actual
            ? Path.Combine(actual.FullName, "worktrees", entry.Name) : folder;
    }

    // A linked checkout's registration names the repository's own folder.
    static string Common(string git) => Path.Combine(git, "commondir") is var link && File.Exists(link)
        ? Path.GetFullPath(File.ReadAllText(link).Trim(), git) : git;
}
