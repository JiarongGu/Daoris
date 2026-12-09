namespace Daoris.Kernel;

/// <summary>The glob of rules, with no regular expression and nothing that can run long: `*` any letters, `?` one, over the whole text as written.</summary>
public static class Glob
{
    public static bool Wild(string glob) => glob.IndexOfAny(['*', '?']) >= 0;

    /// <summary>The classic match of stars by one backtrack: linear in practice, never exponential.</summary>
    public static bool Word(string p, string s)
    {
        int pi = 0, si = 0, star = -1, mark = 0;
        while (si < s.Length)
        {
            if (pi < p.Length && p[pi] == '*') { star = pi++; mark = si; }   // a star is a star before it is a letter
            else if (pi < p.Length && (p[pi] == '?' || p[pi] == s[si])) { pi++; si++; }
            else if (star >= 0) { pi = star + 1; si = ++mark; }
            else return false;
        }
        while (pi < p.Length && p[pi] == '*') pi++;
        return pi == p.Length;
    }
}
