using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Commands;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The line names a Views route and its fields. Only the verb payload is open-ended.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
sealed record ConsoleCommand(string Command, string? Place = null, int? Tail = null,
    IReadOnlyDictionary<string, int>? Pages = null, string? Anchor = null, string? Session = null,
    string? Row = null, string? Verb = null, long Version = 0, string? OperationId = null,
    JsonElement? Payload = null, string? Language = null, bool? Machine = null)
{
    public static (ConsoleCommand Command, bool Json) Parse(string line)
    {
        line = line.Trim();
        var json = line is "null" or "true" or "false" or ['{' or '[' or '"' or '-' or >= '0' and <= '9', ..];
        try
        {
            var command = json ? JsonSerializer.Deserialize<ConsoleCommand>(line, Messages.Json) : Human(line);
            return (command ?? new("error"), json);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or FormatException or OverflowException)
        {
            return (new("error"), json);
        }
    }

    static ConsoleCommand Human(string line)
    {
        var command = Word(ref line);
        switch (command)
        {
            case "open" or "watch" or "evidence":
                if (line.StartsWith('{'))
                {
                    var open = JsonSerializer.Deserialize<OpenRequest>(line, Messages.Json)!;
                    return new(command, open.Place, open.Tail, open.Pages, open.Anchor, Machine: open.Machine);
                }
                var place = line.Length == 0 ? null : Word(ref line);
                return new(command, place, line.Length == 0 ? null : int.Parse(line));
            case "context":
                return new(command, Session: line);
            case "language":
                return new(command, Language: line);
            case "press":
                var row = Word(ref line);
                var verb = Word(ref line);
                long version = 0;
                string? id = null;
                if (line.StartsWith('@')) version = long.Parse(Word(ref line)[1..]);
                if (line.StartsWith('#')) id = Word(ref line)[1..];
                return new(command, Row: row, Verb: verb, Version: version, OperationId: id, Payload: Fields(line));
            default:
                return line.Length == 0 ? new(command) : throw new JsonException();
        }
    }

    static string Word(ref string line)
    {
        var end = line.IndexOfAny([' ', '\t']);
        var word = end < 0 ? line : line[..end];
        line = end < 0 ? "" : line[end..].TrimStart();
        return word;
    }

    // The terminal's quoting keeps paths and prose together. Structured edits, numeric
    // values and multiline text use the very same JSON object as a page press.
    static JsonElement? Fields(string line)
    {
        if (line.Length == 0) return null;
        if (line.StartsWith('{')) return JsonElement.Parse(line);
        var fields = new Dictionary<string, string>();
        foreach (var pair in CommandLine.Words(line))
        {
            var at = pair.IndexOf('=');
            if (at < 1 || !fields.TryAdd(pair[..at], pair[(at + 1)..])) throw new JsonException();
        }
        return JsonSerializer.SerializeToElement(fields);
    }
}
