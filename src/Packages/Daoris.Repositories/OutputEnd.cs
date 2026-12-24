using System.Text;

namespace Daoris.Repositories;

/// <summary>The end of what a program writes to one pipe. However much comes, no more than this many bytes are held.</summary>
sealed class OutputEnd(int most)
{
    readonly byte[] kept = new byte[most];
    long total;

    public void Add(ReadOnlyMemory<byte> said)
    {
        var rest = said.Span;
        if (rest.Length > most)
        {
            total += rest.Length - most;
            rest = rest[^most..];
        }
        var at = (int)(total % most);
        var first = Math.Min(rest.Length, most - at);
        rest[..first].CopyTo(kept.AsSpan(at));
        rest[first..].CopyTo(kept);
        total += rest.Length;
    }

    /// <summary>Its lines that say something, as a terminal would leave them: of one a program wrote over, as a progress bar does, the last.</summary>
    string[] Lines()
    {
        var at = (int)(total % most);
        var text = Encoding.UTF8.GetString(total <= most ? kept[..(int)total] : [.. kept[at..], .. kept[..at]]);
        // The first line that is left may have lost its beginning, and its first letter a part.
        if (total > most) text = text.IndexOf('\n') is >= 0 and var cut && !string.IsNullOrWhiteSpace(text[cut..]) ? text[(cut + 1)..] : text.TrimStart('\uFFFD');
        return [.. text.Split('\n').Select(line => line.TrimEnd()).Select(line => line[(line.LastIndexOf('\r') + 1)..]).Where(line => line.Length > 0)];
    }

    /// <summary>The last lines of both pipes, so many together. A program can say what went wrong on either, so neither crowds out the other.</summary>
    public static string Of(OutputEnd output, OutputEnd error, int most)
    {
        var (said, warned) = (output.Lines(), error.Lines());
        var room = Math.Max(most / 2, most - warned.Length);
        said = [.. said.TakeLast(room)];
        return string.Join('\n', said.Concat(warned.TakeLast(most - said.Length)));
    }
}
