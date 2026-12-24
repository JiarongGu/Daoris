namespace Daoris.Kernel;

/// <summary>The glob of rules, with no regular expression and nothing that can run long: `*` any letters, `?` one, over the whole text as written.</summary>
public static class Glob
{
    public static bool Wild(string glob) => glob.IndexOfAny(['*', '?']) >= 0;

    /// <summary>Can both subscriptions take the same kind? Walk pairs of positions once.
    /// A star can finish here or consume the other pattern's next character.</summary>
    public static bool Overlap(string left, string right)
    {
        if (!Wild(left)) return Word(right, left);
        if (!Wild(right)) return Word(left, right);
        Stack<(int, int)> pending = new();
        HashSet<(int, int)> visited = [];
        pending.Push((0, 0));
        while (pending.TryPop(out var pair))
        {
            if (!visited.Add(pair)) continue;
            var (i, j) = pair;
            if (i == left.Length && j == right.Length) return true;
            if (i < left.Length && left[i] == '*') pending.Push((i + 1, j));
            if (j < right.Length && right[j] == '*') pending.Push((i, j + 1));
            if (i == left.Length || j == right.Length) continue;
            if (left[i] == right[j] || left[i] is '*' or '?' || right[j] is '*' or '?')
                pending.Push((left[i] == '*' ? i : i + 1, right[j] == '*' ? j : j + 1));
        }
        return false;
    }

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
