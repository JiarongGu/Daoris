using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Serialization;

namespace Daoris.Runtime;

/// <summary>Someone the person asks to join a chat: a companion by the id the settings name them by, in a role of its own.</summary>
public sealed record Called(string? Companion, string Role);

/// <summary>One thing said in a chat of several, told to someone who was not spoken to then. <paramref name="Who"/> is none for the person's own
/// words, and <paramref name="To"/> says whom they were for. <paramref name="Session"/> and the entry's number there say which line it is, for whoever quotes
/// it later (note 153). The agent reads only who said what.</summary>
public sealed record HeardLine(string? Who, string Text, string Session, int Entry)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? To { get; init; }
}

/// <summary>What the person's words bring along for one of several in a chat (note 152): what was said there since that one last heard, up to the
/// place <paramref name="Through"/> in the record, and who else has the same words now.</summary>
public sealed record Heard(long Through)
{
    public ImmutableArray<HeardLine> Lines { get; init => field = value.IsDefault ? [] : value; } = [];
    public ImmutableArray<string> Also { get; init => field = value.IsDefault ? [] : value; } = [];

    // The runtime's context window measures the rendered text. Cutting it here would advance Through past words never heard.
    internal static Heard Of(long through, IEnumerable<HeardLine> lines, IEnumerable<string> also) =>
        new(through) { Lines = [.. lines], Also = [.. also] };

    /// <summary>The person's words as the one they are for reads them: what the others said comes first, each line under its speaker, and the words
    /// themselves stay whole.</summary>
    internal string Around(string words)
    {
        var text = new StringBuilder();
        if (!Lines.IsEmpty)
        {
            text.Append("[Others take part in this chat. This is what was said here since you were last spoken to. It is for you to know. Nobody asks you to answer it or to act on it.]\n");
            foreach (var line in Lines)
            {
                text.Append(line.Who is { } who ? $"\n{who} said:\n" : line.To is { Count: > 0 } to ? $"\nThe person said to {string.Join(", ", to)}:\n" : "\nThe person said:\n");
                // Every line of a quotation is marked, so nothing in it can pass for somebody else's words.
                foreach (var part in line.Text.Split('\n')) text.Append("> ").Append(part.TrimEnd('\r')).Append('\n');
            }
            text.Append("\n[The person now says to you:]\n");
        }
        text.Append(words);
        if (!Also.IsEmpty)
            text.Append($"\n\n[{string.Join(", ", Also)} {(Also.Length == 1 ? "has" : "have")} the same words from the person at this moment. Each of you answers alone, from your own view, and hears what the others said the next time the person turns to you.]");
        return text.ToString();
    }
}
