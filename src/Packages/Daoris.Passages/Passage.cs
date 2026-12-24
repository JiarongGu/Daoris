using System.Text;

namespace Daoris.Passages;

/// <summary>Part of a text as one page shows it, with where the next begins.</summary>
public sealed record TextPage(string Text, long? Next)
{
    static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>The first of these bytes, at most <paramref name="size"/>, as text. It ends with a line where one ends in its second half, and never inside a
    /// character. None where they are not text.</summary>
    public static TextPage? Of(ReadOnlySpan<byte> bytes, long offset, int size)
    {
        var end = bytes.Length;
        if (end > size)
        {
            var newline = bytes[..size].LastIndexOf((byte)'\n');
            end = newline >= size / 2 ? newline + 1 : TextIndex.Characters(bytes[..size]);
        }
        return Read(bytes[..end]) is { } text ? new(text, end < bytes.Length ? offset + end : null) : null;
    }

    /// <summary>These bytes as text, none where they are not.</summary>
    public static string? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Contains((byte)0)) return null;
        try { return Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { return null; }
    }
}

/// <summary>Where to read on: a line, or a place inside one too long to be read at once.</summary>
public readonly record struct Onward(long Line, long? At = null)
{
    public override string ToString() => At is { } at ? $"[line {Line} goes on: read on with at {at}]" : $"[more: read on from line {Line}]";
}

/// <summary>Some lines of a text, word for word. <paramref name="At"/> is the place it begins at where that is inside its first line.</summary>
public sealed record Passage(long Line, string Text, long? At = null, Onward? Next = null)
{
    public long Last => Line + Text.AsSpan().Count('\n');

    /// <summary>Each line under its number in the text, so whoever reads it can say where something stands and go back to it.</summary>
    public string Numbered() => string.Join('\n', Text.Split('\n').Select((line, i) => $"{Line + i}{(i == 0 && At is not null ? "…" : "")}\t{line.TrimEnd('\r')}"))
        + (Next is { } next ? $"\n{next}" : "");
}

/// <summary>A line that holds what was looked for. Of a long line it is the part around that, and <paramref name="At"/> is where the part begins.</summary>
public sealed record Found(long Line, string Text, long? At = null);

/// <summary>The lines found, in their order. <paramref name="Next"/> is the line to go on looking from where there was no room for more.</summary>
public sealed record Findings(IReadOnlyList<Found> Lines, long? Next = null)
{
    public string Numbered() => string.Join('\n', Lines.Select(f => $"{f.Line}{(f.At is { } at ? $" (at {at})" : "")}\t{f.Text}"))
        + (Next is { } next ? $"\n[there may be more: look on from line {next}]" : "");
}
