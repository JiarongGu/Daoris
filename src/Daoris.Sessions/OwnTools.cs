using System.Globalization;
using System.Text.Json;
using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Sessions;

/// <summary>Daoris's own tools, served to every builder part beside ask, ask_part and say (05-lines.md, *Daoris's own tools*), after Claude Code's own: typed, each done
/// by Daoris on the session's copy and nowhere else, so there is no text to parse and no option to bend, and each passes the agent's permission door unasked as a tool
/// the run serves (D391). Git through Copies, a declared check by name through Delivery, a commit of everything changed, a script under Node's permission model.
/// A path is read by the ruler's own place classifier (`Patterns.Inside`), and one that names no place in the copy is refused with nothing run. Every call is a
/// `Called` fact (its arguments worded, its outcome, its output as rows show it and folded); a refusal or a failure reaches the agent as a tool error in a sentence
/// it can act on.</summary>
internal sealed class OwnTools(SessionManagerOptions options, SessionId session, Func<CopyLease> copy, Action<SessionFact> append, Func<bool> mayWrite)
{
    internal static readonly string[] Names = ["git_status", "git_diff", "git_log", "run_check", "commit", "run_script"];
    /// <summary>The tools that write or run the copy's code: the tools are fixed when a part opens, before its agent says the mode it runs in, so a part that reports
    /// a mode that must not write (read-only) is refused these at the call, with nothing run.</summary>
    static readonly string[] Writes = ["run_check", "commit", "run_script"];
    const int DefaultTimeout = 120_000, MostTimeout = 600_000, DefaultLog = 20;

    static readonly Field Description = new("description", FieldKind.Text, true), Paths = new("paths", FieldKind.List, true), Timeout = new("timeout", FieldKind.Number, true);

    sealed class Refused(string key, string message) : Exception(message) { public string Key => key; }

    public IReadOnlyList<Tool> Tools =>
    [
        new("git_status", "Shows the copy's branch and each changed, staged or untracked file, one a line as `git status --short` writes them.\n"
            + "Use this instead of running git status in the shell.\nIt reads this line's copy only; ignored files are left out.", [Description],
            (a, ct) => CallAsync("git_status", a, "", async ct => new Ran(Outcome.Pass, await options.Copies.StatusAsync(copy(), ct)), r => r.Output, ct)),
        new("git_diff", "Shows the copy's changes as a unified diff: the work tree against the index, or with `staged` the index against the last commit.\n"
            + "Use this instead of running git diff in the shell.\n`paths` narrows it to files or folders inside the copy, taken literally (no patterns); a place outside the copy is refused. "
            + "Its options are fixed: no external diff, no pager, no output file, never a comparison outside the repository. Output past 30000 characters is cut to a preview.",
            [new Field("staged", FieldKind.Flag, true), Paths, Description],
            (a, ct) => CallAsync("git_diff", a, Worded(a.ContainsKey("staged") && bool.Parse(a["staged"]) ? "staged" : null, a), async ct =>
                new Ran(Outcome.Pass, await options.Copies.DiffAsync(copy(), a.ContainsKey("staged") && bool.Parse(a["staged"]), Places(a), ct)), r => r.Output.Length == 0 ? "No changes." : r.Output, ct)),
        new("git_log", "Lists the commits that lead to the copy's head, newest first: short id, date, author and subject.\nUse this instead of running git log in the shell.\n"
            + $"`count` is at most 50 ({DefaultLog} if left out); `paths` keeps the commits that changed those files or folders inside the copy. Its options are fixed: no pager, no output file.",
            [new Field("count", FieldKind.Number, true), Paths, Description],
            (a, ct) => CallAsync("git_log", a, Worded(Count(a).ToString(CultureInfo.InvariantCulture), a), async ct =>
                new Ran(Outcome.Pass, await options.Copies.LogAsync(copy(), Count(a), Places(a), ct)), r => r.Output.Length == 0 ? "No commits." : r.Output, ct)),
        new("run_check", "Runs a check this repository declares (its daoris.json checks that run a command) by name, in the copy, with its declared command.\n"
            + "Use this to run the repository's build, tests or checks instead of typing their commands in the shell.\n"
            + "It takes a declared name, never a command; an unknown name is refused with the declared ones. `timeout` is in milliseconds (120000 if left out, at most 600000). "
            + "A failed check returns the start and the end of its output.", ["name", Timeout, Description],
            (a, ct) => CallAsync("run_check", a, a["name"], async ct =>
            {
                try { return await options.Delivery.CheckAsync(session, copy().Repo, copy().Path, a["name"], Limit(a), ct); }
                catch (ArgumentException e) { throw new Refused(SessionManagerWords.RefusedCheck, e.Message); }
            }, r => Told($"Check \"{a["name"]}\"", r, a), ct)),
        new("commit", "Commits everything changed in the copy (changes, deletions and new files not ignored) on this line's branch, with `message` as written.\n"
            + "Use this instead of running git add and git commit in the shell.\nIt commits on the copy's branch only and runs no hook; a copy with nothing changed is refused.",
            ["message", Description],
            (a, ct) => CallAsync("commit", a, a["message"], async ct => new Ran(Outcome.Pass, (await options.Copies.CommitAsync(copy(), a["message"], ct))[..7]),
                r => $"Committed {r.Output} on {copy().Branch}.", ct)),
        new("run_script", "Runs a TypeScript or JavaScript file inside the copy with Node, under Node's permission model.\nUse this for a short script that reads or writes the copy's files.\n"
            + "The script may read inside the copy only and write only within the files and folders already at its top, never .git, .claude, .codex or .mcp.json (so no new "
            + "file at the copy's top); it may not start a process or a worker, load an addon or WASI, or reach the network. `path` is a .ts, .mts, .cts, "
            + ".js, .mjs or .cjs file inside the copy. `timeout` is in milliseconds (120000 if left out, at most 600000). A failed script returns the start and the end of its output.",
            ["path", Timeout, Description],
            (a, ct) => CallAsync("run_script", a, Patterns.Shown([a["path"]], copy().Path), async ct => await options.Copies.ScriptAsync(copy(), Place(a["path"]), Limit(a), ct),
                r => Told("The script", r, a, "The script ended with no output."), ct)),
    ];

    /// <summary>One call: what it asked, worded as rows show it (its description first); what it came to, as a `Called` fact; the agent's answer, or for a refusal or a failure a tool error.</summary>
    async Task<string> CallAsync(string tool, IReadOnlyDictionary<string, string> given, string asked, Func<CancellationToken, Task<Ran>> act, Func<Ran, string> told, CancellationToken ct)
    {
        var path = copy().Path;
        asked = CopyPaths.Scrubbed(given.TryGetValue("description", out var said) && said.Trim().Length > 0 ? asked.Length == 0 ? said : $"{said} ({asked})" : asked, path);
        Ran ran;
        try
        {
            if (Writes.Contains(tool) && !mayWrite()) throw new Refused(SessionManagerWords.RefusedReadOnly, "This part runs read-only, so it may not commit, run a script or run a check.");
            ran = await act(ct);
        }
        catch (Refused e) { append(new Called(tool, asked, Outcome.Refused, Reason: e.Key)); throw new ArgumentException(e.Message); }
        catch (CopyRefusedException e) { append(new Called(tool, asked, Outcome.Refused, Why: e.Reason)); throw new ArgumentException(e.Message); }
        catch (Exception e) when (e is not OperationCanceledException)   // any other failure is a row too, and the agent reads why
        {
            append(new Called(tool, asked, Outcome.Broken, StoryRows.Cut(CopyPaths.Scrubbed(e.Message, path))));
            throw new InvalidOperationException($"{tool} could not be done: {e.Message}");
        }
        var shown = StoryRows.Cut(CopyPaths.Scrubbed(ran.Output, path));
        append(new Called(tool, asked, ran.Outcome, shown.Length == 0 ? null : shown));
        return ran.Outcome == Outcome.Pass ? told(ran) : throw new InvalidOperationException(told(ran));
    }

    static string Told(string what, Ran ran, IReadOnlyDictionary<string, string> given, string? silent = null) => ran.Outcome switch
    {
        Outcome.Pass when what.StartsWith("Check", StringComparison.Ordinal) => $"{what} passed." + (ran.Output.Length == 0 ? "" : "\n" + ran.Output),
        Outcome.Pass => ran.Output.Length == 0 ? silent ?? "" : ran.Output,
        Outcome.TimedOut => $"{what} did not complete within its {Limit(given).TotalSeconds:0}s timeout.\n{ran.Output}",
        _ => $"{what} failed.\n{ran.Output}",
    };

    /// <summary>The paths a call names, each the place it names inside the copy by the ruler's classifier; refused, nothing run, where one names none.</summary>
    IReadOnlyList<string> Places(IReadOnlyDictionary<string, string> given) =>
        given.TryGetValue("paths", out var list) ? [.. (JsonSerializer.Deserialize<string[]>(list) ?? []).Select(Place)] : [];

    string Place(string path) => Patterns.Inside(path, CopyPaths.Real(copy().Path), CopyPaths.Real(copy().Path))
        ?? throw new Refused(SessionManagerWords.RefusedPlace, $"\"{path}\" is not a place inside this copy (a file or folder in it, off .git, .claude, .codex and .mcp.json).");

    string Worded(string? first, IReadOnlyDictionary<string, string> given) => string.Join(": ", new[] { first,
        given.TryGetValue("paths", out var list) && JsonSerializer.Deserialize<string[]>(list) is { Length: > 0 } paths ? Patterns.Shown(paths, copy().Path) : null }.OfType<string>());

    static int Count(IReadOnlyDictionary<string, string> given) => given.TryGetValue("count", out var n) ? int.Parse(n, CultureInfo.InvariantCulture) : DefaultLog;

    static TimeSpan Limit(IReadOnlyDictionary<string, string> given) =>
        TimeSpan.FromMilliseconds(Math.Clamp(given.TryGetValue("timeout", out var ms) ? int.Parse(ms, CultureInfo.InvariantCulture) : DefaultTimeout, 1, MostTimeout));
}
