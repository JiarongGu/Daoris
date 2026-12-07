using System.Text;
using System.Text.Json.Nodes;

namespace Daoris.Agents;

/// <summary>The seal's first form (design 46): an exact search for the confidential values Daoris holds (<see cref="Accounts.Secrets"/>) in what an agent says, before Daoris
/// keeps or shows it; never a guess at what looks like a secret. It stands where an agent's words enter: each message as the door reads it (<see cref="Clean(JsonNode?)"/>, every
/// string in it), the stream of its words across the chunks they come in (<see cref="Take"/>, held until a value split between chunks or messages is found whole), and the words
/// the door puts together (a last message, its error stream's tail). A run keeps the values it started with, whatever is removed while it runs. Every occurrence of every value
/// is masked as one, so a short value inside a longer one unmasks none of it. An echo the agent encodes (base64 and the like) is not found: that scanner is design 46's slice 6.</summary>
internal sealed class Seal
{
    public const string Mask = "[sealed]";
    // At the stream's end, a value's first characters left unfinished are masked from this many on; fewer are words.
    const int Partial = 8;

    readonly Func<IReadOnlyList<string>> now;
    readonly IReadOnlyList<string> started;
    string held = "";

    public Seal(Func<IReadOnlyList<string>> values)
    {
        now = values;
        started = values();
    }

    IReadOnlyList<string> Values() => [.. started.Union(now()).Where(v => v.Length > 0)];

    /// <summary>Words with every value held masked.</summary>
    public string Clean(string words) => Clean(words, Values());

    /// <summary>Every string of a message as read, masked in place.</summary>
    public void Clean(JsonNode? message)
    {
        var all = Values();
        if (all.Count > 0) Walk(message, all);
    }

    static void Walk(JsonNode? node, IReadOnlyList<string> all)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o.ToList())
                    if (Text(value) is { } text) { if (Clean(text, all) is var clean && clean != text) o[name] = clean; }
                    else Walk(value, all);
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                    if (Text(a[i]) is { } text) { if (Clean(text, all) is var clean && clean != text) a[i] = clean; }
                    else Walk(a[i], all);
                break;
        }
    }

    static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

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

    /// <summary>The part of a stream, with its next chunk, that may be handed on now: all of it but the end that may begin a value, which is held, across a message's end too.</summary>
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

    /// <summary>What the stream still holds, at its end (the turn's or the run's): a value begun and left unfinished is masked from <see cref="Partial"/> characters on.</summary>
    public string Flush()
    {
        var all = Values();
        var rest = Clean(held, all);
        held = "";
        var pending = Pending(rest, all);
        return pending >= Partial ? rest[..^pending] + Mask : rest;
    }
}
