using System.Text.RegularExpressions;

namespace Daoris.Copies;

/// <summary>A copy's paths as anyone but its agent reads them: the one rewrite of a copy's root and the user's home that every row showing what ran in a
/// copy shares (an agent's ask on the owner's card, a gate's output, a relayed red).</summary>
public static class CopyPaths
{
    /// <summary>Text as written, but for the copy's root, which reads as a path relative to the copy (the root itself `.`), and the user's home, which
    /// reads `~`, however the text spells their separators (a JSON string doubles a backslash). No other path is rewritten.</summary>
    public static string Scrubbed(string text, string copy) => Scrubber(copy)(text);

    /// <summary>The same rewrite for one copy, its roots read once: what many lines of one copy's output go through.</summary>
    public static Func<string, string> Scrubber(string copy)
    {
        const string separator = @"(?:\\\\|\\|/)";
        var rewrites = new[] { (copy, false), (Real(copy) ?? copy, false), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true) }
            .Select(r => (Parts: r.Item1.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries), Root: r.Item1, Home: r.Item2))
            .Where(r => r.Parts.Length >= 2)   // never a drive or the file system's root alone
            .Select(r => (Named: new Regex((r.Root[0] is '/' or '\\' ? separator : "") + string.Join(separator, r.Parts.Select(Regex.Escape)) + $"(?:(?<sep>{separator})|(?![\\w.-]))",
                OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None), r.Home)).ToList();
        return text => rewrites.Aggregate(text, (said, r) => r.Named.Replace(said, m => r.Home ? "~" + m.Groups["sep"].Value : m.Groups["sep"].Success ? "" : "."));
    }

    /// <summary>A place in the copy (its path from the copy's root) with a part so named at any depth, whose write changes more than the work: git's own (`.git`), and the agents' own settings and
    /// servers (`.claude`, `.codex`, `.mcp.json`), where a builder in ask mode could switch its asks off. The one ruler places nothing here, and a script is
    /// granted no write to one at the copy's top, where git and the agents read them.</summary>
    public static bool Guarded(string path) => path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) is var parts
        && (parts.Contains(".git", StringComparer.OrdinalIgnoreCase)
            || parts.Contains(".claude", StringComparer.OrdinalIgnoreCase)
            || parts.Contains(".codex", StringComparer.OrdinalIgnoreCase)
            || parts[^1].Equals(".mcp.json", StringComparison.OrdinalIgnoreCase));

    /// <summary>A path with each link on it followed, so a place named through a junction is known by where it is; none where links nest deeper than eight, so a
    /// path whose links were not all followed is never read as where it is named.</summary>
    public static string? Real(string full, int depth = 0)
    {
        if (depth > 8) return null;
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (part.Length == 0) continue;
            current = Path.Combine(current, part);
            string? target = null;
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is not null) target = info.ResolveLinkTarget(true)?.FullName;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not readable as a link: it stays as named */ }
            if (target is null) continue;
            if (Real(target, depth + 1) is not { } real) return null;
            current = real;
        }
        return current;
    }
}
