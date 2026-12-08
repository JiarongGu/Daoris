using System.Text;
using Daoris.Kernel;
using LibGit2Sharp;

namespace Daoris.Copies;

/// <summary>What a process run for a builder's tool came to: its outcome and its output, bounded (<see cref="ToolOutput"/>).</summary>
public sealed record Ran(Outcome Outcome, string Output);

/// <summary>The output a builder's tool hands back, bounded as Claude Code bounds its own: whole up to 30,000 characters; past that a 2,000-character preview with the
/// rest said cut, or, for a failure, its first and last 5,000 characters with what lies between said cut. Kept as it comes, the head and a running tail, never the whole.</summary>
public sealed class ToolOutput
{
    public const int Inline = 30_000, Preview = 2_000, Excerpt = 5_000;

    readonly StringBuilder head = new(), tail = new();
    long total;

    public static string Bound(string text, bool failed) => new ToolOutput().Add(text).Text(failed);

    public ToolOutput Add(string text)
    {
        lock (head)
        {
            total += text.Length;
            if (head.Length < Inline + 1) head.Append(text.AsSpan(0, Math.Min(text.Length, Inline + 1 - head.Length)));
            tail.Append(text);
            if (tail.Length > 4 * Excerpt) tail.Remove(0, tail.Length - Excerpt);
        }
        return this;
    }

    public string Text(bool failed)
    {
        lock (head)
        {
            if (total <= (failed ? 2 * Excerpt : Inline)) return head.ToString().TrimEnd('\n');
            return failed ? $"{head.ToString(0, Excerpt)}\n[{total - 2 * Excerpt} characters cut]\n{tail.ToString(tail.Length - Excerpt, Excerpt).TrimEnd('\n')}"
                : $"{head.ToString(0, Preview)}\n[the rest is cut: {total - Preview} more characters]";
        }
    }
}

/// <summary>The builder's own tools on its held copy (05-lines.md, *Daoris's own tools*), with options Daoris fixes so none can be bent: git read in-process
/// (no index fallback, external diff, pager or output file exists to be asked for), each path relative to the copy and taken literally; and a script run by
/// Node under its permission model.</summary>
internal static class BuilderTools
{
    const int MostLog = 50, MostWalked = 10_000;
    static readonly string[] Scripts = [".ts", ".mts", ".cts", ".js", ".mjs", ".cjs"];
    static readonly ExplicitPathsOptions Literal = new() { ShouldFailOnUnmatchedPath = false };

    /// <summary>The branch, then each changed, staged or untracked file not ignored, as `git status --short` writes them.</summary>
    public static string Status(string copy) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(copy);
        var on = repo.Info.IsHeadDetached ? $"HEAD (detached at {repo.Head.Tip?.Sha[..7]})" : repo.Head.FriendlyName;
        var entries = repo.RetrieveStatus(new StatusOptions { IncludeUntracked = true, RecurseUntrackedDirs = true })
            .Where(e => e.State is not (FileStatus.Unaltered or FileStatus.Ignored)).OrderBy(e => e.FilePath, StringComparer.Ordinal).Select(e => $"{Code(e.State)} {e.FilePath}");
        return ToolOutput.Bound(string.Join('\n', [$"## {on}", .. entries]), false);
    });

    static string Code(FileStatus s) => s.HasFlag(FileStatus.Conflicted) ? "UU" : s.HasFlag(FileStatus.NewInWorkdir) ? "??" : string.Concat(
        s.HasFlag(FileStatus.NewInIndex) ? 'A' : s.HasFlag(FileStatus.ModifiedInIndex) ? 'M' : s.HasFlag(FileStatus.DeletedFromIndex) ? 'D' : s.HasFlag(FileStatus.RenamedInIndex) ? 'R' : s.HasFlag(FileStatus.TypeChangeInIndex) ? 'T' : ' ',
        s.HasFlag(FileStatus.ModifiedInWorkdir) ? 'M' : s.HasFlag(FileStatus.DeletedFromWorkdir) ? 'D' : s.HasFlag(FileStatus.TypeChangeInWorkdir) ? 'T' : s.HasFlag(FileStatus.RenamedInWorkdir) ? 'R' : ' ');

    /// <summary>The work tree against the index, or (staged) the index against the head, as a unified diff, narrowed to the paths where some are given.</summary>
    public static string Diff(string copy, bool staged, IReadOnlyList<string> paths) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(copy);
        var (narrowed, literal) = paths.Count == 0 ? (null, null) : (paths, Literal);
        using var patch = staged ? repo.Diff.Compare<Patch>(repo.Head.Tip?.Tree, DiffTargets.Index, narrowed, literal, new CompareOptions())
            : repo.Diff.Compare<Patch>(narrowed, false, literal, new CompareOptions());
        return ToolOutput.Bound(patch.Content, false);
    });

    /// <summary>The commits that lead to the head, newest first, at most 50, a line each (short id, date, author, subject); with paths, those whose change from their first
    /// parent touches one of them, looked for among the newest ten thousand.</summary>
    public static string Log(string copy, int count, IReadOnlyList<string> paths) => SlotGit.Guard(() =>
    {
        using var repo = SlotGit.OpenTrusted(copy);
        if (repo.Head.Tip is null) return "";
        var commits = repo.Commits.QueryBy(new CommitFilter { IncludeReachableFrom = repo.Head, SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time })
            .Take(MostWalked).Where(c => paths.Count == 0 || paths.Any(p => c[p]?.Target.Id != c.Parents.FirstOrDefault()?[p]?.Target.Id));
        return ToolOutput.Bound(string.Join('\n', commits.Take(Math.Clamp(count, 1, MostLog)).Select(c => $"{c.Sha[..7]} {c.Author.When:yyyy-MM-dd} {c.Author.Name}: {c.MessageShort}")), false);
    });

    /// <summary>A script of the copy (`run_script`), run by `node` as the process port finds it on the script's PATH (the toolchain keeps no Node of its own, so
    /// PATH's first, as the agents' programs find it), with `--permission`: it reads the copy alone and writes within
    /// each entry at its top but the places the ruler guards (Node has no denial, so the grant is entry by entry: none goes to `.git`, `.claude`, `.codex` or
    /// `.mcp.json` there, where git and the agents read them, and no new entry is made at the top), and is granted no child process, worker, addon, WASI, inspector
    /// or network, with `node:sqlite` switched off (its files are opened past the model), in an environment of only PATH and SystemRoot (so no NODE_OPTIONS).
    /// A preload first refuses a Node older than the least, then replaces what the model leaves open on other processes and on Node itself (`process.kill`,
    /// `process._kill`, `process.abort`, `process.execve`, `process.dlopen`, `os.setPriority`, `v8.setFlagsFromString`, `module.register`,
    /// `module.registerHooks`) with refusals, synced into the builtins' named exports. Node calls its model a seat belt for trusted code, not a sandbox against
    /// malicious code: it checks a path as named, so a link in the copy that leads out of it would carry a read or a write past it, and none runs while one stands
    /// anywhere in the copy, an ignored folder too. Ended, its tree with it, at the timeout.</summary>
    public static async Task<Ran> RunAsync(IProcesses processes, int least, string copy, string path, TimeSpan timeout, CancellationToken ct)
    {
        var file = Path.Combine(copy, path);
        if (!Scripts.Contains(Path.GetExtension(file).ToLowerInvariant()) || !File.Exists(file))
            throw CopyWords.Refuse($"\"{path}\" is not a TypeScript or JavaScript file in this copy ({string.Join(", ", Scripts)}).", CopyWords.RefusedScript);
        if (LinkOut(copy) is { } link) throw CopyWords.Refuse($"\"{link}\" is a link that leads out of this copy, so no script runs while it stands.", CopyWords.RefusedLinkOut);
        var environment = new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH"), ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") };
        var writable = new DirectoryInfo(copy).EnumerateFileSystemInfos().Where(e => !CopyPaths.Guarded(e.Name)).Select(e => $"--allow-fs-write={e.FullName}");
        var spec = new ProcessSpec("node", ["--permission", "--no-experimental-sqlite", "--import=data:text/javascript," + Uri.EscapeDataString(Preload(least)),
            $"--allow-fs-read={copy}", .. writable, file], copy, environment, true, "") { MaxLine = ToolOutput.Inline };
        var output = new ToolOutput();
        var code = await processes.RunAsync(spec, "copies:script", timeout, line => output.Add(line + "\n"), ct);
        if (code == TooOld && output.Text(false).Contains(OlderMark, StringComparison.Ordinal))
            throw CopyWords.Refuse($"{output.Text(false).Trim()}, so no script runs.", CopyWords.RefusedNode);
        return new Ran(code is null ? Outcome.TimedOut : code == 0 ? Outcome.Pass : Outcome.Red, output.Text(code != 0));
    }

    const int TooOld = 97;
    const string OlderMark = "is older than the least Node";

    static string Preload(int least) => $$"""
        import module from 'node:module'; import os from 'node:os'; import v8 from 'node:v8';
        if (Number(process.versions.node.split('.')[0]) < {{least}}) { process.stderr.write('Node ' + process.versions.node + ' {{OlderMark}} ({{least}})\n'); process.exit({{TooOld}}); }
        const refuse = (name) => () => { throw Object.assign(new Error(name + ' is not allowed in a Daoris script'), { code: 'ERR_ACCESS_DENIED' }); };
        for (const [owner, of, names] of [[process, 'process', ['kill', '_kill', 'abort', 'execve', 'dlopen']], [os, 'os', ['setPriority']], [v8, 'v8', ['setFlagsFromString']], [module, 'module', ['register', 'registerHooks']]])
          for (const name of names) owner[name] = refuse(of + '.' + name);
        module.syncBuiltinESMExports();
        """;

    /// <summary>The first link (a junction or a symbolic link) in the copy, outside its own `.git`, whose target lies beyond the copy; none followed.</summary>
    static string? LinkOut(string copy)
    {
        var root = CopyPaths.Real(copy) ?? copy;
        var compare = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(copy)]);
        while (pending.TryPop(out var dir))
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (entry.Name == ".git" && dir.FullName.TrimEnd('\\', '/').Equals(copy.TrimEnd('\\', '/'), compare)) continue;
                if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) { if (entry is DirectoryInfo sub) pending.Push(sub); continue; }
                var target = CopyPaths.Real(entry.FullName);
                if (target is null || !(target.Equals(root, compare) || target.StartsWith(root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, compare)))
                    return Path.GetRelativePath(copy, entry.FullName).Replace('\\', '/');
            }
        return null;
    }
}
