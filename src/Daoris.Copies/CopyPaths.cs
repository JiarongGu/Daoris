using System.Text.RegularExpressions;

namespace Daoris.Copies;

/// <summary>A copy's paths as anyone but its agent reads them: the one rewrite of a copy's root and the user's home that every row showing what ran in a
/// copy shares (an agent's ask on the owner's card, a gate's output, a relayed red).</summary>
public static class CopyPaths
{
    /// <summary>Text as written, but for the copy's root, which reads as a path relative to the copy (the root itself `.`), and the user's home, which
    /// reads `~`, however the text spells their separators (a JSON string doubles a backslash). No other path is rewritten.</summary>
    public static string Scrubbed(string text, string copy)
    {
        const string separator = @"(?:\\\\|\\|/)";
        foreach (var (root, home) in new[] { (copy, false), (Real(copy), false), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true) })
        {
            var parts = root.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;   // never a drive or the file system's root alone
            var named = (root[0] is '/' or '\\' ? separator : "") + string.Join(separator, parts.Select(Regex.Escape)) + $"(?:(?<sep>{separator})|(?![\\w.-]))";
            text = Regex.Replace(text, named, m => home ? "~" + m.Groups["sep"].Value : m.Groups["sep"].Success ? "" : ".", OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);
        }
        return text;
    }

    /// <summary>A path with each link on it followed (at most eight deep), so a place named through a junction is known by where it is.</summary>
    public static string Real(string full, int depth = 0)
    {
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (part.Length == 0) continue;
            current = Path.Combine(current, part);
            if (depth > 8) continue;
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is not null && info.ResolveLinkTarget(true)?.FullName is { } target) current = Real(target, depth + 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not readable as a link: it stays as named */ }
        }
        return current;
    }
}
