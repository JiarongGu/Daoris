using System.Text;

namespace Daoris.Views;

/// <summary>Cut authored text to what a line or a page holds, never through a character.</summary>
static class Passage
{
    /// <summary>What one line shows of a longer text.</summary>
    public const int Line = 240;

    public static string Head(string text, int most) =>
        text.Length <= most ? text : text[..(most > 0 && char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];

    /// <summary>The start of a text as one line. Null when it says nothing.</summary>
    public static string? OneLine(string? text, int most = Line)
    {
        var line = new StringBuilder();
        foreach (var c in text.AsSpan().Trim())
        {
            if (line.Length > most) return Head(line.ToString(), most) + "…";
            if (!char.IsWhiteSpace(c)) line.Append(c);
            else if (line[^1] != ' ') line.Append(' ');
        }
        return line.Length == 0 ? null : line.ToString();
    }
}
