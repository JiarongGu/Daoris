namespace Daoris.Driver;

/// <summary>One file's change as unified lines, from whatever a provider sends: the text before and after, or a whole file. Its own hunks pass as they are.</summary>
public static class Patches
{
    const int Around = 3;
    // Two long rewritten passages share few lines worth finding. Past this the change reads as all out, then all in.
    const int Compared = 1 << 20;

    /// <summary>A file written or removed whole, each line marked. Nothing where the provider sent no text.</summary>
    public static string? Whole(char mark, string? text) =>
        text is null ? null : string.Join('\n', Lines(text).Select(line => mark + line));

    /// <summary>What changed between two passages, with a little of what stayed around it. A file with nothing before is written whole.</summary>
    public static string? Between(string? before, string? after)
    {
        if (string.IsNullOrEmpty(before)) return Whole('+', after);
        if (after is null) return null;
        string[] old = Lines(before), now = Lines(after);
        int head = 0, tail = 0;
        while (head < old.Length && head < now.Length && old[head] == now[head]) head++;
        while (tail < old.Length - head && tail < now.Length - head && old[^(tail + 1)] == now[^(tail + 1)]) tail++;
        List<string> lines = [.. old[..head].Select(Kept)];
        Compare(old[head..^tail], now[head..^tail], lines);
        lines.AddRange(old[^tail..].Select(Kept));
        return string.Join('\n', Hunks(lines));
    }

    static string Kept(string line) => ' ' + line;

    static string[] Lines(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    static void Compare(string[] old, string[] now, List<string> lines)
    {
        int i = 0, j = 0;
        if ((long)old.Length * now.Length <= Compared)
        {
            // The longest run of lines both sides share, from each position on.
            var shared = new int[old.Length + 1, now.Length + 1];
            for (var a = old.Length - 1; a >= 0; a--)
                for (var b = now.Length - 1; b >= 0; b--)
                    shared[a, b] = old[a] == now[b] ? shared[a + 1, b + 1] + 1 : Math.Max(shared[a + 1, b], shared[a, b + 1]);
            while (i < old.Length && j < now.Length)
            {
                if (old[i] == now[j])
                {
                    lines.Add(Kept(old[i++]));
                    j++;
                }
                else if (shared[i + 1, j] >= shared[i, j + 1]) lines.Add('-' + old[i++]);
                else lines.Add('+' + now[j++]);
            }
        }
        while (i < old.Length) lines.Add('-' + old[i++]);
        while (j < now.Length) lines.Add('+' + now[j++]);
    }

    // A passage has no line numbers of its own, so a gap is a bare hunk mark.
    static IEnumerable<string> Hunks(List<string> lines)
    {
        var near = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
            if (lines[i][0] != ' ')
                for (var n = Math.Max(0, i - Around); n <= Math.Min(lines.Count - 1, i + Around); n++) near[n] = true;
        var any = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!near[i]) continue;
            if (any && !near[i - 1]) yield return "@@";
            any = true;
            yield return lines[i];
        }
    }
}
