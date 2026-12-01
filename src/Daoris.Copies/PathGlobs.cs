using System.Text;
using System.Text.RegularExpressions;

namespace Daoris.Copies;

/// <summary>A repository's generated paths as globs, compiled once when the declaration is read. The rules are git's own: a pattern with no
/// `/` (a trailing one aside) names a file or folder at any depth; one with a `/` in front or in the middle is anchored at the root, the
/// front one is dropped; a trailing `/` names a folder, which matches what is inside it; `*` stops at a `/`, `**` does not, `**/` may be
/// empty (so `**/x` names a top-level `x` too), `?` is one character but a `/`. Case is ignored on Windows, where paths are not.</summary>
public sealed class PathGlobs
{
    public static readonly PathGlobs None = new([]);

    readonly Regex[] compiled;

    PathGlobs(Regex[] compiled) => this.compiled = compiled;

    public int Count => compiled.Length;

    public bool Matches(string path) => compiled.Any(r => r.IsMatch(path));

    /// <summary>Compiles the patterns; refuses the first invalid one (empty, a backslash, a negation or a character class, which this does
    /// not support) with words that name it.</summary>
    public static PathGlobs Parse(IEnumerable<string> patterns)
    {
        var options = RegexOptions.CultureInvariant | RegexOptions.Compiled | (OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase : RegexOptions.None);
        return new PathGlobs([.. patterns.Select(p => new Regex(Translate(p), options))]);
    }

    static string Translate(string pattern)
    {
        var rest = pattern;
        var folder = rest.EndsWith('/');
        if (folder) rest = rest[..^1];
        var anchored = rest.Contains('/');
        if (rest.StartsWith('/')) rest = rest[1..];
        if (string.IsNullOrWhiteSpace(rest) || rest.Contains('\\') || rest.StartsWith('!') || rest.Contains('['))
            throw CopyWords.Refuse($"'{pattern}' is not a path pattern", CopyWords.RefusedGlob, ("pattern", pattern));

        var body = new StringBuilder(anchored ? "^" : "^(.*/)?");
        for (var i = 0; i < rest.Length; i++)
        {
            if (rest[i] == '*' && i + 1 < rest.Length && rest[i + 1] == '*')
            {
                var before = i == 0 || rest[i - 1] == '/';
                if (before && i + 2 < rest.Length && rest[i + 2] == '/') { body.Append("(.*/)?"); i += 2; }
                else { body.Append(".*"); i++; }
            }
            else if (rest[i] == '*') body.Append("[^/]*");
            else if (rest[i] == '?') body.Append("[^/]");
            else body.Append(Regex.Escape(rest[i].ToString()));
        }
        return body.Append(folder ? "/.+$" : "$").ToString();
    }
}
