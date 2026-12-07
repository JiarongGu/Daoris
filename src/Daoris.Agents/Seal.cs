namespace Daoris.Agents;

/// <summary>The seal's first form (design 46): an exact search for the confidential values Daoris holds (<see cref="Accounts.Secrets"/>) in what an agent says, before a fact holds
/// it; never a guess at what looks like a secret. A stream's words are held back by as many characters as the longest value less one, so a value split across chunks is found
/// whole; the rest is handed on at once, and what is held at a message's end.</summary>
internal sealed class Seal(Func<IReadOnlyList<string>> values)
{
    public const string Mask = "[sealed]";
    string held = "";

    /// <summary>Words with every value held masked.</summary>
    public string Clean(string words) => values().Where(v => v.Length > 0).Aggregate(words, (w, v) => w.Replace(v, Mask, StringComparison.Ordinal));

    /// <summary>The part of a stream, with its next chunk, that may be handed on now.</summary>
    public string Take(string chunk)
    {
        var all = values();
        var keep = all.Count == 0 ? 0 : Math.Max(0, all.Max(v => v.Length) - 1);
        var text = Clean(held + chunk);
        var cut = Math.Max(0, text.Length - keep);
        held = text[cut..];
        return text[..cut];
    }

    /// <summary>What the stream still holds, at the end of a message.</summary>
    public string Flush()
    {
        var rest = Clean(held);
        held = "";
        return rest;
    }
}
