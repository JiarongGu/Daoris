using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>An act cut to its beginnings: what it brought back, and what was given to it, such as the text of a file it wrote. Each says where all of it is
/// (<see cref="Original"/>), and whoever opens an agent on it puts that file into the agent's folder.</summary>
static class Heads
{
    static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static Entry Of(Entry entry, int length)
    {
        var head = entry with { Reference = entry.N };
        if (entry.Text.Length > length && entry.Head(length) is var text && Saves(entry.Text, text.Text))
            head = head with { Text = text.Text, Tokens = text.Tokens, Whole = entry.Kept is null ? Original.Of(entry.Text) : null };
        return entry.Call is { } call && Input(call.Input, length) is { } input && Saves(call.Input, input)
            ? head with { Call = call with { Input = input, Whole = Original.Of(call.Input) } } : head;
    }

    /// <summary>What the agent reads where something was cut.</summary>
    public static string Note(Original original, string? door, string of = "") => door is null
        ? $"\n[{of}cut short, whole in {original.Place}]" : $"\n[{of}cut short, {door}] {original.Path}";

    // The note takes room as well, about this much.
    static bool Saves(string whole, string part) => Encoding.UTF8.GetByteCount(whole) > Encoding.UTF8.GetByteCount(part) + 80;

    // Which file it was can come after the text that went into it, so the input keeps its shape and only its long texts are cut.
    static string? Input(string input, int length)
    {
        if (input.Length <= length) return null;
        try
        {
            if (JsonNode.Parse(input) is (JsonObject or JsonArray) and var all) return Cut(all, length) ? all.ToJsonString(Plain) : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException) { }
        return Entry.First(input, length);
    }

    static bool Cut(JsonNode node, int length)
    {
        var cut = false;
        foreach (var (put, value) in node is JsonObject fields
            ? fields.Select(f => ((Action<string>)(text => fields[f.Key] = text), f.Value)).ToArray()
            : ((JsonArray)node).Select((item, i) => ((Action<string>)(text => node[i] = text), item)).ToArray())
            if (value is JsonObject or JsonArray) cut |= Cut(value, length);
            else if (value is JsonValue text && text.TryGetValue<string>(out var said) && said.Length > length)
            {
                put(Entry.First(said, length) + "…");
                cut = true;
            }
        return cut;
    }
}
