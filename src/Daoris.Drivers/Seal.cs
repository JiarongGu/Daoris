using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Daoris.Drivers;

/// <summary>The seal's first form (design 46): an exact search for the confidential values Daoris holds (<see cref="Accounts.Secrets"/>) in an agent's text, as Daoris writes what
/// it keeps or shows; never a guess at what looks like a secret, and never an edit of what the agent asks (an ask that holds a value is refused whole, <see cref="Finds"/>). Text
/// that comes as a stream passes it as it arrives (<see cref="Take"/>: the words in the run's core, the error stream's lines before its tail is cut; the end that may begin a value
/// is held until it is found whole or the stream or its message ends), and the words the transport puts together pass it whole (<see cref="Clean"/>). A run keeps the values it
/// started with, whatever is removed while it runs. Every occurrence of every value is masked as one, so a short value inside a longer one unmasks none of it. An echo the agent
/// encodes (base64 and the like) is not found: that scanner is design 46's slice 6.</summary>
internal sealed class Seal
{
    public const string Mask = "[sealed]";
    // At the stream's end, a value's first characters left unfinished are masked from this many on; fewer are words.
    const int Partial = 8;

    readonly Func<IReadOnlyList<string>> now;
    readonly IReadOnlyList<string> started;
    string held = "";

    public Seal(Func<IReadOnlyList<string>> values) : this(values, values()) { }

    Seal(Func<IReadOnlyList<string>> now, IReadOnlyList<string> started) => (this.now, this.started) = (now, started);

    /// <summary>A seal for another stream of the same run, over the same values.</summary>
    public Seal Another() => new(now, started);

    IReadOnlyList<string> Values() => [.. started.Union(now()).Where(v => v.Length > 0)];

    /// <summary>Words with every value held masked.</summary>
    public string Clean(string words) => Clean(words, Values());

    // A request is written as it is, not escaped (`+`, `<` and the like stand as themselves), and each value is looked for as the same writer writes it, so a value holding a
    // quote or a backslash is found too.
    static readonly JavaScriptEncoder AsWritten = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    static readonly JsonSerializerOptions Writing = new() { Encoder = AsWritten };

    /// <summary>Whether a request holds any value held, anywhere in its serialized text (a string, a property's name).</summary>
    public bool Finds(JsonNode? request)
    {
        var text = request?.ToJsonString(Writing) ?? "";
        return Values().Any(v => text.Contains(JsonEncodedText.Encode(v, AsWritten).Value, StringComparison.Ordinal));
    }

    static string Clean(string words, IReadOnlyList<string> all)
    {
        bool[]? masked = null;
        foreach (var v in all)
            for (var at = words.IndexOf(v, StringComparison.Ordinal); at >= 0; at = words.IndexOf(v, at + 1, StringComparison.Ordinal))
                Array.Fill(masked ??= new bool[words.Length], true, at, v.Length);
        if (masked is null) return words;
        var clean = new StringBuilder(words.Length);
        for (var i = 0; i < words.Length; i++)
            if (!masked[i]) clean.Append(words[i]);
            else if (i == 0 || !masked[i - 1]) clean.Append(Mask);
        return clean.ToString();
    }

    // How many of the words' last characters begin a value they do not yet hold whole.
    static int Pending(string words, IReadOnlyList<string> all)
    {
        for (var k = Math.Min(words.Length, all.Count == 0 ? 0 : all.Max(v => v.Length) - 1); k > 0; k--)
            if (all.Any(v => v.Length > k && v.AsSpan().StartsWith(words.AsSpan(words.Length - k), StringComparison.Ordinal))) return k;
        return 0;
    }

    /// <summary>The part of a stream, with its next chunk, that may be handed on now: all of it but the end that may begin a value, which is held.</summary>
    public string Take(string chunk)
    {
        var all = Values();
        var text = held + chunk;
        var cut = text.Length - Pending(text, all);
        // A value the cut would split goes whole to the held side, and so does any the moved cut would split in turn.
        for (var moved = true; moved;)
        {
            moved = false;
            foreach (var v in all)
                for (var at = text.IndexOf(v, StringComparison.Ordinal); at >= 0 && at < cut; at = text.IndexOf(v, at + 1, StringComparison.Ordinal))
                    if (at + v.Length > cut) (cut, moved) = (at, true);
        }
        held = text[cut..];
        return Clean(text[..cut], all);
    }

    /// <summary>What the stream still holds, at its end or its message's: a value begun and left unfinished is masked from <see cref="Partial"/> characters on.</summary>
    public string Flush()
    {
        var all = Values();
        var rest = Clean(held, all);
        held = "";
        var pending = Pending(rest, all);
        return pending >= Partial ? rest[..^pending] + Mask : rest;
    }
}
