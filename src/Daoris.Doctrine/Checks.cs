using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Daoris.Doctrine;

enum Verdict { Passed, Failed, NotRun }

/// <summary>The built-in checks. Each answers passed, failed or not run, with the words that say why.</summary>
public static class Checks
{
    internal static readonly string[] All = ["managed", "names", "links", "budget"];

    internal static (Verdict, string) Run(string name, string root, Canon canon, string? messageFile) => name switch
    {
        "managed" => Managed(root, canon),
        "names" => Names(root, messageFile),
        "links" => Links(root),
        "budget" => Budget(root),
        _ => throw new ArgumentException(name),
    };

    static (Verdict, string) Managed(string root, Canon canon)
    {
        var plan = Plan.Of(root, canon);
        if (plan.Stops.Count > 0) return (Verdict.Failed, string.Join("; ", plan.Stops));
        if (plan.Conflicts.Count > 0) return (Verdict.Failed, "edited managed part(s): " + string.Join(", ", plan.Conflicts) + ". Move the edit out of them, delete the part and run `daoris apply`.");
        if (plan.Pending) return (Verdict.Failed, "the managed parts are out of date with the declaration or the canon (" + canon.Version + "): run `daoris apply`.");
        return (Verdict.Passed, $"{plan.Parts} managed part(s) match the lock, canon {canon.Version}");
    }

    // ---- names: developer-machine paths, credentials and the repository's own private terms ----

    /// <summary>Shapes that are publishable by construction: a home path or a token is a leak in any repository.</summary>
    static readonly (Regex Pattern, string Why)[] Shapes =
    [
        (new(@"[A-Za-z]:(?:\\{1,2}|/)Users(?:\\{1,2}|/)[A-Za-z0-9._-]+", RegexOptions.IgnoreCase), "Windows user-home absolute path"),
        (new(@"/(?:home|Users)/[a-z][a-z0-9._-]+", RegexOptions.IgnoreCase), "Unix home absolute path"),
        (new(@"\b(?:ghp|gho|ghs|ghu)_[A-Za-z0-9]{20,}"), "GitHub token"),
        (new(@"\bgithub_pat_[A-Za-z0-9_]{20,}"), "GitHub fine-grained token"),
        (new(@"\bglpat-[A-Za-z0-9_\-]{20,}"), "GitLab token"),
        (new(@"\bsk-[A-Za-z0-9]{20,}"), "API secret key"),
        (new(@"\bAKIA[0-9A-Z]{16}\b"), "AWS access key id"),
        (new(@"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"), "private key block"),
    ];

    const int Shown = 40;

    public static Func<string, bool> PrivateNameScan(string root)
    {
        var patterns = NamePatterns(root, Declaration.Read(root));
        return text => patterns.Any(p => p.Pattern.IsMatch(text));
    }

    static List<(Regex Pattern, string Why)> NamePatterns(string root, Declaration declaration)
    {
        var patterns = new List<(Regex Pattern, string Why)>(Shapes);
        var list = Path.Combine(root, declaration.NamesList.Replace('/', Path.DirectorySeparatorChar));
        // Without the list the half of the scan that knows the private names would silently not run: that is a failure.
        if (!File.Exists(list))
            throw new InvalidDataException($"the private-name list '{declaration.NamesList}' is missing, so the scan could not look for your private names. "
                + "Write it, one regular expression a line (a line starting # is a comment); it is kept out of git on purpose.");
        foreach (var line in File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            try { patterns.Add((new Regex(line, RegexOptions.IgnoreCase), "private term")); }
            catch (ArgumentException e) { throw new InvalidDataException($"{declaration.NamesList}: '{line}' is not a valid regular expression: {e.Message}"); }
        }
        return patterns;
    }

    static (Verdict, string) Names(string root, string? messageFile)
    {
        var declaration = Declaration.Read(root);
        List<(Regex Pattern, string Why)> patterns;
        try { patterns = NamePatterns(root, declaration); }
        catch (InvalidDataException e) { return (Verdict.Failed, e.Message); }

        var subjects = new List<(string Label, string Text)>();
        if (messageFile is not null) subjects.Add(("commit message", File.ReadAllText(messageFile)));
        var tracked = Tracked(root, out var error);
        if (tracked is null) return (Verdict.Failed, error);
        foreach (var file in tracked.Where(f => !declaration.NamesExclude.Any(x => f == x || f.StartsWith(x.TrimEnd('/') + "/", StringComparison.Ordinal))))
        {
            subjects.Add(($"{file} (path)", file));   // a file named after a banned term leaks with innocent bytes
            var bytes = File.Exists(Path.Combine(root, file)) ? File.ReadAllBytes(Path.Combine(root, file)) : [];
            if (!IsBinary(bytes)) subjects.Add((file, Decode(bytes)));
        }

        var findings = (from subject in subjects from pattern in patterns let match = pattern.Pattern.Match(subject.Text) where match.Success
                        select $"{subject.Label}: {pattern.Why}: '{Redact(match.Value)}'").ToList();
        if (findings.Count == 0) return (Verdict.Passed, $"{patterns.Count} patterns over {tracked.Count} tracked file(s), nothing found");
        var shown = findings.Take(Shown).ToList();
        if (findings.Count > shown.Count) shown.Add($"and {findings.Count - shown.Count} more finding(s), not shown: fix these and run again");
        return (Verdict.Failed, string.Join('\n', shown));
    }

    /// <summary>A report that prints the secret it caught writes it to a log more public than the commit it blocked.</summary>
    static string Redact(string value) => value.Length <= 8 ? new string('*', value.Length) : $"{value[..4]}...{value[^2..]}";

    /// <summary>A NUL in the first block means binary, as git tests it, unless a UTF-16 byte-order mark says text.</summary>
    static bool IsBinary(byte[] bytes)
    {
        var head = bytes.AsSpan(0, Math.Min(bytes.Length, 8000));
        return !(head is [0xFF, 0xFE, ..] || head is [0xFE, 0xFF, ..]) && head.IndexOf((byte)0) >= 0;
    }

    static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>The tracked files, NUL-separated so git never quotes a name outside ASCII.</summary>
    static List<string>? Tracked(string root, out string error)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in new[] { "ls-files", "-z" }) info.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(info)!;
            var stderr = process.StandardError.ReadToEndAsync();
            var files = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            error = $"git ls-files failed: {stderr.Result.Trim()}";
            return process.ExitCode == 0 ? [.. files.Split('\0', StringSplitOptions.RemoveEmptyEntries)] : null;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            error = $"git could not start: {e.Message}";
            return null;
        }
    }

    // ---- links: each relative link between documents resolves ----

    static readonly Regex Link = new(@"\[[^\]]*\]\(([^)\s#]+)(?:#[^)\s]*)?\)", RegexOptions.Compiled);
    static readonly Regex CodeSpan = new(@"(?<!`)(`+)(?!`).+?(?<!`)\1(?!`)", RegexOptions.Compiled);

    static (Verdict, string) Links(string root)
    {
        var tracked = Tracked(root, out var error);
        if (tracked is null) return (Verdict.Failed, error);
        var documents = tracked.Where(f => f.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(root, f))).ToList();
        if (documents.Count == 0) return (Verdict.NotRun, "no tracked markdown");
        var problems = new List<string>();
        var count = 0;
        foreach (var document in documents)
        {
            var directory = Path.GetDirectoryName(Path.Combine(root, document))!;
            foreach (Match match in Link.Matches(Quoted(File.ReadAllText(Path.Combine(root, document)))))
            {
                var target = match.Groups[1].Value;
                if (!Relative(target)) continue;
                count++;
                if (!Exists(directory, target) && !Exists(directory, Unescaped(target))) problems.Add($"{document}: '{target}' does not exist");
            }
        }
        return problems.Count == 0 ? (Verdict.Passed, $"{count} link(s) across {documents.Count} document(s)") : (Verdict.Failed, string.Join('\n', problems));
    }

    /// <summary>The document without its fenced blocks and code spans: those quote a link as an example, and nobody follows it.</summary>
    static string Quoted(string markdown)
    {
        var fence = new Fence();
        return string.Join('\n', markdown.Split('\n').Select(line => fence.Holds(line) ? "" : CodeSpan.Replace(line, "")));
    }

    static bool Exists(string directory, string target)
    {
        var resolved = Path.GetFullPath(Path.Combine(directory, target.Replace('/', Path.DirectorySeparatorChar)));
        return File.Exists(resolved) || Directory.Exists(resolved);
    }

    static string Unescaped(string target)
    {
        try { return Uri.UnescapeDataString(target); }
        catch (UriFormatException) { return target; }
    }

    /// <summary>A relative path to something on disk: not a URL, an anchor, or an absolute path (the names scan reports those).</summary>
    static bool Relative(string target) =>
        target.Length > 0 && !target.Contains("://", StringComparison.Ordinal) && !target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
        && !target.StartsWith('/') && !target.StartsWith('#') && !(target.Length > 1 && target[1] == ':');

    /// <summary>Which lines a fenced block holds, as CommonMark reads it: it opens on three or more backticks or tildes and closes only on a
    /// run of the same character at least as long with nothing after it. A backtick run with a backtick after it on its line is code inline.</summary>
    sealed class Fence
    {
        char marker;
        int length;

        public bool Holds(string line)
        {
            var text = line.TrimStart();
            var run = text.Length > 0 && text[0] is '`' or '~' ? text.TakeWhile(c => c == text[0]).Count() : 0;
            if (marker == '\0')
            {
                if (run < 3 || (text[0] == '`' && text.IndexOf('`', run) >= 0)) return false;
                (marker, length) = (text[0], run);
                return true;
            }
            if (run > 0 && text[0] == marker && run >= length && text[run..].Trim().Length == 0) marker = '\0';
            return true;
        }
    }

    // ---- budget: a session started in the checkout reads the whole brief, authored text included ----

    static (Verdict, string) Budget(string root)
    {
        var declaration = Declaration.Read(root);
        if (declaration.BriefWords is not { } limit) return (Verdict.NotRun, "no brief.words declared in daoris.json");
        var path = Path.Combine(root, declaration.Brief.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) return (Verdict.Failed, $"the brief '{declaration.Brief}' does not exist");
        var words = File.ReadAllText(path).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return words <= limit ? (Verdict.Passed, $"{declaration.Brief} is {words} words of {limit}") : (Verdict.Failed, $"{declaration.Brief} is {words} words, over its {limit}");
    }
}
