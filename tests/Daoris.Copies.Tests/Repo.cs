using System.Diagnostics;

namespace Daoris.Copies.Tests;

/// <summary>A scratch repository on `main` driven by the plain git command line (the tests' fixture maker, not the units' way). One file, linked into each
/// test project that lays a repository: git is the copies' job, and every unit whose tests lay one builds on the copies.</summary>
sealed class Repo
{
    public string Folder { get; }
    static readonly Dictionary<string, Lazy<string>> templates = [];
    static readonly string laid = Laid();

    Repo(string folder) => Folder = folder;

    /// <summary>A repository at <paramref name="folder"/> set up for the tests (an identity, no signing, no line-ending conversion) whose history is each file
    /// given committed with its message, files of one message in one commit, made as a file copy of one git laid once per process for that history: a case
    /// that starts git two dozen times to lay the same history spends most of its seconds there. Empty folders are copied too: without commits `refs` and
    /// `objects` hold none, and git takes a folder without them for no repository.</summary>
    public static Repo Seeded(string folder, params (string Path, string Text, string Message)[] history)
    {
        var key = string.Join("\0", history.Select(f => $"{f.Path}\0{f.Text}\0{f.Message}"));
        Lazy<string> template;
        lock (templates) if (!templates.TryGetValue(key, out template!)) templates[key] = template = new(() => Lay(history));
        var from = template.Value;
        foreach (var inner in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(folder, Path.GetRelativePath(from, inner)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) File.Copy(file, Path.Combine(folder, Path.GetRelativePath(from, file)));
        return new Repo(folder);
    }

    static string Lay((string Path, string Text, string Message)[] history)
    {
        var folder = Path.Combine(laid, Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(folder);
        foreach (var setting in new[] { new[] { "init", "-q", "-b", "main" }, ["config", "user.name", "t"], ["config", "user.email", "t@example.invalid"], ["config", "commit.gpgsign", "false"], ["config", "core.autocrlf", "false"] })
            GitIn(folder, true, setting);
        foreach (var commit in history.GroupBy(f => f.Message)) CommitIn(folder, commit.Key, [.. commit.Select(f => (f.Path, (string?)f.Text))]);
        return folder;
    }

    /// <summary>The process's templates, under the tree's ignored `_fixtures/`, removed as it ends.</summary>
    static string Laid()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Daoris.Rebuild.slnx"))) root = Path.GetDirectoryName(root)!;
        var folder = Path.Combine(root, "_fixtures", "git-templates", Guid.NewGuid().ToString("N")[..10]);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } };
        return folder;
    }

    public string Commit(string file, string text, string message) => CommitIn(Folder, message, (file, text));

    /// <summary>One commit in any folder (a copy, say): each file written (a path with `/`; a null text removes it); returns the commit.</summary>
    public static string CommitIn(string folder, string message, params (string Path, string? Text)[] files)
    {
        foreach (var (path, text) in files)
        {
            var at = Path.Combine(folder, path);
            if (text is null) File.Delete(at);
            else { Directory.CreateDirectory(Path.GetDirectoryName(at)!); File.WriteAllText(at, text); }
        }
        GitIn(folder, true, "add", "-A");
        GitIn(folder, true, "commit", "-q", "-m", message);
        return GitIn(folder, true, "rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] args) => GitIn(Folder, true, args);

    /// <summary>Runs git in any folder (a slot, say); with <paramref name="mustSucceed"/> false a refusal such as a merge conflict is not an error.</summary>
    public static string GitIn(string folder, bool mustSucceed, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(Patience.Span)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        if (mustSucceed && process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
        return output;
    }
}
