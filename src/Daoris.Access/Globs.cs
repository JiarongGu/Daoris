using System.Text.RegularExpressions;

namespace Daoris.Access;

/// <summary>The one glob of the policy's rules and their patterns (`Matcher`): over a place's path from the repository (`**` any path, `*` and `?` within one name; on Windows, any case), or
/// over a word (`*` any letters), in a time bound.</summary>
public static class Globs
{
    static readonly TimeSpan Bound = TimeSpan.FromMilliseconds(100);

    public static bool Match(string glob, string text, bool path) => Regex.IsMatch(text, "^" + Regex.Escape(glob).Replace(@"\*\*/", "\u0001").Replace(@"\*\*", "\u0002")
        .Replace(@"\*", path ? "[^/]*" : ".*").Replace(@"\?", path ? "[^/]" : ".").Replace("\u0001", "(?:.*/)?").Replace("\u0002", ".*") + "$",
        path && OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None, Bound);
}
