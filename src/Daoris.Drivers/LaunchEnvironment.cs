using System.Collections;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>What a launch is worked out from. Model is the one the run asked for; Scratch the folder Daoris owns for a launch's own files, neither the home nor the copy.</summary>
internal sealed record LaunchInput(string Home, string WorkingDirectory, IReadOnlyDictionary<string, string> Inherited,
    string? Cli = null, string? Program = null, (string Name, string Email)? CommitAs = null, string? Model = null, string? Scratch = null)
{
    public string Own => Scratch ?? throw new InvalidOperationException("this launch was given no folder of Daoris's own for its files");
}

/// <summary>The one place a launch is worked out: what a started agent inherits, what it is given, where it is created. A session
/// never inherits another agent's credentials or home, a pay-per-use key, or the host's own variables.</summary>
internal static class LaunchEnvironment
{
    public const string HostTokenPrefix = "DAORIS_";

    // Whatever a session of these agents or their makers sets for its children (its flag, entry point, port, thread, a proxy it was pointed at) is no list's to name: each driver
    // declares its maker's prefixes (and single names where a maker's plain settings share a prefix with its keys), every launch leaves the union behind, and the adapter sets its
    // own below. An owner's own key under any of them would otherwise reach every agent's shell. DeepSeek's prefix stays though no driver serves it yet (its kind returns as one).
    static readonly string[] MakersPrefixes = ["DEEPSEEK", .. AgentAdapter.Shipped.SelectMany(a => a.MakersVariables.Prefixes)];
    static readonly string[] MakersNames = [.. AgentAdapter.Shipped.SelectMany(a => a.MakersVariables.Names)];

    static readonly string[] Dropped =
    [
        // what a parent session of Claude chose for itself, with no prefix of its makers' to be found by (the adapter sets its own below)
        "DISABLE_UPDATES", "DISABLE_AUTOUPDATER", "ENABLE_TOOL_SEARCH",
    ];

    /// <summary>Creates the account's home (what is written in it is the adapter's own, in its <see cref="AgentAdapter.Needs"/>: Gemini's takeover writes its settings there),
    /// then returns the spec to start. The environment is complete (ClearInherited), so what the
    /// host inherited reaches the agent only where this function lets it.</summary>
    public static ProcessSpec Prepare(AgentAdapter adapter, LaunchInput input)
    {
        Directory.CreateDirectory(input.Home);

        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in input.Inherited)
        {
            if (name.StartsWith(HostTokenPrefix, StringComparison.OrdinalIgnoreCase) || MakersPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                || Dropped.Contains(name, StringComparer.OrdinalIgnoreCase) || MakersNames.Contains(name, StringComparer.OrdinalIgnoreCase)
                || adapter.AuthVariables.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            environment[name] = value;
        }
        if (adapter.HomeVariable is { } home) environment[home] = input.Home;
        foreach (var (name, value) in adapter.Needs(input)) environment[name] = value;
        if (input.CommitAs is { } who)   // who a commit in the agent's own shell is by: the repository's identity, never the machine's global one; it limits nothing
            foreach (var role in new[] { "AUTHOR", "COMMITTER" }) (environment[$"GIT_{role}_NAME"], environment[$"GIT_{role}_EMAIL"]) = (who.Name, who.Email);

        return new ProcessSpec(Started(input.Program ?? adapter.Program), adapter.Arguments(input), input.WorkingDirectory, environment,
            ClearInherited: true, Stdin: null);
    }

    // A program named by its path without an extension is the file Windows can start beside it: an npm install leaves in its .bin folder a
    // shell script named for the program and a .cmd (which resolves to node plus the program's own script); an installer's own program is an .exe.
    static string Started(string program)
    {
        if (!OperatingSystem.IsWindows() || Path.GetExtension(program).Length > 0 || !Path.IsPathRooted(program)) return program;
        return new[] { ".cmd", ".exe" }.Select(extension => program + extension).FirstOrDefault(File.Exists) ?? program;
    }

    /// <summary>Git's own variables naming the repository the launch's folder is in, and the one it is a worktree of, safe (`safe.directory`), each by its exact path, after any the host had: for an agent
    /// whose sandbox runs a command under a token that does not own the copy, where git refuses a repository as of dubious ownership. Never a wildcard, never a file; none outside a repository.</summary>
    public static IReadOnlyDictionary<string, string> SafeToGit(LaunchInput input)
    {
        var count = int.TryParse(input.Inherited.GetValueOrDefault("GIT_CONFIG_COUNT"), out var had) && had > 0 ? had : 0;
        var safe = new Dictionary<string, string>();
        var repositories = Repositories(input.WorkingDirectory);
        if (repositories.Count == 0) return safe;
        foreach (var folder in repositories)
        {
            safe[$"GIT_CONFIG_KEY_{count}"] = "safe.directory";
            safe[$"GIT_CONFIG_VALUE_{count++}"] = folder.Replace('\\', '/');
        }
        safe["GIT_CONFIG_COUNT"] = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return safe;
    }

    /// <summary>The repository a folder is in, by its top (the nearest folder up from it that holds a `.git`), then, where that `.git` is a file naming a worktree's entry (as a copy's is), the
    /// repository that entry's `commondir` names: the folder its `.git` is in. None outside a repository. (A main checkout made with `--separate-git-dir` is not a layout Daoris makes.)</summary>
    internal static IReadOnlyList<string> Repositories(string folder)
    {
        var top = Path.GetFullPath(folder).TrimEnd('\\', '/');
        while (!Path.Exists(Path.Combine(top, ".git")))
            if (Path.GetDirectoryName(top) is { Length: > 0 } up) top = up.TrimEnd('\\', '/');
            else return [];
        string? main = null;
        try
        {
            var dotGit = Path.Combine(top, ".git");
            if (File.Exists(dotGit) && File.ReadAllText(dotGit).Trim() is var line && line.StartsWith("gitdir:", StringComparison.Ordinal)
                && Path.GetFullPath(line["gitdir:".Length..].Trim(), top) is var entry && File.Exists(Path.Combine(entry, "commondir")))
            {
                var common = Path.GetFullPath(File.ReadAllText(Path.Combine(entry, "commondir")).Trim(), entry).TrimEnd('\\', '/');
                main = Path.GetFileName(common) == ".git" ? Path.GetDirectoryName(common) : common;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }   // an unreadable `.git`, or one naming no path, names no other repository
        return main is null ? [top] : [top, main];
    }

    /// <summary>The variables this process itself holds: what a launch may inherit.</summary>
    public static Dictionary<string, string> Own() => Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
        .ToDictionary(e => (string)e.Key, e => e.Value as string ?? "", StringComparer.OrdinalIgnoreCase);

    /// <summary>The same environment for one of the agent's other commands (its usage read). The agent's own CLI is the one its install
    /// holds where there is one.</summary>
    public static ProcessSpec Prepare(AgentAdapter adapter, LaunchInput input, Command? command) =>
        command is null ? Prepare(adapter, input) : Prepare(adapter, input) with
        {
            Program = command!.Program == adapter.Program ? Started(input.Program ?? command.Program)
                : adapter.CliName is { } name && command.Program == name && input.Cli is { } cli ? Started(cli) : command.Program,
            Arguments = command!.Arguments,
        };
}
