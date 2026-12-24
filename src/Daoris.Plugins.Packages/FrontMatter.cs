using System.Text.Json;

namespace Daoris.Plugins.Packages;

/// <summary>The fields a Markdown file opens with, between two lines of `---`, and the text after them. It reads what a skill says of itself: a value on
/// the key's own line, quoted or not, and words that go on below it. Lists and nested fields are passed over.</summary>
static class FrontMatter
{
    public static (IReadOnlyDictionary<string, string> Fields, string Body) Read(string text)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var end = lines[0].TrimEnd() == "---" ? Array.FindIndex(lines, 1, line => line.TrimEnd() == "---") : -1;
        if (end < 0) return (fields, text);
        for (var i = 1; i < end;)
        {
            var line = lines[i++];
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 1 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-') continue;
            List<string> below = [];
            while (i < end && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0]))) below.Add(lines[i++].Trim());
            fields[line[..colon].Trim()] = Value(line[(colon + 1)..].Trim(), below);
        }
        return (fields, string.Join('\n', lines[(end + 1)..]));
    }

    static string Value(string first, List<string> below)
    {
        // `|` keeps the lines as they are and `>` folds them into one.
        if (first is ['|', ..]) return string.Join('\n', below).Trim();
        var folded = string.Join(' ', below.Where(line => line.Length > 0));
        if (first is ['>', ..]) return folded;
        var whole = folded.Length == 0 ? first : $"{first} {folded}".Trim();
        if (whole is ['\'', .. var quoted, '\'']) return quoted.Replace("''", "'", StringComparison.Ordinal);
        if (whole is ['"', .. var plain, '"'])
            try { return JsonSerializer.Deserialize<string>(whole) ?? plain; }
            catch (JsonException) { return plain; }
        return whole.IndexOf(" #", StringComparison.Ordinal) is >= 0 and var comment ? whole[..comment].TrimEnd() : whole;
    }
}
