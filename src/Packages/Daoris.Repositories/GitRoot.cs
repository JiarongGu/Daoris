using System.Globalization;
using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>Git refuses a repository another account owns, and a folder of WSL or of a network share shows Windows another owner, or none. The folder
/// a call of Daoris's own Git starts in is one the person chose, or a checkout Daoris made of it. That one process is told so, by the folder's exact
/// name. Git still judges every other folder, the repository around a chosen subfolder included, and no configuration is written.</summary>
public static class GitRoot
{
    /// <summary>Where a mapped drive letter or a link leads: the name Git compares, and writes into a checkout made from there.</summary>
    public static async Task<string> ResolveAsync(HalClient hal, string folder, DateTimeOffset by, CancellationToken ct) =>
        (await hal.StatAsync(folder, by, ct)).Value?.Resolved ?? folder;

    // Git asks for the prefix before a share's name, and takes an ending /* for everything inside, which no one chose.
    static string? Setting(string root) => root.EndsWith("/*", StringComparison.Ordinal) ? null : $"safe.directory=%(prefix)/{root}";

    /// <summary>A share shows no executable bit, whatever a repository made by the system behind it says. Git would report each script there as changed,
    /// and save it without its bit. The share of a distribution makes no link for Windows either, and Git told to make them stops at the first.</summary>
    internal static bool Share(string root) => root.StartsWith("//", StringComparison.Ordinal);

    internal static string[] Trust(string root) =>
        [.. Setting(root) is { } setting ? ["-c", setting] : Array.Empty<string>(), .. Share(root) ? ["-c", "core.fileMode=false", "-c", "core.symlinks=false"] : Array.Empty<string>()];

    const string Count = "GIT_CONFIG_COUNT";

    /// <summary>The variables of a program that starts in <paramref name="folder"/> and may run Git there: an agent, a terminal's command, a setup, a
    /// check or a landing command. Git reads them as settings of that process and of what it starts, after any the variables hold already. The folder
    /// is named as Daoris names it, and told as the <paramref name="system"/> the program starts on does. The <paramref name="settings"/> its owner keeps for
    /// it come with it. A Git that opens another repository, as a push to a folder does, starts its receiver without them.</summary>
    public static async Task<IReadOnlyDictionary<string, string>> ForProgramAsync(HalClient hal, ProgramEnvironment system, string folder,
        IReadOnlyDictionary<string, string> environment, (string Key, string File)? settings, DateTimeOffset by, CancellationToken ct)
    {
        var had = ProgramEnvironment.Binding(environment, Count, system.Comparer);
        var at = 0;
        // Git stops at a count it cannot read, and says so. That is not Daoris's to mend.
        if (had?.Value is { Length: > 0 } count && !int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out at)) return environment;
        var root = await ResolveAsync(hal, folder, by, ct);
        if (system.Site is { } site) root = site.ToSite(root) ?? system.Folder(folder);
        var given = new Dictionary<string, string>(system.Comparer);
        foreach (var (name, value) in environment) given[name] = value;
        void Tell(string key, string value)
        {
            given[$"GIT_CONFIG_KEY_{at}"] = key;
            given[$"GIT_CONFIG_VALUE_{at}"] = value;
            given[Count] = (++at).ToString(CultureInfo.InvariantCulture);
        }
        // Git Bash rewrites a drive that follows a slash when it hands a variable on, so only a share is given the prefix it needs.
        if (Setting(root) is not null) Tell("safe.directory", Share(root) ? $"%(prefix)/{root}" : root);
        if (Share(root))
        {
            Tell("core.fileMode", "false");
            Tell("core.symlinks", "false");
        }
        if (settings is { } more) Tell(more.Key, system.Folder(more.File));
        return given;
    }

    /// <summary>Moves the named line of the checkout at <paramref name="root"/> to a commit it already holds, with the files checked out there.
    /// The receiver is a second Git, started by a shell without the first one's settings. It opens the checkout by its `.git`. Behind a share the
    /// files belong to another system, whose Git reads LF as unchanged whatever its settings are.</summary>
    public static string[] Publish(string root, string line, string head, string commit)
    {
        var receiver = Setting($"{root.TrimEnd('/')}/.git")!.Replace("'", @"'\''");
        var shared = Share(root) ? "-c core.fileMode=false -c core.symlinks=false -c core.autocrlf=input " : "";
        return ["git", .. Trust(root), "push", "--no-recurse-submodules",
            $"--receive-pack=git {shared}-c receive.denyCurrentBranch=updateInstead -c '{receiver}' receive-pack",
            $"--force-with-lease=refs/heads/{line}:{head}", ".", $"{commit}:refs/heads/{line}"];
    }
}
