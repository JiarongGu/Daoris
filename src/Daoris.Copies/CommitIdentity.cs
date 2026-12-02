using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>Who every commit Daoris makes is by, the one source for Apply's commit, the builder's `commit`, a save and a merge: the repository's own
/// `user.name` and `user.email`, read from its own config file alone (a copy's through to its repository's, which the library's worktree config never reaches),
/// else Daoris's neutral identity. Never the machine's global or system identity, which names a person the repository never chose.</summary>
public static class CommitIdentity
{
    public static Signature Of(Repository git, DateTimeOffset now)
    {
        var common = Path.Combine(git.Info.Path, "commondir");
        var dir = File.Exists(common) ? Path.GetFullPath(Path.Combine(git.Info.Path, File.ReadAllText(common).Trim())) : git.Info.Path;
        using var own = Configuration.BuildFrom(Path.Combine(dir, "config"));
        return own.Get<string>("user.name", ConfigurationLevel.Local)?.Value is { Length: > 0 } name && own.Get<string>("user.email", ConfigurationLevel.Local)?.Value is { Length: > 0 } email
            ? new Signature(name, email, now) : new Signature("Daoris", "daoris@daoris.invalid", now);
    }
}
